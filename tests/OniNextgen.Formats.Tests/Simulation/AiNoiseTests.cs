using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The AI-noise channel and its emitters (R-Hearing, ai.md §2.2; ruling "Perception phase").</summary>
public class AiNoiseTests
{
    private static ImpactEffect Ai(int impact, int material, AiSoundType type, float radius) =>
        new(impact, material, ImpactComponent.Impact, ImpactModifier.Any, "", Array.Empty<ImpactEffectParticle>(), new AiSoundSpec(type, radius));

    /// <summary>
    /// The real table's footstep, fall and bullet AI entries (ai.md §2.2) on Default and Carpet (texture CARPET); every
    /// footstep impact falls back to Footstep, Fall_Land to Fall.
    /// </summary>
    private static ImpactData ImpactTable() => new(
        new ImpactEffectTable(
            new[] { "Footstep", "Footstep_Walk", "Footstep_RunMain", "Footstep_RunSprint", "Fall", "Fall_Land", "Bullet" },
            new[] { "Default", "Carpet" }, new[]
            {
                Ai(1, 0, AiSoundType.Unimportant, 25), Ai(1, 1, AiSoundType.Unimportant, 20),
                Ai(2, 0, AiSoundType.Unimportant, 80), Ai(2, 1, AiSoundType.Unimportant, 40),
                Ai(3, 0, AiSoundType.Interesting, 100), Ai(3, 1, AiSoundType.Interesting, 50),
                Ai(4, 0, AiSoundType.Interesting, 150),
                Ai(6, 0, AiSoundType.Danger, 60),
            }),
        new Dictionary<string, string?>
        {
            ["Footstep"] = null, ["Footstep_Walk"] = "Footstep", ["Footstep_RunMain"] = "Footstep", ["Footstep_RunSprint"] = "Footstep",
            ["Fall"] = null, ["Fall_Land"] = "Fall", ["Bullet"] = null,
        },
        new Dictionary<string, string?> { ["Default"] = null, ["Carpet"] = "Default" },
        new Dictionary<string, string> { ["CARPET"] = "Carpet" });

    private const ParticleFlags1 Hurts = ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner;

    /// <summary>A bullet that makes the Bullet impact on the wall it hits.</summary>
    private static readonly ParticleClassRecord Slug = New("slug").Life(10).Flags(Hurts)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.ImpactEffect, N("Bullet"), I(0))
        .On(E.HitWall, A.Chop)
        .Build();

    /// <summary>A bolt that deals 5 damage to the character it hits.</summary>
    private static readonly ParticleClassRecord Bolt = New("bolt5").Life(10).Flags(Hurts)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.Chop)
        .On(E.HitCharacter, A.DamageChar, F(5), F(0), F(0), I((int)ParticleDamageType.Normal), I(1))
        .On(E.HitCharacter, A.Chop)
        .Build();

    /// <summary>A guard of team Syndicate at (0, 0, 60) facing the player (a scripted brain).</summary>
    private static readonly CharacterPlacement Guard =
        new(2, LevelWorlds.PlayerClass, "guard", "", new Vector3(0, 0, 60), 180, CharacterFlags.None, CharacterTeam.Syndicate);

    /// <summary>
    /// The player (armed set; <c>konoko</c>'s game sounds of <see cref="GameSoundTests"/>) on a floor of
    /// <paramref name="texture"/>, the synthetic weapons' particles, the slug and the bolt, with the impact table above. Started.
    /// </summary>
    private static LevelWorld World(string main = "", string? texture = null, BoxCollisionWorld? level = null,
        IReadOnlyList<CharacterPlacement>? placements = null, params LevelDoor[] doors)
    {
        level ??= new BoxCollisionWorld().Add(new Vector3(-1000, -10, -1000), new Vector3(1000, 0, 1000), texture);
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            placements: placements ?? new[] { LevelWorlds.Player() }, objects: LevelWorlds.Objects(doors: doors),
            particles: Library(ImpactTable(), WeaponClasses.Particles().Append(Slug).Append(Bolt).ToArray()),
            gameSounds: GameSoundTests.Sources(),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.KonokoArmed });
        var world = LevelWorlds.World(data, collision: level);
        world.Start();
        return world;
    }

    /// <summary>The noises perception gets over <paramref name="ticks"/> steps (each step hands over the previous tick's).</summary>
    private static List<AiNoise> Heard(LevelWorld world, int ticks, Action? before = null)
    {
        var heard = new List<AiNoise>();
        for (int i = 0; i < ticks; i++)
        {
            before?.Invoke();
            world.Step();
            heard.AddRange(world.Noise.Heard);
        }
        return heard;
    }

    /// <summary>A 30-frame animation of <paramref name="type"/> with a footstep on frame 3.</summary>
    private static MoveAnimation Steps(string name, T type, AnimationVarient varient = AnimationVarient.None) => new()
    {
        Name = "TRAM" + name, Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 30, Varient = varient,
        Velocities = new Vector2[30], Heights = new float[30], Footsteps = new[] { new TramFootstep(3, FootstepType.Left) },
    };

    /// <summary>A 40-frame animation of <paramref name="type"/> without sounds.</summary>
    private static MoveAnimation Plain(string name, T type) => new()
    {
        Name = "TRAM" + name, Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 40,
        Velocities = new Vector2[40], Heights = new float[40],
    };

    private static IEnumerable<(AiSoundType, float)> Kinds(IEnumerable<AiNoise> noises) => noises.Select(n => (n.Type, n.Radius));

    [Fact]
    public void Walking_running_and_sprinting_footsteps_make_25_80_100_on_default_floor()
    {
        foreach (var (anim, type, radius) in new[]
        {
            (Steps("walk_test", T.Walk), AiSoundType.Unimportant, 25f),
            (Steps("run_test", T.Run), AiSoundType.Unimportant, 80f),
            (Steps("sprint_test", T.Run, AnimationVarient.Sprint), AiSoundType.Interesting, 100f),
        })
        {
            var world = World();
            var konoko = world.Player!;
            konoko.Controller.PlayScripted(anim, 30, 0);
            var noise = Assert.Single(Heard(world, 10));
            Assert.Equal((type, radius, AiNoiseSource.Footstep), (noise.Type, noise.Radius, noise.Source));
            Assert.Same(konoko, noise.Cause);
            Assert.Null(noise.Victim);
            Assert.Equal(konoko.Position, noise.Position);
        }
    }

    [Fact]
    public void Carpet_footsteps_are_quieter()
    {
        var expected = new[] { (AiSoundType.Unimportant, 20f), (AiSoundType.Unimportant, 40f), (AiSoundType.Interesting, 50f) };
        var anims = new[] { Steps("walk_test", T.Walk), Steps("run_test", T.Run), Steps("sprint_test", T.Run, AnimationVarient.Sprint) };
        for (int i = 0; i < anims.Length; i++)
        {
            var world = World(texture: "CARPET");
            world.Player!.Controller.PlayScripted(anims[i], 30, 0);
            Assert.Equal(new[] { expected[i] }, Kinds(Heard(world, 10)));
        }
    }

    [Fact]
    public void A_landing_makes_its_fall_impacts_noise()
    {
        var world = World();
        world.Player!.Controller.PlayScripted(Steps("land_test", T.Land), 30, 0);
        var noise = Assert.Single(Heard(world, 10));
        Assert.Equal((AiSoundType.Interesting, 150f, AiNoiseSource.Landing), (noise.Type, noise.Radius, noise.Source));
    }

    [Fact]
    public void Crouch_moves_and_slides_make_60_half_way_through()
    {
        foreach (var type in new[] { T.CrouchForward, T.CrouchBack, T.CrouchLeft, T.CrouchRight, T.Slide })
        {
            var world = World();
            var konoko = world.Player!;
            konoko.Controller.PlayScripted(Plain("roll_test", type), -1, 0);
            int? halfway = null;
            var heard = new List<AiNoise>();
            for (int i = 0; i < 45; i++)
            {
                world.Step();
                heard.AddRange(world.Noise.Heard);
                if (halfway is null && konoko.Controller.Frame >= 20) halfway = world.Tick - 1;
            }
            var noise = Assert.Single(heard);
            Assert.Equal((AiSoundType.Unimportant, 60f, AiNoiseSource.CrouchOrSlide), (noise.Type, noise.Radius, noise.Source));
            Assert.Equal(halfway, noise.Tick);   // once, on the tick the animation reaches frame 20 of 40
            Assert.Same(konoko, noise.Cause);
        }
    }

    [Fact]
    public void Taunt_makes_150_interesting_half_way_through()
    {
        var world = World();
        world.Player!.Controller.PlayScripted(Plain("taunt_test", T.Taunt), -1, 0);
        var noise = Assert.Single(Heard(world, 45));
        Assert.Equal((AiSoundType.Interesting, 150f, AiNoiseSource.Taunt), (noise.Type, noise.Radius, noise.Source));
    }

    [Fact]
    public void A_heavy_melee_hit_makes_300_naming_attacker_and_victim()
    {
        HitEvent Hit(int damage) => new(0, null!, null!, Plain("blow", T.Punch), CombatAnimations.Part(1, 2, damage, T.HitHead), 1,
            HitOutcome.Hit, damage, null);
        Assert.Equal(new[] { 1f, 1f, 1.5f, 1.5f, 2f, 2f },
            new[] { 4, 9, 10, 14, 15, 20 }.Select(d => AiNoiseChannel.HitWeight(Hit(d))));

        // KONCOMcomb_p_p_k: one part of 20 damage, a heavy hit.
        var world = World("chr_animate 0 KONCOMcomb_p_p_k");
        var konoko = world.Player!;
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 12), MathF.PI,
            new DelegateBrain((_, _) => CombatIntent.None), team: Teams.Syndicate);
        var noise = Assert.Single(Heard(world, 40), n => n.Source == AiNoiseSource.MeleeHit);
        Assert.Equal((AiSoundType.Melee, 300f), (noise.Type, noise.Radius));
        Assert.Same(konoko, noise.Cause);
        Assert.Same(victim, noise.Victim);
    }

    [Fact]
    public void A_throw_makes_150_melee()
    {
        var world = World();
        var konoko = world.Player!;
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 10), MathF.PI,
            new DelegateBrain((_, _) => CombatIntent.None), team: Teams.Syndicate);
        Heard(world, 2);
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0, Punch: true);   // forward + punch next to her: the forward throw
        var heard = Heard(world, 1);
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        heard.AddRange(Heard(world, 60));
        var noise = Assert.Single(heard, n => n.Source == AiNoiseSource.Throw);
        Assert.Equal((AiSoundType.Melee, 150f), (noise.Type, noise.Radius));
        Assert.Same(konoko, noise.Cause);
        Assert.Same(victim, noise.Victim);
        Assert.DoesNotContain(heard, n => n.Source == AiNoiseSource.MeleeHit);   // the throw's damage makes no second noise
    }

    [Fact]
    public void Firing_w1_makes_one_300_gunshot_per_tick_with_shots()
    {
        var world = World();
        var konoko = world.Player!;
        var pistol = new Weapon(WeaponClasses.Pistol(), 10);
        konoko.Arm(pistol);
        var heard = Heard(world, 40, () => world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Fire: true));
        var shots = heard.Where(n => n.Source == AiNoiseSource.Gunfire).ToList();
        Assert.True(pistol.ShotsFired >= 3, $"{pistol.ShotsFired} shots");
        Assert.Equal(pistol.ShotsFired, shots.Count);
        Assert.Equal(shots.Count, shots.Select(n => n.Tick).Distinct().Count());
        Assert.All(shots, n =>
        {
            Assert.Equal((AiSoundType.Gunshot, 300f), (n.Type, n.Radius));
            Assert.Same(konoko, n.Cause);
            Assert.Equal(konoko.Position.Y + konoko.Controller.Shape.Top, n.Position.Y, 3);
        });
    }

    [Fact]
    public void A_bullet_impact_makes_its_entry_noise()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 52));
        var world = World(level: level);
        var konoko = world.Player!;
        world.Combat.Spawn("slug", new Vector3(0, 10, 30), velocity: new Vector3(0, 0, 8), owner: konoko);
        var noise = Assert.Single(Heard(world, 10));
        Assert.Equal((AiSoundType.Danger, 60f, AiNoiseSource.Impact), (noise.Type, noise.Radius, noise.Source));
        Assert.Same(konoko, noise.Cause);
        Assert.Equal(50, noise.Position.Z, 1);
    }

    [Fact]
    public void A_shot_victim_shouts_120_naming_the_shooter()
    {
        var world = World(placements: new[] { LevelWorlds.Player(), Guard });
        var konoko = world.Player!;
        var guard = world.Combat.Fighters.Single(f => world.NameOf(f) == "guard");
        world.Combat.Spawn("bolt5", guard.Position + new Vector3(0, 10, -15), velocity: new Vector3(0, 0, 10), owner: konoko);
        var shout = Assert.Single(Heard(world, 6), n => n.Source == AiNoiseSource.Shout);
        Assert.Equal((AiSoundType.Gunshot, 120f), (shout.Type, shout.Radius));
        Assert.Same(konoko, shout.Cause);
        Assert.Same(guard, shout.Victim);
        Assert.True(guard.Health < guard.Setup.Stats.Health);

        // The player does not shout.
        world.Combat.Spawn("bolt5", konoko.Position + new Vector3(0, 10, 15), velocity: new Vector3(0, 0, -10), owner: guard);
        int health = konoko.Health;
        Assert.DoesNotContain(Heard(world, 6), n => n.Source == AiNoiseSource.Shout);
        Assert.True(konoko.Health < health);
    }

    [Fact]
    public void A_door_class_with_an_ai_sound_makes_it_when_it_opens_and_closes()
    {
        var door = DoorTests.Door(1);
        door = door with { Class = door.Class! with { AiSoundType = AiSoundType.Interesting, AiSoundRadius = 100 } };
        var world = World("door_open 1", doors: door);
        var heard = Heard(world, 300);
        Assert.Equal(new[] { 0, 229 }, heard.Select(n => n.Tick));   // opened in main; closed when the hold is over
        Assert.All(heard, n =>
        {
            Assert.Equal((AiSoundType.Interesting, 100f, AiNoiseSource.Door), (n.Type, n.Radius, n.Source));
            Assert.Equal(door.Object.Position, n.Position);
            Assert.Null(n.Cause);
        });
        Assert.Empty(Heard(World("door_open 1", doors: DoorTests.Door(1)), 300));   // the usual classes make none
    }

    [Fact]
    public void Ai2_debug_makesound_makes_a_noise_at_the_player()
    {
        var world = World("ai2_debug_makesound gunshot 300\nai2_debug_makesound\nai2_debug_makesound ignore 50\nai2_debug_makesound loud");
        var konoko = world.Player!;
        var heard = Heard(world, 1);
        Assert.Equal(new[] { (AiSoundType.Gunshot, 300f), (AiSoundType.Interesting, 1f), (AiSoundType.Unimportant, 50f) }, Kinds(heard));
        Assert.All(heard, n =>
        {
            Assert.Equal(AiNoiseSource.Script, n.Source);
            Assert.Same(konoko, n.Cause);
            Assert.Equal(konoko.Position + new Vector3(0, konoko.Controller.Shape.Top, 0), n.Position);
        });
        Assert.Equal(1, world.Log.Errors);   // unknown sound type 'loud'
    }

    [Fact]
    public void Noises_of_tick_T_are_heard_in_the_perception_phase_of_T_plus_1()
    {
        var world = World("sleep 5\nai2_debug_makesound gunshot 300");
        var log = new List<(int Tick, int Count)>();
        world.Add(new PhaseProbe(phase =>
        {
            if (phase == LevelPhase.Perception && world.Noise.Heard.Count > 0) log.Add((world.Tick, world.Noise.Heard.Count));
        }));
        Heard(world, 10);
        Assert.Equal(new[] { (6, 1) }, log);
        world = World("sleep 5\nai2_debug_makesound gunshot 300");
        Assert.Equal(5, Assert.Single(Heard(world, 10)).Tick);
    }

    [Fact]
    public void Noises_are_kept_in_emission_order_and_a_departed_cause_is_kept_by_position()
    {
        var world = World();
        var idle = new DelegateBrain((_, _) => CombatIntent.None);
        var a = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(50, 0, 0), 0, idle, team: Teams.Syndicate);
        var b = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(-50, 0, 0), 0, idle, team: Teams.Syndicate);
        var noises = new[]
        {
            new AiNoise(AiSoundType.Melee, new Vector3(1, 2, 3), 150, a, b, 0, AiNoiseSource.MeleeHit),
            new AiNoise(AiSoundType.Gunshot, new Vector3(4, 5, 6), 300, b, null, 0, AiNoiseSource.Gunfire),
            new AiNoise(AiSoundType.Unimportant, new Vector3(7, 8, 9), 25, a, null, 0, AiNoiseSource.Footstep),
        };
        world.Step();
        foreach (var n in noises) world.Noise.Noise(n);
        world.Combat.Remove(a);   // a leaves the world before the noises are heard
        world.Step();
        Assert.Equal(new[]
        {
            noises[0] with { Cause = null, Tick = 1 }, noises[1] with { Tick = 1 }, noises[2] with { Cause = null, Tick = 1 },
        }, world.Noise.Heard);
        world.Step();
        Assert.Empty(world.Noise.Heard);
    }

    [Fact]
    public void Recent_keeps_60_ticks_and_is_not_hashed()
    {
        var quiet = World();
        var noisy = World();
        noisy.Noise.Noise(new AiNoise(AiSoundType.Danger, Vector3.Zero, 80, null, null, 0, AiNoiseSource.Impact));
        Assert.Single(noisy.Noise.Recent);
        for (int i = 0; i < 60; i++)
        {
            quiet.Step();
            noisy.Step();
        }
        Assert.Single(noisy.Noise.Recent);
        Assert.Empty(noisy.Noise.Heard);
        Assert.Equal(quiet.StateHash(), noisy.StateHash());   // only Recent differs
        noisy.Step();
        Assert.Empty(noisy.Noise.Recent);
    }

    [Fact]
    public void Channel_state_is_in_the_hash()
    {
        var quiet = World();
        var noisy = World();
        Assert.Equal(quiet.StateHash(), noisy.StateHash());
        noisy.Noise.Noise(new AiNoise(AiSoundType.Danger, Vector3.Zero, 80, null, null, 0, AiNoiseSource.Impact));
        Assert.NotEqual(quiet.StateHash(), noisy.StateHash());   // pending
        quiet.Step();
        noisy.Step();
        Assert.NotEqual(quiet.StateHash(), noisy.StateHash());   // heard
        quiet.Step();
        noisy.Step();
        Assert.Equal(quiet.StateHash(), noisy.StateHash());
    }

    /// <summary>A level system that calls back in every phase.</summary>
    private sealed class PhaseProbe(Action<LevelPhase> step) : ILevelSystem
    {
        public void Register(CommandRegistry commands) { }
        public void Step(LevelPhase phase) => step(phase);
        public void Hash(StateHasher hasher) { }
    }
}
