using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The classes' melee effect tables (CBPI, ONIA, ONCP; characters.md "Melee effects") and what a landed hit spawns and
/// sounds (R-MeleeImpact), what animations attach (R-AnimParticles) and the item events (R-ItemSounds), on AE level 1's
/// Konoko and striker.
/// </summary>
public class MeleeEffectsRealDataTests
{
    private sealed class Cues : ISoundSink
    {
        public readonly List<SoundCue> All = new();
        public void Cue(SoundCue cue) => All.Add(cue);
    }

    private sealed record Level1(IReadOnlyDictionary<string, FighterSetup> Setups, ParticleLibrary Particles);

    private static readonly Lazy<Level1> Level = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        return new Level1(level.Setups, level.Particles!);
    });

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konokos_tables_match_the_data()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var konoko = CombatClassLoader.LoadPlaced(data, 1).First(c => c.Name == "konoko_generic").Effects;
            Assert.Equal(("Kon_Super_Punch", ImpactModifier.Heavy), (konoko.Named["konflash1"].Impact, konoko.Named["konflash1"].Modifier));
            Assert.Equal("Kon_Super_Kick", konoko.Named["KONFLASH2"].Impact);   // names ignore case
            Assert.Equal("h2h_kontrail_e01", konoko.Particles["contrail"].ClassName);
            Assert.Equal(("h2h_konglow_e01", -1), (konoko.Particles["glow"].ClassName, konoko.Particles["glow"].BodyPart));
            Assert.Equal(Oncp.KillImpact, konoko.Particles["snap"].BodyPart);
            Assert.Equal((int)Bone.Pelvis, konoko.Particles["super_glow"].BodyPart);
            Assert.Equal((int)Bone.RightFist, konoko.Particles["super_r_hand"].BodyPart);
            Assert.Equal(("Punch_Hit", "Kick_Blocked", "Head_Killed"),
                (konoko.Body.Hit[(int)Bone.RightFist], konoko.Body.Blocked[(int)Bone.RightFoot], konoko.Body.Killed[(int)Bone.Head]));
            Assert.Equal(("Kick_Hit", "Punch_Hit"), (konoko.Body.Hit[(int)Bone.Pelvis], konoko.Body.Hit[(int)Bone.Chest]));
        }
    }

    /// <summary>Konoko at the origin facing +Z, a striker <paramref name="distance"/> ahead facing her, sounds collected.</summary>
    private static (CombatWorld World, Fighter Konoko, Fighter Striker, Cues Cues) Duel(float distance = 12, bool guard = false)
    {
        var l = Level.Value;
        var world = new CombatWorld(BoxCollisionWorld.Flat(), particles: l.Particles);
        var cues = new Cues();
        world.Sounds = cues;
        var konoko = world.Spawn(l.Setups["konoko_generic"], Vector3.Zero, 0, IdleBrain.Instance, team: 0);
        var striker = world.Spawn(l.Setups["striker_easy_1"], new Vector3(0, 0, distance), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        if (guard) striker.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Target: konoko));
        return (world, konoko, striker, cues);
    }

    /// <summary>Konoko starts <paramref name="type"/>; the first hit and the classes of the particles alive right after it.</summary>
    private static (HitEvent Hit, List<string> Classes, List<string> Sounds) Strike((CombatWorld World, Fighter Konoko, Fighter Striker, Cues Cues) d,
        T type, S from = S.Standing)
    {
        var (world, konoko, _, cues) = d;
        for (int i = 0; i < 40; i++) world.Step();
        konoko.Controller.TryStart(type, from, force: true);
        for (int i = 0; i < 80; i++)
        {
            cues.All.Clear();
            world.Step();
            if (world.Hits.Count == 0) continue;
            var fresh = world.Particles.Particles.Where(p => p.Alive && p.Age == 0).Select(p => p.Class.Name).ToList();
            return (world.Hits[0], fresh, cues.All.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => c.Name).ToList());
        }
        throw new Xunit.Sdk.XunitException($"{type} never landed");
    }

    [RealDataFact(RealData.AeVar)]
    public void A_jab_flashes_and_thuds_at_the_fist()
    {
        var (hit, classes, sounds) = Strike(Duel(), T.Punch);
        Assert.Equal(HitOutcome.Hit, hit.Outcome);
        var contact = hit.Contact!.Value;
        Assert.Contains((Bone)contact.AttackerBone, new[] { Bone.LeftWrist, Bone.LeftFist, Bone.RightWrist, Bone.RightFist });
        Assert.Equal(("Punch_Hit", ImpactModifier.Light), MeleeImpacts.Choose(hit));   // the jab does 4
        Assert.Contains("h2h_flash_e01", classes);
        // The punch sound on the touched bone's material: Punch on Character → punch_hvy, on Flesh → face_lite.
        string material = hit.Victim.Setup.Shooter.BodyMaterials[contact.VictimBone];
        Assert.Equal(material == "Flesh" ? "face_lite" : "punch_hvy", Assert.Single(sounds, s => s is "punch_hvy" or "face_lite"));
        // The contact point lies between the two characters, at the striker's front.
        Assert.InRange(contact.Point.Z, 4, 12);
        Assert.InRange(contact.Point.Y, 5, 20);
    }

    /// <summary>R-Shield: a force shield takes no blows, so a jab on it looks and sounds like a jab on her, and it stays whole.</summary>
    [RealDataFact(RealData.AeVar)]
    public void A_jab_on_a_force_shield_flashes_and_sounds_as_on_the_body()
    {
        var d = Duel();
        d.Striker.Inventory.Shields = Inventory.FullShield;
        var (hit, classes, sounds) = Strike(d, T.Punch);
        Assert.Equal(HitOutcome.Hit, hit.Outcome);
        Assert.Contains("h2h_flash_e01", classes);
        Assert.DoesNotContain("hitshi_e01", classes);
        Assert.DoesNotContain("ap_hit_shld", classes);
        string material = hit.Victim.Setup.Shooter.BodyMaterials[hit.Contact!.Value.VictimBone];
        Assert.Equal(material == "Flesh" ? "face_lite" : "punch_hvy", Assert.Single(sounds, s => s is "punch_hvy" or "face_lite"));
        Assert.Equal(Inventory.FullShield, d.Striker.Inventory.Shields);
        Assert.True(d.Striker.Health < d.Striker.MaxHealth);
        Assert.Equal(int.MinValue, d.Striker.ShieldHitAt);
    }

    [RealDataFact(RealData.AeVar)]
    public void A_blocked_jab_sparks_and_clacks()
    {
        var (hit, classes, sounds) = Strike(Duel(guard: true), T.Punch);
        Assert.Equal(HitOutcome.Blocked, hit.Outcome);
        Assert.Equal("Punch_Blocked", MeleeImpacts.Choose(hit)!.Value.Impact);
        Assert.Contains("h2h_block_e01", classes);
        Assert.DoesNotContain("h2h_flash_e01", classes);
        Assert.Contains("blocks", sounds);
    }

    [RealDataFact(RealData.AeVar)]
    public void A_blocked_heavy_punch_uses_its_named_flash()
    {
        // KONCOMpunch_heavy is HalfDamage and names konflash1 (combat.md §1): blocked, it still flashes Konoko's colour.
        var (hit, classes, _) = Strike(Duel(20, guard: true), T.Punch, S.CrouchStart);
        Assert.Equal(("KONCOMpunch_heavy", HitOutcome.Blocked), (hit.Attack.ShortName, hit.Outcome));
        Assert.Equal(("Kon_Super_Punch", ImpactModifier.Heavy), MeleeImpacts.Choose(hit));
        Assert.Contains("h2h_konflash_e01", classes);
    }

    [RealDataFact(RealData.AeVar)]
    public void A_killing_blow_flashes_ko()
    {
        var d = Duel();
        d.Striker.Health = 1;
        var (hit, classes, _) = Strike(d, T.Punch);
        Assert.False(hit.Victim.Alive);
        Assert.EndsWith("_Killed", MeleeImpacts.Choose(hit)!.Value.Impact);
        Assert.Contains("h2h_ko_e01", classes);
        Assert.Contains("h2h_snap_e01", classes);   // the ONCP entry for a killing impact
    }

    /// <summary>The colours of the shards a hit's health flash threw (h2h_flash_p03, R-HealthFlash), a few ticks after it.</summary>
    private const int JabDamage = 4, RoundDamage = 20;

    /// <summary>A health that leaves <paramref name="fraction"/> of the maximum after <paramref name="damage"/> (at most the maximum).</summary>
    private static int HealthBefore(Fighter f, float fraction, int damage) => Math.Min(f.MaxHealth, (int)(f.MaxHealth * fraction) + damage);

    private static List<uint> ShardColours(CombatWorld world)
    {
        for (int i = 0; i < 3; i++) world.Step();
        return world.Particles.Particles.Where(p => p.Alive && p.Class.Name == "h2h_flash_p03")
            .Select(p => world.Particles.Look(p).Tint).Distinct().ToList();
    }

    [RealDataFact(RealData.AeVar)]
    public void A_jabs_flash_shows_the_targets_health_after_the_hit()
    {
        foreach (float fraction in new[] { 1f, 0.5f, 0.1f })
        {
            var d = Duel();
            d.Striker.Health = HealthBefore(d.Striker, fraction, JabDamage);
            var (hit, classes, _) = Strike(d, T.Punch);
            Assert.Contains("h2h_flash_e01", classes);
            uint expected = HealthSettings.Default.ColourAt(hit.Victim.Health / (float)hit.Victim.MaxHealth);
            Assert.Equal(new[] { expected }, ShardColours(d.World));
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Healthy_wounded_and_nearly_dead_targets_give_different_colours()
    {
        uint Shards(float fraction)
        {
            var d = Duel();
            d.Striker.Health = HealthBefore(d.Striker, fraction, JabDamage);
            Strike(d, T.Punch);
            return Assert.Single(ShardColours(d.World));
        }
        uint healthy = Shards(1), wounded = Shards(0.5f), dying = Shards(0.1f);
        (byte R, byte G, byte B) Rgb(uint c) => ((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        Assert.True(Rgb(healthy).G > Rgb(healthy).R);             // green dominates
        Assert.True(Rgb(wounded).R == 255 && Rgb(wounded).G > 128);   // yellow to orange
        Assert.True(Rgb(dying).R == 255 && Rgb(dying).G < 64);    // red
    }

    [RealDataFact(RealData.AeVar)]
    public void A_block_keeps_its_blue_flash_and_a_kill_its_own()
    {
        var blocked = Duel(guard: true);
        blocked.Striker.Health = HealthBefore(blocked.Striker, 0.1f, JabDamage);
        Strike(blocked, T.Punch);
        Assert.Empty(ShardColours(blocked.World));   // no health flash on a block
        Assert.Contains(blocked.World.Particles.Particles, p => p.Alive && p.Class.Name == "h2h_block_p01");

        var killed = Duel();
        killed.Striker.Health = 1;
        Strike(killed, T.Punch);
        Assert.Empty(ShardColours(killed.World));
    }

    [RealDataFact(RealData.AeVar)]
    public void A_named_impact_keeps_its_flash_and_adds_the_health_flash()
    {
        var d = Duel(20);
        var (hit, classes, _) = Strike(d, T.Punch, S.CrouchStart);
        Assert.Equal(HitOutcome.Hit, hit.Outcome);
        Assert.Contains("h2h_konflash_e01", classes);
        Assert.Contains("h2h_flash_e01", classes);
        uint expected = HealthSettings.Default.ColourAt(hit.Victim.Health / (float)hit.Victim.MaxHealth);
        Assert.Equal(new[] { expected }, ShardColours(d.World));
    }

    [RealDataFact(RealData.AeVar)]
    public void A_throws_damage_shows_the_health_flash_at_the_pelvis()
    {
        var d = Duel();
        d.Striker.Health = d.Striker.MaxHealth / 2;
        var part = new TramAttack(BoneMask.None, 0, AttackFlags.Unblockable, 10, 0, 0, T.Punch, 0, 0, 0, 0, 0);
        var hit = new HitEvent(0, d.Konoko, d.Striker, d.Konoko.Controller.Animation, part, 0, HitOutcome.Thrown, 10, null);
        Assert.Equal("Self_Damage", MeleeImpacts.Choose(hit)!.Value.Impact);
        MeleeImpacts.Apply(d.World.Particles, hit);
        uint expected = HealthSettings.Default.ColourAt(0.5f);
        Assert.Equal(new[] { expected }, ShardColours(d.World));
    }

    /// <summary>A pistol round from Konoko's chest toward the striker (the real class, its real DamageChar).</summary>
    private static void Shoot((CombatWorld World, Fighter Konoko, Fighter Striker, Cues Cues) d)
    {
        var round = d.World.Particles.Library.Find("w1_tap_p01")!;
        var from = new Vector3(0, 10, 2);
        var velocity = Vector3.Normalize(d.Striker.Position + new Vector3(0, 10, 0) - from) * 4;
        d.World.Particles.Create(round, from, ParticleMath.Frame(velocity, Vector3.UnitY), velocity, d.Konoko);
    }

    [RealDataFact(RealData.AeVar)]
    public void A_gunshot_keeps_its_flash_and_adds_the_health_flash()
    {
        foreach (float fraction in new[] { 1f, 0.5f, 0.1f })
        {
            var d = Duel(30);
            d.Striker.Health = HealthBefore(d.Striker, fraction, RoundDamage);
            for (int i = 0; i < 40; i++) d.World.Step();
            Shoot(d);
            for (int i = 0; i < 40 && d.World.Shots.Count == 0; i++) d.World.Step();
            Assert.NotEmpty(d.World.Shots);
            Assert.True(d.Striker.Alive);
            Assert.Contains(d.World.Particles.Particles, p => p.Alive && p.Class.Name is "hitfle_e01" or "hitarm_e01");
            uint expected = HealthSettings.Default.ColourAt(d.Striker.Health / (float)d.Striker.MaxHealth);
            Assert.Equal(new[] { expected }, ShardColours(d.World));
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void A_killing_gunshot_flashes_ko()
    {
        var d = Duel(30);
        d.Striker.Health = 1;
        for (int i = 0; i < 40; i++) d.World.Step();
        Shoot(d);
        for (int i = 0; i < 40 && d.Striker.Alive; i++) d.World.Step();
        Assert.False(d.Striker.Alive);
        Assert.Contains(d.World.Particles.Particles, p => p.Alive && p.Class.Name == "h2h_ko_e01");
        Assert.Empty(ShardColours(d.World));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_impact_data_carries_the_settings_health_ramp()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            Assert.Equal(HealthSettings.Default.Ramp, ImpactDataLoader.Load(data.Globals).Health.Ramp);
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void The_heavy_punch_attaches_its_trails_and_glows_while_its_frames_run()
    {
        var (world, konoko, _, _) = Duel(60);
        for (int i = 0; i < 20; i++) world.Step();
        konoko.Controller.TryStart(T.Punch, S.CrouchStart, force: true);
        Assert.Equal("KONCOMpunch_heavy", konoko.Controller.Animation.ShortName);
        int most = 0;
        var seen = new HashSet<string>();
        for (int i = 0; i < 120 && konoko.Controller.Animation.ShortName == "KONCOMpunch_heavy"; i++)
        {
            world.Step();
            most = Math.Max(most, world.AnimationParticles.Attached);
            foreach (var p in world.Particles.Particles.Where(p => p.Alive)) seen.Add(p.Class.Name);
        }
        Assert.Equal(4, most);   // contrail on both wrists from frame 0, glow on both fists from frame 5
        Assert.Contains("h2h_kontrail_p01", seen);   // the trail emitter switched on by its Start event
        for (int i = 0; i < 5; i++) world.Step();
        Assert.Equal(0, world.AnimationParticles.Attached);
    }

    [RealDataFact(RealData.AeVar)]
    public void Hypo_presses_and_pickups_raise_item_events()
    {
        var (world, konoko, _, _) = Duel(60);
        bool press = false;
        konoko.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Hypo: press));
        ItemEventKind? Press()
        {
            press = true;
            world.Step();
            var kind = world.ItemEvents.Count > 0 ? world.ItemEvents[0].Kind : (ItemEventKind?)null;
            press = false;
            world.Step();
            return kind;
        }
        Assert.Equal(ItemEventKind.Refused, Press());          // no hypo: inventory_fail
        konoko.Inventory.Hypos = 2;
        konoko.Health = 100;
        Assert.Equal(ItemEventKind.HypoUsed, Press());         // use_hypo
        konoko.Health = konoko.MaxHealth + 10;
        Assert.Equal(ItemEventKind.HealthFull, Press());       // over the maximum: refused (the empty health-full slot)
        Assert.Equal(GameSoundEvent.UseHypo, GameSounds.ItemSound(new ItemEvent(konoko, ItemEventKind.HypoUsed)));
        Assert.Equal(GameSoundEvent.ReceiveCell, GameSounds.ItemSound(new ItemEvent(konoko, ItemEventKind.Received, PowerUpKind.EnergyCell)));
        Assert.Null(GameSounds.ItemSound(new ItemEvent(konoko, ItemEventKind.Received, PowerUpKind.Shield)));
        Assert.Equal(GameSoundEvent.InventoryFail, GameSounds.ItemSound(new ItemEvent(konoko, ItemEventKind.Refused, PowerUpKind.Hypo)));
    }

    [RealDataFact(RealData.AeVar)]
    public void A_level_cues_the_item_condition_and_impact_sounds()
    {
        // The whole chain through LevelWorld's sound state: what the sound player is handed.
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
        world.Start();
        var konoko = world.Player!;
        CombatIntent intent = CombatIntent.None;
        konoko.Driver = new DelegateBrain((_, _) => intent);
        List<SoundCue> Run(CombatIntent first, int ticks = 1)
        {
            var cues = new List<SoundCue>();
            for (int i = 0; i < ticks; i++)
            {
                intent = i == 0 ? first : CombatIntent.None;
                world.Step();
                cues.AddRange(world.Sound.Cues);
            }
            intent = CombatIntent.None;
            return cues;
        }
        var press = new CombatIntent(MovementIntent.None, Hypo: true);
        konoko.Inventory.Hypos = 0;
        Assert.Contains(Run(press, 2), c => c is { Kind: SoundCueKind.Impulse, Name: "inventory_fail", Position: null });
        konoko.Inventory.Hypos = 1;
        konoko.SetHealth(100);
        Assert.Contains(Run(press, 2), c => c is { Kind: SoundCueKind.Impulse, Name: "use_hypo", Position: null });

        konoko.SetHealth(konoko.MaxHealth / 10);
        Assert.Contains(Run(CombatIntent.None), c => c is { Kind: SoundCueKind.AmbientStart, Name: "health_low", Slot: GameSounds.ConditionSlotBase });
        konoko.SetHealth(konoko.MaxHealth + 50);
        var over = Run(CombatIntent.None);
        Assert.Contains(over, c => c is { Kind: SoundCueKind.AmbientStop, Name: "health_low" });
        Assert.Contains(over, c => c is { Kind: SoundCueKind.AmbientStart, Name: "health_over", Slot: GameSounds.ConditionSlotBase + 1 });
        konoko.SetHealth(konoko.MaxHealth);
        Assert.Contains(Run(CombatIntent.None), c => c is { Kind: SoundCueKind.AmbientStop, Name: "health_over" });
        konoko.Inventory.Shields = Inventory.FullShield;
        konoko.Inventory.Cloaks = Inventory.FullCloak;
        var powers = Run(CombatIntent.None);
        Assert.Contains(powers, c => c is { Kind: SoundCueKind.AmbientStart, Name: "shield", Slot: GameSounds.ConditionSlotBase + 2 });
        Assert.Contains(powers, c => c is { Kind: SoundCueKind.AmbientStart, Name: "invis", Slot: GameSounds.ConditionSlotBase + 3 });
        konoko.Inventory.Shields = konoko.Inventory.Cloaks = 0;
        var gone = Run(CombatIntent.None);
        Assert.Contains(gone, c => c is { Kind: SoundCueKind.AmbientStop, Name: "shield" });
        Assert.Contains(gone, c => c is { Kind: SoundCueKind.AmbientStop, Name: "invis" });

        var item = world.Combat.AddItem(PowerUpKind.Hypo, konoko.Position);
        for (int i = 0; i < 30; i++) Run(CombatIntent.None);
        Assert.Contains(Run(new CombatIntent(MovementIntent.None, PickUp: true), 120), c => c is { Kind: SoundCueKind.Impulse, Name: "receive_hypo", Position: null });
        Assert.True(item.Gone);

        // A landed jab: the thud is a positioned impulse at the contact point, among the swing and footstep cues.
        var forward = konoko.Forward;
        var striker = world.Combat.Spawn(level.Setups["striker_easy_1"], konoko.Position + new Vector3(forward.X, 0, forward.Y) * 12,
            konoko.Facing + MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        Assert.NotNull(striker);
        var cues = new List<SoundCue>();
        Vector3? point = null;
        intent = new CombatIntent(MovementIntent.None, Punch: true);
        for (int i = 0; i < 30 && point is null; i++)
        {
            world.Step();
            intent = CombatIntent.None;
            cues.AddRange(world.Sound.Cues);
            if (world.Combat.Hits.Count > 0) point = world.Combat.Hits[0].Contact?.Point;
        }
        Assert.NotNull(point);
        Assert.Contains(cues, c => c.Kind == SoundCueKind.Impulse && c.Name is "punch_hvy" or "face_lite" && c.Position == point);
    }
}
