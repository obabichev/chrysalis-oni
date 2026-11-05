using System.Numerics;
using System.Reflection;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 6 of the mid-level saves plan: particles, emitters, attached tracks and the particle generator survive a save at the
/// tick they matter, and the restored world steps as the original does (spec §8.4).
/// </summary>
public class ParticleStateTests
{
    private const string Quiet = "func void main(void) { }";

    private static LevelData Data(ParticleLibrary library, FighterSetup? setup = null, Armory? armory = null) =>
        LevelWorlds.Data(new[] { Quiet }, particles: library, armory: armory,
            setups: setup is null ? null : new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = setup });

    private static LevelData Data(params ParticleClassRecord[] records) => Data(Library(records));

    /// <summary>Where her pistol's shots run: its muzzle is this far to her side.</summary>
    private const float Muzzle = -1.95f;

    private static LevelData Armed() => Data(WeaponClasses.Library(), CombatDriver.KonokoArmed, WeaponClasses.Armory());

    private static Func<LevelWorld> Fresh(LevelData data) => () => LevelWorlds.World(data, null, BoxCollisionWorld.Flat());

    private static LevelWorld Started(LevelData data)
    {
        var world = Fresh(data)();
        world.Start();
        return world;
    }

    private static Fighter Other(LevelWorld world, Vector3 at, float facing = MathF.PI) =>
        world.Combat.Spawn(world.Data.Setups[LevelWorlds.PlayerClass], at, facing, IdleBrain.Instance, team: Teams.Syndicate);

    private static void StepUntil(LevelWorld world, Func<bool> done, TwinRun.InputAt? input = null, int limit = 900)
    {
        for (int i = 0; i < limit && !done(); i++) TwinRun.Steps(world, 1, input);
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    private static List<Particle> Live(LevelWorld world, string name) =>
        world.Combat.Particles.Particles.Where(p => p.Alive && p.Class.Name == name).ToList();

    private static LevelWorld Restored(LevelWorld world) =>
        Restore(world, Fresh(world.Data));

    private static LevelWorld Restore(LevelWorld world, Func<LevelWorld> fresh)
    {
        var twin = fresh();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        return twin;
    }

    private static Particle Same(LevelWorld world, Particle p) => world.Combat.Particles.Particles.Single(q => q.Id == p.Id);

    [Fact]
    public void A_shot_in_flight_lands_on_the_same_tick_with_the_same_numbers()
    {
        var data = Armed();
        var world = Started(data);
        world.Player!.Arm(new Weapon(data.Armory.Find("pistol")!, 10));
        world.Player.Inventory.Clips = 1;
        var target = Other(world, new Vector3(Muzzle, 0, 100));
        TwinRun.InputAt hold = _ => new PlayerInput(0, 0, MathF.PI, Fire: true);
        StepUntil(world, () => Live(world, WeaponClasses.Shot).Any(b => b.Age >= 3), hold);
        var bolt = Live(world, WeaponClasses.Shot)[0];
        Assert.False(bolt.IsSlot);
        Assert.Same(world.Player, bolt.Owner);
        Assert.Null(bolt.Struck);   // not landed yet
        TwinRun.CheckNow(world, Fresh(data), hold, ticks: 300);
        Assert.True(bolt.Struck is { Count: 1 } && bolt.Struck[0] == target, "the shot landed in the run");
    }

    [Fact]
    public void An_emitter_between_two_emissions_emits_on_the_same_tick()
    {
        var dot = New("dot").Life(1).Build();
        var steady = New("steady").Emit(Emitter("dot", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn, parameters: (0, F(0.04f)))).Build();
        var random = New("random").Emit(Emitter("dot", EmitterRate.Random, flags: EmitterFlags.InitiallyOn, parameters: new[] { (0, F(0.03f)), (1, F(0.09f)) })).Build();
        var data = Data(steady, random, dot);
        var world = Started(data);
        var s = world.Combat.Spawn("steady", new Vector3(30, 5, 0));
        var r = world.Combat.Spawn("random", new Vector3(-30, 5, 0));
        StepUntil(world, () => s.Emitters[0].Count >= 3 && r.Emitters[0].Count >= 3 && s.Emitters[0].Accumulator > 0);
        Assert.False(float.IsNaN(r.Emitters[0].NextInterval));
        Assert.True(r.Emitters[0].LastEmitted is not null);
        TwinRun.CheckNow(world, Fresh(data), ticks: 200);
        Assert.True(s.Emitters[0].Count > 3 && r.Emitters[0].Count > 3);
    }

    [Fact]
    public void A_particle_whose_parent_has_died_still_inherits_its_attractor()
    {
        var parent = New("parent").Life(0.2f)
            .Attractor(new ParticleAttractor(AttractorTarget.Characters, AttractorSelector.Distance, "", F(300), F(180), F(3), F(20), F(3)))
            .Emit(Emitter("seeker", speed: 300))
            .On(E.Create, A.EmitParticles, I(0), I(1)).Build();
        var seeker = New("seeker").Life(3)
            .Attractor(new ParticleAttractor(AttractorTarget.ParentAttractor, AttractorSelector.Distance, "", F(1000), F(180), F(3), F(20), F(3)))
            .On(E.Update, A.MoveLine)
            .On(E.Update, A.FindAttractor, F(1))
            .On(E.Update, A.AttractHoming, F(1000), I(0), I(0)).Build();
        var data = Data(parent, seeker);
        var world = Started(data);
        var target = Other(world, new Vector3(50, 0, 0));
        world.Combat.Spawn("parent", new Vector3(45, 10, 0));
        StepUntil(world, () => Live(world, "parent").Count == 0 && Live(world, "seeker").Count == 1);
        var child = Live(world, "seeker")[0];
        Assert.False(child.Parent!.Alive);
        Assert.DoesNotContain(child.Parent, world.Combat.Particles.Particles);
        Assert.Same(target, child.Attractor);
        Assert.Same(target, child.Parent.Attractor);
        TwinRun.CheckNow(world, Fresh(data), ticks: 100);
    }

    // ---- R-BeamHold: a ribbon's far end that has just died ----

    private static ParticleClassRecord[] Beam() => new[]
    {
        New("mover").Life(1).On(E.Update, A.MoveLine)
            .Emit(Emitter("follower", link: new EmitterLink(EmitterLinkKind.This, -1)))
            .On(E.Pulse, A.EmitParticles, I(0), I(1)).Build(),
        New("follower").Flags2(ParticleFlags2.LockPositionToLink).Build(),
        // The wave motion cannon's muzzle: a contrail emitter that draws to the particle its first emitter made last.
        New("muzzle").Flags2(ParticleFlags2.IsContrailEmitter).Flags((ParticleFlags1)((uint)ParticleDisplayType.Contrail << 5))
            .Emit(Emitter("spark", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn, parameters: (0, F(0.1f)))).Build(),
        New("spark").Life(0.05f).On(E.Update, A.MoveLine).Build(),
    };

    /// <summary>Where the ribbons of the named particles reach on each of the next ticks, as the renderer would ask.</summary>
    private static List<Vector3?> Reach(LevelWorld world, int id, int ticks)
    {
        var reach = new List<Vector3?>();
        for (int i = 0; i < ticks; i++)
        {
            TwinRun.Steps(world, 1);
            reach.Add(world.Combat.Particles.Look(Same(world, world.Combat.Particles.Particles.First(p => p.Id == id))).LinkPosition);
        }
        return reach;
    }

    private static (LevelWorld World, Particle Ribbon) Dangling(LevelData data, bool cleared)
    {
        var world = Started(data);
        var mover = world.Combat.Spawn("mover", new Vector3(0, 2, 0), velocity: new Vector3(0, 0, 2));
        world.Combat.Particles.Send(mover, E.Pulse);
        var follower = Live(world, "follower").Single();
        TwinRun.Steps(world, 3);
        Assert.Same(mover, follower.Link);
        world.Combat.Particles.Kill(mover, raiseDie: false);
        if (cleared) TwinRun.Steps(world, 1);   // StepParticle moved the lost link to BrokenLink
        return (world, follower);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_held_beam_whose_end_has_just_died_keeps_it_across_a_save(bool cleared)
    {
        var data = Data(Beam());
        var (world, ribbon) = Dangling(data, cleared);
        var lost = cleared ? ribbon.BrokenLink : ribbon.Link;
        Assert.False(lost!.Alive);
        Assert.NotNull(world.Combat.Particles.Look(ribbon).LinkPosition);
        var twin = Restored(world);
        var restored = Same(twin, ribbon);
        var end = cleared ? restored.BrokenLink : restored.Link;
        Assert.False(end!.Alive);
        Assert.Equal(lost.DiedTick, end.DiedTick);
        Assert.Equal(lost.Position, end.Position);
        // The ribbon reaches the same place on the same ticks, and lets go on the same tick.
        var before = Reach(world, ribbon.Id, ParticleWorld.RibbonHoldTicks + 3);
        var after = Reach(twin, ribbon.Id, ParticleWorld.RibbonHoldTicks + 3);
        Assert.Equal(before, after);
        Assert.NotNull(before[0]);
        Assert.Null(before[^1]);
        var (second, _) = Dangling(data, cleared);
        TwinRun.CheckNow(second, Fresh(data), ticks: 60);
    }

    [Fact]
    public void A_contrail_emitters_last_emission_that_has_just_died_is_held_across_a_save()
    {
        var data = Data(Beam());
        LevelWorld Build(out Particle muzzle)
        {
            var world = Started(data);
            var m = muzzle = world.Combat.Spawn("muzzle", new Vector3(0, 2, 0));
            StepUntil(world, () => m.Emitters[0].LastEmitted is { Alive: false } && world.Combat.Particles.Look(m).LinkPosition is not null);
            return world;
        }
        var world = Build(out var muzzle);
        var twin = Restored(world);
        var last = Same(twin, muzzle).Emitters[0].LastEmitted!;
        Assert.False(last.Alive);
        Assert.Equal(muzzle.Emitters[0].LastEmitted!.DiedTick, last.DiedTick);
        Assert.Equal(Reach(world, muzzle.Id, 8), Reach(twin, muzzle.Id, 8));
        TwinRun.CheckNow(Build(out _), Fresh(data), ticks: 60);
    }

    [Fact]
    public void A_link_to_a_dead_particle_clears_as_before()
    {
        var follower = New("follower").Flags2(ParticleFlags2.LockPositionToLink).Var("broken", F(0))
            .On(E.BrokenLink, A.SetVariable, new[] { "broken" }, F(1)).Build();
        var data = Data(Beam().Where(c => c.Name != "follower").Append(follower).ToArray());
        var world = Started(data);
        var mover = world.Combat.Spawn("mover", new Vector3(0, 2, 0), velocity: new Vector3(0, 0, 2));
        world.Combat.Particles.Send(mover, E.Pulse);
        var f = Live(world, "follower").Single();
        TwinRun.Steps(world, 2);
        world.Combat.Particles.Kill(mover, raiseDie: false);   // saved before StepParticle clears the link
        Assert.Same(mover, f.Link);
        var twin = Restored(world);
        var g = Same(twin, f);
        Assert.False(g.Link!.Alive);
        Assert.Equal(0f, g.Float("broken"));
        TwinRun.Steps(world, 1);
        TwinRun.Steps(twin, 1);
        Assert.Null(f.Link);
        Assert.Null(g.Link);
        Assert.Equal((1f, f.BrokenLink!.Id), (g.Float("broken"), g.BrokenLink!.Id));
        Assert.Equal(f.Float("broken"), g.Float("broken"));
        Assert.Equal(world.StateHash(), twin.StateHash());
        var again = Dangling(data, cleared: false).World;
        TwinRun.CheckNow(again, Fresh(data), ticks: 60);
    }

    [Fact]
    public void A_weapons_slot_particles_are_the_same_objects_the_weapon_and_the_world_hold()
    {
        var data = Armed();
        var world = Started(data);
        world.Player!.Arm(new Weapon(data.Armory.Find("pistol")!, 10));
        TwinRun.Steps(world, 3);
        Assert.Contains(world.Player.Weapon!.SlotParticles, s => s is not null && s.IsSlot);
        var twin = Restored(world);
        var slots = twin.Player!.Weapon!.SlotParticles;
        Assert.Equal(world.Player.Weapon.SlotParticles.Count, slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] is null) continue;
            Assert.Contains(slots[i]!, twin.Combat.Particles.Particles);   // the one the world steps
            Assert.Same(slots[i], Same(twin, world.Player.Weapon.SlotParticles[i]!));
            Assert.True(slots[i]!.IsSlot);
        }
        TwinRun.CheckNow(world, Fresh(data), ticks: 100);
    }

    [Fact]
    public void Struck_keeps_a_character_who_has_left_the_world()
    {
        var data = Armed();
        var world = Started(data);
        world.Player!.Arm(new Weapon(data.Armory.Find("pistol")!, 10));
        world.Player.Inventory.Clips = 1;
        var target = Other(world, new Vector3(Muzzle, 0, 60));
        TwinRun.InputAt hold = _ => new PlayerInput(0, 0, MathF.PI, Fire: true);
        StepUntil(world, () => Live(world, WeaponClasses.Shot).Any(b => b.Struck is { Count: > 0 }), hold);
        var bolt = Live(world, WeaponClasses.Shot).First(b => b.Struck is { Count: > 0 });
        Assert.Same(target, bolt.Struck![0]);
        world.Combat.Remove(target);
        Assert.DoesNotContain(target, world.Combat.Fighters);
        var twin = Restored(world);
        var struck = Same(twin, bolt).Struck!;
        Assert.Equal(target.Id, struck[0].Id);
        Assert.DoesNotContain(struck[0], twin.Combat.Fighters);
        Assert.Equal(target.Health, struck[0].Health);
        Assert.Equal(target.Team, struck[0].Team);
        TwinRun.CheckNow(world, Fresh(data), hold, ticks: 120);
    }

    [Fact]
    public void An_attached_bone_particle_is_released_on_the_same_tick_after_a_load()
    {
        var puff = New("puff_cls").Build();
        var idle = MoveAnimations.KonokoAnimations().Skip(2).Prepend(
            MoveAnimations.Move("KONOKOidle2", AnimationType.Stand, AnimationState.Standing, AnimationState.Standing, 60,
                particles: new[] { new TramParticle(5, 12, (Bone)0, "puff") })).Prepend(
            MoveAnimations.Move("KONOKOidle1", AnimationType.Stand, AnimationState.Standing, AnimationState.Standing, 70,
                particles: new[] { new TramParticle(5, 12, (Bone)0, "puff") }));
        var setup = CombatDriver.Konoko with
        {
            Moves = new MovementSet(idle),
            Effects = new CharacterEffects(BodyImpacts.None, new Dictionary<string, NamedImpact>(),
                new Dictionary<string, CharacterParticle> { ["puff"] = new("puff", "puff_cls", 0) }),
        };
        var data = Data(Library(puff), setup);
        var world = Started(data);
        StepUntil(world, () => world.Combat.AnimationParticles.Attached > 0);
        Assert.Single(Live(world, "puff_cls"));
        var twin = Restored(world);
        Assert.Equal(1, twin.Combat.AnimationParticles.Attached);
        TwinRun.CheckNow(world, Fresh(data), ticks: 100);
        Assert.Equal(0, world.Combat.AnimationParticles.Attached);   // released within the run, at its frame 13
    }

    [Fact]
    public void Daodan_particles_attached_to_the_bones_are_released_on_the_same_tick_after_a_load()
    {
        var glow = New("glow_cls").Build();
        var setup = CombatDriver.Konoko with
        {
            Effects = new CharacterEffects(BodyImpacts.None, new Dictionary<string, NamedImpact>(),
                new Dictionary<string, CharacterParticle> { ["super_glow"] = new("super_glow", "glow_cls", 0) }),
        };
        var data = Data(Library(glow), setup);
        var world = Started(data);
        world.Player!.ScriptedSuper = 1;
        StepUntil(world, () => world.Combat.DaodanParticles.Attached == 1);
        var twin = Restored(world);
        Assert.Equal(1, twin.Combat.DaodanParticles.Attached);
        TwinRun.CheckNow(world, Fresh(data), ticks: 60);
        world.Player.ScriptedSuper = 0;
        TwinRun.Steps(world, 2);
        Assert.Equal(0, world.Combat.DaodanParticles.Attached);
    }

    [Fact]
    public void Random_draws_continue_where_they_stopped()
    {
        var ball = New("ball").Life(2).Flags(ParticleFlags1.CollideWithWalls).Var("r", F(0)).Var("hits", F(0))
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.Bounce, F(0.64f), F(0.713f))
            .On(E.HitWall, A.SetVariable, new[] { "r" }, ParticleValue.Random(0, 1)).Build();
        var shell = New("shell").Emit(Emitter("ball", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn, speed: 150, parameters: (0, F(0.1f)))).Build();
        var data = Data(shell, ball);
        var world = Started(data);
        world.Combat.Spawn("shell", new Vector3(20, 12, 20), forward: -Vector3.UnitY);
        StepUntil(world, () => Live(world, "ball").Count(b => b.Float("r") != 0) >= 2);
        TwinRun.CheckNow(world, Fresh(data), ticks: 200);
    }

    // ---- The wave motion cannon held down across a save (R-HeldBeam) ----

    private static readonly FieldInfo Sustaining = typeof(Weapon).GetField("_sustaining", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly FieldInfo BeamTicks = typeof(Weapon).GetField("_beamTicks", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly FieldInfo PaidUntil = typeof(Weapon).GetField("_paidUntil", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public void The_wave_motion_cannon_held_down_across_a_save_keeps_its_beam_and_what_it_has_paid()
    {
        var data = Armed();
        var world = Started(data);
        world.Player!.Arm(new Weapon(data.Armory.Find("wave")!, 20));
        TwinRun.InputAt hold = _ => new PlayerInput(0, 0, 0, Fire: true);
        var weapon = world.Player.Weapon!;
        // The beam is on and past its first length: it has bought a second stretch with a cell.
        StepUntil(world, () => (bool)Sustaining.GetValue(weapon)! && (float)PaidUntil.GetValue(weapon)! > (float)BeamTicks.GetValue(weapon)!, hold, limit: 1500);
        Assert.True(weapon.HoldSustains);
        Assert.True(weapon.BeamOn);
        float beam = (float)BeamTicks.GetValue(weapon)!, paid = (float)PaidUntil.GetValue(weapon)!;
        int magazine = weapon.Magazine;
        var twin = Restored(world);
        var restored = twin.Player!.Weapon!;
        Assert.Equal((true, true, beam, paid, magazine), (restored.HoldSustains, (bool)Sustaining.GetValue(restored)!, (float)BeamTicks.GetValue(restored)!, (float)PaidUntil.GetValue(restored)!, restored.Magazine));
        Assert.True(restored.BeamOn);
        TwinRun.CheckNow(world, Fresh(data), hold, ticks: 400);
        Assert.True(weapon.Magazine < magazine, "more cells were paid in the run");
    }

    [Fact]
    public void A_dropped_items_fade_comes_back_infinite_or_as_it_was()
    {
        var data = Armed();
        var world = Started(data);
        world.Player!.Arm(new Weapon(data.Armory.Find("wave")!, 20));
        TwinRun.InputAt drop = w => new PlayerInput(0, 0, 0, DropWeapon: w.Tick == 3);
        StepUntil(world, () => world.Combat.Items.Count > 0, drop);
        var item = world.Combat.Items[0];
        Assert.True(float.IsPositiveInfinity(item.FadeLeft), "the wave motion cannon never fades");
        var twin = Restored(world);
        Assert.True(float.IsPositiveInfinity(twin.Combat.Items[0].FadeLeft));
        TwinRun.CheckNow(world, Fresh(data), drop, ticks: 200);
    }

    [Fact]
    public void A_dropped_item_that_is_fading_comes_back_with_the_time_it_has_left()
    {
        var data = Armed();
        var world = Started(data);
        world.Combat.DisableFade = false;   // dropped weapons fade
        world.Player!.Arm(new Weapon(data.Armory.Find("pistol")!, 10));
        TwinRun.InputAt drop = w => new PlayerInput(0, 0, 0, DropWeapon: w.Tick == 3);
        StepUntil(world, () => world.Combat.Items.Count > 0, drop);
        StepUntil(world, () => world.Combat.Items[0].Landed, drop);
        TwinRun.Steps(world, 5, drop);
        float left = world.Combat.Items[0].FadeLeft;
        Assert.True(float.IsFinite(left) && left > 0);
        Assert.Equal(left, Restored(world).Combat.Items[0].FadeLeft);
        TwinRun.CheckNow(world, Fresh(data), drop, ticks: 200);
    }

    [Fact]
    public void The_particles_a_levels_constructors_made_are_replaced_by_the_saved_ones_not_added_to()
    {
        var lamp = New("lamp_cls").Emit(Emitter("dot", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn, parameters: (0, F(0.1f)))).Build();
        var data = LevelWorlds.Data(new[] { Quiet }, particles: Library(lamp, New("dot").Life(1).Build()),
            objects: LevelWorlds.Objects(null, new[] { new ParticleObject(1, new Vector3(7, 8, 9), Vector3.Zero, "lamp_cls", "lamp", 0, Vector2.Zero) }));
        var world = Started(data);
        TwinRun.Steps(world, 20);
        var snapshot = Snapshot.Parse(world.Capture("test").ToBytes());
        var fresh = Fresh(data)();
        Assert.Single(fresh.Combat.Particles.Particles);   // the constructor already made the lamp
        fresh.Restore(snapshot);
        Assert.Equal(world.Combat.Particles.Particles.Select(p => p.Id), fresh.Combat.Particles.Particles.Select(p => p.Id));
        Assert.Equal(world.Combat.Particles.Created, fresh.Combat.Particles.Created);
        var again = fresh.Capture("test");
        foreach (var tag in new[] { "ROWS", "COMB" }) Assert.Equal(snapshot.Section(tag), again.Section(tag));
    }

    /// <summary>A corrupt file ends in <see cref="OniNextgen.Scripting.SnapshotException"/>: what a file can index or loop by is range-checked.</summary>
    private static string RestoreWith(LevelWorld world, Func<LevelWorld> fresh, Func<byte[], byte[]> corrupt, string section = "COMB")
    {
        var s = world.Capture("test");
        var sections = s.Sections.Select(x => x.Tag == section ? (x.Tag, corrupt(x.Bytes.ToArray())) : (x.Tag, x.Bytes)).ToList();
        var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
        return Assert.Throws<OniNextgen.Scripting.SnapshotException>(() => fresh().Restore(Snapshot.Parse(bad.ToBytes()))).Message;
    }

    [Theory]
    [InlineData(99)]
    [InlineData(-1)]
    public void An_attached_particle_on_a_bone_that_does_not_exist_is_refused(int bone)
    {
        var glow = New("glow_cls").Build();
        var setup = CombatDriver.Konoko with
        {
            Effects = new CharacterEffects(BodyImpacts.None, new Dictionary<string, NamedImpact>(),
                new Dictionary<string, CharacterParticle> { ["super_glow"] = new("super_glow", "glow_cls", 0) }),
        };
        var data = Data(Library(glow), setup);
        var world = Started(data);
        world.Player!.ScriptedSuper = 1;
        StepUntil(world, () => world.Combat.DaodanParticles.Attached == 1);
        int id = world.Player.Id, particle = Live(world, "glow_cls")[0].Id;
        // One fighter with the list, its id, one entry, bone 0, the particle's id: the bone is the fourth word.
        var wanted = new[] { 1, id, 1, 0, particle }.SelectMany(BitConverter.GetBytes).ToArray();
        string message = RestoreWith(world, Fresh(data), bytes =>
        {
            int at = bytes.AsSpan().LastIndexOf(wanted);
            Assert.True(at >= 0, "the attached list is in COMB");
            BitConverter.TryWriteBytes(bytes.AsSpan(at + 12), bone);
            return bytes;
        });
        Assert.Contains("bone", message);
    }

    [Fact]
    public void A_snapshot_of_a_world_full_of_particles_with_a_changed_byte_loads_or_ends_in_a_snapshot_exception()
    {
        var data = Data(Beam().Append(New("dot").Life(1).Build()).ToArray());
        var world = Started(data);
        var mover = world.Combat.Spawn("mover", new Vector3(0, 2, 0), velocity: new Vector3(0, 0, 2));
        world.Combat.Particles.Send(mover, E.Pulse);
        world.Combat.Spawn("muzzle", new Vector3(10, 2, 0));
        TwinRun.Steps(world, 8);
        world.Combat.Particles.Kill(mover, raiseDie: false);
        var s = world.Capture("test");
        var comb = s.Sections.Single(x => x.Tag == "COMB").Bytes;
        var random = new Random(5);
        int refused = 0, loaded = 0;
        for (int i = 0; i < 400; i++)
        {
            var bytes = comb.ToArray();
            int at = random.Next(bytes.Length);
            bytes[at] = random.Next(4) switch { 0 => 0xFF, 1 => 0x7F, 2 => 0, _ => (byte)random.Next(256) };
            var sections = s.Sections.Select(x => x.Tag == "COMB" ? (x.Tag, bytes) : (x.Tag, x.Bytes)).ToList();
            var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
            try
            {
                Fresh(data)().Restore(Snapshot.Parse(bad.ToBytes()));
                loaded++;
            }
            catch (OniNextgen.Scripting.SnapshotException)
            {
                refused++;
            }
        }
        Assert.True(refused > 0 && loaded > 0, $"{refused} refused, {loaded} loaded");
    }
}
