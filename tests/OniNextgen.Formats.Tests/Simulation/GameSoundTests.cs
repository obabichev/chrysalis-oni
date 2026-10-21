using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Game sounds from the data (sound.md §7): animation and variant sounds, footsteps by floor material, pain, doors.</summary>
public class GameSoundTests
{
    private static readonly string[] Impacts =
    {
        "Footstep_Walk", "Footstep_RunMain", "Footstep_Crouch", "Fall_Slide", "Fall_Land", "Fall_LandHard", "Fall_Knockdown",
        "Fall_Knockdown", "Fall_Knockdown", "Footstep_Turn", "Footstep_RunStart", "Footstep_SingleStep", "Footstep_RunStop",
        "Footstep_WalkStop", "Footstep_RunSprint",
    };

    private static readonly string[] Names =
    {
        "kon_pnch_lt", "kon_snz", "kick_any", "kick_light", "kick_heavy", "big_crack", "kon_w_metal", "kon_r_concrete", "door2_shrt",
        "door_fail", "door_lock", "konoko_hurt_light", "konoko_hurt_medium", "konoko_death",
    };

    private static SoundAnimationEntry E(string type, string modifier, string impulse) => new(0, modifier, type, "", impulse);

    /// <summary>
    /// Konoko's variant (<c>konoko</c> → <c>any</c>): her punch, an assignment to <c>KONOKOidle_spec3</c> at frame 45;
    /// the Any variant's kicks by damage. Her class <c>konoko</c> (the test setup's name) with the data's 15 impact names
    /// and the Light modifier; the event sounds door fail and door lock.
    /// </summary>
    internal static GameSoundSources Sources() => new()
    {
        Placed = Array.Empty<PlacedSound>(),
        Variants = new Dictionary<string, SoundAnimationTable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Konoko"] = new("Konoko", new[] { E("Punch", "Any", "kon_pnch_lt"), new SoundAnimationEntry(45, "Any", "Animation", "KONOKOidle_spec3", "kon_snz") }),
            ["Any"] = new("Any", new[]
            {
                E("Kick", "Any", "kick_any"), E("Kick", "Light Damage", "kick_light"), E("Kick", "Heavy Damage", "kick_heavy"),
            }),
        },
        VariantParents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["konoko"] = "any", ["any"] = null },
        Classes = new Dictionary<string, OnccSounds>
        {
            ["konoko"] = new("konoko_hurt_light", "konoko_hurt_medium", "konoko_hurt_heavy", "konoko_death", 0.5f, Impacts, "Light", "konoko"),
        },
        Events = new GameEventSounds(new[] { "", "door_fail", "door_lock" }.Concat(Enumerable.Repeat("", 15)).ToArray(),
            Enumerable.Repeat("", 5).ToArray()),
        Ambients = Array.Empty<string>(),
        Impulses = Array.Empty<string>(),
        Issues = Array.Empty<LoadIssue>(),
    };

    /// <summary>Footsteps: Footstep_Walk → Footstep; on Metal (texture FLOORMETAL) light steps clank, on Default they thud.</summary>
    private static ImpactData ImpactTable() => new(
        new ImpactEffectTable(new[] { "Footstep", "Footstep_Walk" }, new[] { "Default", "Metal" }, new[]
        {
            new ImpactEffect(0, 0, ImpactComponent.Impact, ImpactModifier.Light, "kon_r_concrete", Array.Empty<ImpactEffectParticle>()),
            new ImpactEffect(0, 1, ImpactComponent.Impact, ImpactModifier.Medium, "md_w_metal", Array.Empty<ImpactEffectParticle>()),
            new ImpactEffect(0, 1, ImpactComponent.Impact, ImpactModifier.Light, "kon_w_metal", Array.Empty<ImpactEffectParticle>()),
        }),
        new Dictionary<string, string?> { ["Footstep_Walk"] = "Footstep", ["Footstep"] = null },
        new Dictionary<string, string?> { ["Metal"] = "Default", ["Default"] = null },
        new Dictionary<string, string> { ["FLOORMETAL"] = "Metal" });

    /// <summary>The player and <c>thug</c> (Syndicate) on a floor of <paramref name="texture"/>, with the sources above and the doors. Started.</summary>
    private static LevelWorld World(string main = "", string? texture = null, params LevelDoor[] doors)
    {
        var floor = new BoxCollisionWorld().Add(new Vector3(-1000, -10, -1000), new Vector3(1000, 0, 1000), texture);
        var library = SoundLibraries.Of(Names.SelectMany(n => new SoundRecord[] { SoundLibraries.Impulse(n), SoundLibraries.Group(n, n + ".aif") }));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            placements: new[] { LevelWorlds.Player(), SpawnTests.Placement(2, "thug") }, objects: LevelWorlds.Objects(doors: doors),
            particles: ParticleLibrary.Load(new Dictionary<string, ParticleClassRecord>(), Array.Empty<string>(), ImpactTable()),
            sounds: library, gameSounds: Sources());
        var world = LevelWorlds.World(data, collision: floor);
        world.Start();
        return world;
    }

    /// <summary>The impulses cued over <paramref name="ticks"/> ticks, as (name, tick).</summary>
    private static List<(string, int)> Impulses(LevelWorld world, int ticks)
    {
        var heard = new List<(string, int)>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            heard.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => (c.Name, c.Tick)));
        }
        return heard;
    }

    /// <summary>A 60-frame standing animation of type <paramref name="type"/> with the given sounds, footsteps and a blow of <paramref name="damage"/>.</summary>
    private static MoveAnimation Anim(string name, T type, TramSound[]? sounds = null, TramFootstep[]? steps = null, int damage = 0) => new()
    {
        Attacks = damage > 0 ? new[] { CombatAnimations.Part(5, 8, damage, T.HitHead) } : Array.Empty<TramAttack>(),
        Name = "TRAM" + name, Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 60,
        Velocities = new Vector2[60], Heights = new float[60], Sounds = sounds ?? Array.Empty<TramSound>(),
        Footsteps = steps ?? Array.Empty<TramFootstep>(),
    };

    [Fact]
    public void A_punch_plays_konokos_punch_and_kicks_fall_back_to_the_any_variant_by_damage()
    {
        var world = World("chr_animate 0 KONCOMcomb_p");
        Assert.Equal(new[] { ("kon_pnch_lt", 0) }, Impulses(world, 3));
        var konoko = world.Player!;
        Assert.Equal("kick_light", world.GameSounds.VariantSound(konoko, konoko.Moves.Find("KONCOMcomb_k")!));     // 5 damage
        // 10 damage is medium: the Any variant has no medium kick, so its last Any entry plays.
        Assert.Equal("kick_any", world.GameSounds.VariantSound(konoko, konoko.Moves.Find("KONCOMkick_heavy")!));
        Assert.Equal("kick_heavy", world.GameSounds.VariantSound(konoko, Anim("kick20", T.Kick, damage: 20)));
        Assert.Equal("kick_any", world.GameSounds.VariantSound(konoko, Anim("kick0", T.Kick)));
        Assert.Null(world.GameSounds.VariantSound(konoko, Anim("still", T.Stand)));
    }

    [Fact]
    public void An_assignment_by_name_plays_on_its_frame_and_tram_sounds_play_on_theirs()
    {
        var world = World();
        var c = world.Player!.Controller;
        c.PlayScripted(Anim("KONOKOidle_spec3", T.StandSpecial, sounds: new[] { new TramSound("big_crack", 10) }), 59, 0);
        var heard = Impulses(world, 60);
        Assert.Equal(new[] { "big_crack", "kon_snz" }, heard.Select(h => h.Item1));
        Assert.Equal(35, heard[1].Item2 - heard[0].Item2);
    }

    [Fact]
    public void A_footstep_plays_the_floors_material_sound_for_the_class_modifier()
    {
        foreach (var (texture, sound) in new[] { ("FLOORMETAL", "kon_w_metal"), ((string?)null, "kon_r_concrete") })
        {
            var world = World(texture: texture);
            world.Player!.Controller.PlayScripted(Anim("walk_test", T.Walk, steps: new[] { new TramFootstep(3, FootstepType.Left) }), 30, 0);
            Assert.Equal(new[] { sound }, Impulses(world, 10).Select(h => h.Item1));
        }
    }

    [Fact]
    public void A_hit_queues_the_hurt_sound_for_7_ticks_and_death_plays_the_death_sound()
    {
        var world = World("ai2_spawn thug");
        var thug = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        thug.Brain = IdleBrain.Instance;
        thug.Controller.Place(new Vector3(0, 0, 10), MathF.PI);
        world.Scripts.Execute("chr_animate thug KONCOMcomb_p");
        int? hit = null;
        var heard = new List<(string, int)>();
        for (int i = 0; i < 30; i++)
        {
            heard.AddRange(Impulses(world, 1));
            if (hit is null && world.Combat.Hits.Any(h => h.Victim == world.Player && h.Damage > 0)) hit = world.Tick - 1;
        }
        Assert.NotNull(hit);
        Assert.Equal(new[] { hit.Value + GameSounds.PainDelayTicks }, heard.Where(h => h.Item1 == "konoko_hurt_light").Select(h => h.Item2));
        world.Scripts.Execute("sleep 1\nchr_set_health 0 0");   // in a tick's Scripts phase: the death is that tick's event
        Assert.Contains(Impulses(world, 2), h => h.Item1 == "konoko_death");
    }

    [Fact]
    public void Doors_play_their_open_and_close_sounds_and_the_lock_and_fail_events_at_the_door()
    {
        var door = DoorTests.Door(1);
        var manual = DoorTests.Door(2, DoorFlags.InDoorFrame | DoorFlags.Manual, x: 200);
        var world = World("door_open 1\ndoor_lock 1\ndoor_lock 1\ndoor_lock 2", null, door, manual);
        var heard = world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => (c.Name, c.Position)).ToList();
        Assert.Equal(new[]
        {
            ("door2_shrt", (Vector3?)door.Object.Position), ("door_lock", door.Object.Position), ("door_lock", manual.Object.Position),
        }, heard);
        // Closing once the hold is over: opened before tick 0, so on tick 229 (Task 16: N + 230).
        Assert.Equal(new[] { ("door2_shrt", 229) }, Impulses(world, 300).Where(h => h.Item2 > 0));
        Assert.False(world.Doors.TryOpenManual(world.Player!, world.Doors.All[1]));
        Assert.Equal(new[] { "door_fail" }, world.Sound.Cues.Select(c => c.Name));
        Assert.Empty(world.Data.Sounds.Warnings);
    }
}
