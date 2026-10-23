using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class CombatDataTests
{
    [Fact]
    public void Load_carries_each_animations_combat_data()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int follow = AnimationPayloads.AddTram(b, raw, "TRAMjab2", T.Punch2);
        var jab = new TramWriter(16) { Type = T.Punch, Flags = AnimationFlags.BlockHigh };
        jab.Part(0x14, new PayloadWriter()
                .UInt32((uint)(BoneMask.RightWrist | BoneMask.RightFist)).Single(1.6f).UInt32((uint)AttackFlags.High)
                .UInt16(4).UInt16(8).UInt16(11).UInt16((ushort)T.HitHead).UInt16(2).UInt16(8).UInt16(0).UInt16(0).UInt16(0).UInt16(0)
                .ToArray()).Byte(0x182, 1)
            .Part(0x18, new PayloadWriter().UInt16(20).UInt16(12).ToArray()).Byte(0x183, 1)
            .Part(0x24, new PayloadWriter().Vector3(-0.67f, 1.41f, 9.76f).Single(MathF.PI).Single(12).UInt16((ushort)T.Thrown1).UInt16(0).ToArray())
            .U32(0x40, (uint)Link.Encode(follow)).F32(0x50, MathF.PI).F32(0x58, 13.8f).F32(0x64, 13.8f)
            .U16(0x150, 1).U16(0x152, 12).U16(0x17E, 9).Byte(0x180, 1).Byte(0x181, 5);
        jab.Positions = Enumerable.Range(0, 16).Select(f => new TramPosition(0, 0, 18f, f == 3 ? 8.5f : -0.6f)).ToArray();
        int jabIndex = b.Add("TRAM", "TRAMjab", jab.Build(raw));
        int trac = AnimationPayloads.AddTrac(b, "TRACk", -1, (100, jabIndex), (100, follow));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));

        var set = MovementSet.Load(AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac)));

        var a = set.Animations[0];
        var part = Assert.Single(a.Attacks);
        Assert.Equal((BoneMask.RightWrist | BoneMask.RightFist, 1.6f, AttackFlags.High, (ushort)4, (ushort)8, (ushort)11, T.HitHead, (ushort)2, (ushort)8),
            (part.Bones, part.Knockback, part.Flags, part.Damage, part.Start, part.End, part.HitType, part.HitLength, part.StunLength));
        Assert.True(a.IsAttack);
        Assert.False(set.Animations[1].IsAttack);
        Assert.Equal(new TramSelfDamage(20, 12), Assert.Single(a.SelfDamage));
        Assert.Equal(T.Thrown1, a.Throw!.TargetType);
        Assert.Equal(12f, a.Throw.Distance);
        Assert.Equal(new[] { "jab2" }, a.DirectLinks);
        Assert.Empty(set.Animations[1].DirectLinks);
        Assert.Equal((1, 12, 9), (a.HardPause, a.SoftPause, a.FirstLevel));
        Assert.Equal(MathF.PI, a.FinalRotation);
        Assert.Equal(13.8f, a.MaxReach);
        Assert.Equal(13.8f, a.AttackRing[0]);
        Assert.True(a.Has(AnimationFlags.BlockHigh));
        Assert.Equal(8.5f, a.ToeHeightAt(3), 2);
        Assert.Equal(-0.6f, a.ToeHeightAt(99), 2);   // clamped to the last frame
        Assert.False(a.IsInvulnerableAt(0));
        Assert.True(a.IsInvulnerableAt(1) && a.IsInvulnerableAt(5));
        Assert.False(a.IsInvulnerableAt(6));
    }

    [Fact]
    public void Invulnerability_comes_from_the_flag_or_a_non_empty_frame_range()
    {
        static MoveAnimation With(AnimationFlags flags, int start, int end) => new()
        {
            Name = "x", Type = T.Stand, FromState = S.Standing, ToState = S.Standing, FrameCount = 10,
            Velocities = new Vector2[10], Heights = new float[10], Flags = flags, InvulnerableStart = start, InvulnerableEnd = end,
        };
        Assert.True(With(AnimationFlags.Invulnerable, 0, 0).IsInvulnerableAt(9));
        Assert.False(With(AnimationFlags.None, 0, 0).IsInvulnerableAt(0));      // (0, 0) means none (R-Inv)
        Assert.True(With(AnimationFlags.None, 0, 3).IsInvulnerableAt(0));       // e.g. throw_fw_p_tgt 0–103
        Assert.False(With(AnimationFlags.None, 0, 3).IsInvulnerableAt(4));
    }

    [Fact]
    public void Oncc_combat_fields_are_read_from_their_offsets()
    {
        var payload = SyntheticCharacters.ClassPayload(1, 2, 3, 1, 1);
        BitConverter.GetBytes(300u).CopyTo(payload, 0xC4C - 8);
        BitConverter.GetBytes(40u).CopyTo(payload, 0xC58 - 8);
        BitConverter.GetBytes((ushort)96).CopyTo(payload, 0x130 - 8);
        BitConverter.GetBytes((ushort)138).CopyTo(payload, 0x132 - 8);
        payload[0xC97 - 8] = 1;
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", payload);

        var read = Oncc.ReadCombat(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.Equal(new OnccCombat(40, 300, 96, 138, true), read);
        Assert.Equal(new CombatStats(40, 300, 96, 138, true), CombatStats.From(read));
    }

    [Fact]
    public void Oncc_armed_fields_are_read_from_their_offsets_and_become_shooter_stats()
    {
        var payload = SyntheticCharacters.ClassPayload(1, 2, 3, 1, 1);
        for (int i = 0; i < 7; i++) BitConverter.GetBytes(i / 10f).CopyTo(payload, 0xC68 + 4 * i - 8);
        BitConverter.GetBytes(0.5f).CopyTo(payload, 0xC84 - 8);
        payload[0xC94 - 8] = 1;
        BitConverter.GetBytes(Link.Encode(7)).CopyTo(payload, 0xC44 - 8);
        foreach (var (at, value) in new[] { (0x140, 0.5f), (0x144, 25f), (0x148, 1f) }) BitConverter.GetBytes(value).CopyTo(payload, at - 8);
        foreach (var (at, value) in new[] { (0x14C, 0), (0x150, 5), (0x154, 15), (0x158, 60) }) BitConverter.GetBytes(value).CopyTo(payload, at - 8);
        int skill2 = 0x15C + 2 * 24 - 8;
        foreach (var (i, value) in new[] { 0.3f, 0.0105f, 0.05f, 0.5f, 1.5f }.Select((v, i) => (i, v)))
            BitConverter.GetBytes(value).CopyTo(payload, skill2 + 4 * i);
        BitConverter.GetBytes((ushort)15).CopyTo(payload, skill2 + 20);
        BitConverter.GetBytes((ushort)45).CopyTo(payload, skill2 + 22);
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCninja", payload);

        var armed = Oncc.ReadArmed(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.True(armed.LeftHanded);
        Assert.Equal(new[] { 0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f }, armed.DamageFactors);
        Assert.Equal(0.5f, armed.BossShieldProtectAmount);
        Assert.Equal(Link.Encode(7), armed.BodyMaterials);
        Assert.Equal(new OnccTargeting(0.5f, 25, 5, 15, 60, 1, 0), armed.Targeting);
        Assert.Equal(13, armed.WeaponSkills.Count);
        var expectedSkill = new OnccWeaponSkill(0.3f, 0.0105f, 0.05f, 0.5f, 1.5f, 15, 45);
        Assert.Equal(expectedSkill, armed.WeaponSkills[2]);

        var materials = Enumerable.Repeat("Cloth", Bones.Count).ToArray();
        var shooter = ShooterStats.From(armed, materials);
        Assert.Equal((int)Bone.LeftFist, shooter.WeaponHandBone);
        Assert.Equal((int)Bone.RightFist, ShooterStats.Default.WeaponHandBone);
        Assert.Same(materials, shooter.BodyMaterials);
        var mode = new OnwcFiringMode(0, Vector3.UnitX, Vector3.Zero, 900, 10, 2.5f, 300, 12, 900, 2, 0, 0, 0, 180, 3, 0.1f);
        Assert.Equal(expectedSkill, shooter.SkillFor(mode));
        Assert.Equal(ShooterStats.NeutralSkill, shooter.SkillFor(mode with { SkillIndex = 13 }));
        Assert.All(ShooterStats.Default.BodyMaterials, m => Assert.Equal("Default", m));
        Assert.Equal(new float[7], ShooterStats.Default.DamageFactors);
    }

    [Fact]
    public void LoadPlaced_loads_every_placed_class_once_in_placement_order_and_skips_unresolved_ones()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer),
            new CharSpec(3, "nobody", "char_2", Vector3.Zero, 0),
            new CharSpec(4, "guard", "char_3", Vector3.Zero, 0)));
        using var data = GameData.Open(dir.Path);

        var classes = CombatClassLoader.LoadPlaced(data, 1);

        Assert.Equal(new[] { "guard", "konoko_generic" }, classes.Select(c => c.Name));
        Assert.Equal(new[] { "KONOKOidle1", "KONOKOrun" }, classes[0].Moves.Animations.Select(a => a.ShortName));
        Assert.Equal(1.75f, classes[0].Settings.BodyScale, 5);

        var player = PlayerLoader.Load(data, 1)!;
        Assert.Equal(new CombatStats(0, 0, 0, 0, false), player.Class.Stats);   // the synthetic classes have no combat block
        Assert.Equal(ShooterStats.Default.BodyMaterials, player.Class.Shooter.BodyMaterials);   // no CBPM link
        Assert.Same(player.Class.Shooter, FighterSetup.From(player.Class).Shooter);
        Assert.Equal(50, player.Placement.AdditionalHealth);                    // PlacementPayloads writes 50 at 0x1C8
        Assert.Equal(50, player.Health);
    }

    [Fact]
    public void Class_ai_block_reaches_the_fighter_setup()
    {
        var ai = OnccAi.Default with
        {
            Flags = OnccAiFlags.NoStartleAnim,
            Vision = OnccAi.Default.Vision with { CentralDistance = 250 },
            ContactDefiniteTicks = 120,
            EarshotRadius = 1.5f,
        };
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, guardAi: ai, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer)));
        using var data = GameData.Open(dir.Path);

        var classes = CombatClassLoader.LoadPlaced(data, 1);
        var setup = FighterSetup.From(classes[0]);

        Assert.Equal((OnccAiFlags.NoStartleAnim, 250f, 120, 1.5f),
            (setup.Ai.Flags, setup.Ai.Vision.CentralDistance, setup.Ai.ContactDefiniteTicks, setup.Ai.EarshotRadius));
        Assert.Same(classes[0].Ai, setup.Ai);
        Assert.Equal(0f, classes[1].Ai.Vision.CentralDistance);                  // konoko_generic has a zeroed block
        Assert.Same(OnccAi.Default, new FighterSetup { Name = "x", Moves = classes[0].Moves, Shape = setup.Shape }.Ai);
    }
}
