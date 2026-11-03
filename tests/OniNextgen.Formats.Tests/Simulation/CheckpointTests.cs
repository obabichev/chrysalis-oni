using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Continues: what <c>save_game</c> stores and <c>restore_game</c> applies, the stores and the level order (R-BslSave; bsl.md §8.1).</summary>
public class CheckpointTests
{
    internal static readonly Armory Pistols = new(new Dictionary<string, WeaponClass> { ["pistol"] = WeaponClasses.Pistol() }, ParticleLibrary.Empty);

    /// <summary>Our own text: the <c>autosave</c> message.</summary>
    private static GameText Text() => new(TextEncodings.Windows1252, Array.Empty<SubtitleEntry>(),
        new[] { new SubtitleEntry("autosave", Encoding.ASCII.GetBytes("Saved")) }, Array.Empty<TextConsole>(), null);

    /// <summary>Game settings whose autosave, timer tick and timer success slots name impulses of <see cref="Sounds"/>.</summary>
    internal static GameSoundSources GameSounds()
    {
        var events = Enumerable.Repeat("", 18).ToArray();
        events[(int)GameSoundEvent.Autosave] = "autosave_snd";
        events[(int)GameSoundEvent.TimerTick] = "tick_snd";
        events[(int)GameSoundEvent.TimerSuccess] = "success_snd";
        return new GameSoundSources
        {
            Placed = Array.Empty<PlacedSound>(),
            Variants = new Dictionary<string, SoundAnimationTable>(),
            VariantParents = new Dictionary<string, string?>(),
            Classes = new Dictionary<string, OnccSounds>(),
            Events = new GameEventSounds(events, Enumerable.Repeat("", 5).ToArray()),
            Ambients = Array.Empty<string>(),
            Impulses = Array.Empty<string>(),
            Issues = Array.Empty<LoadIssue>(),
        };
    }

    internal static SoundLibrary Sounds() => SoundLibraries.Of(new[] { "autosave_snd", "tick_snd", "success_snd" }
        .SelectMany(n => new SoundRecord[] { SoundLibraries.Impulse(n), SoundLibraries.Group(n, n + ".aif") }));

    /// <summary>A level <paramref name="number"/> world entered at <paramref name="savePoint"/> with <paramref name="store"/>; <c>main</c> runs <paramref name="main"/>. Not started.</summary>
    internal static LevelWorld World(string main, ICheckpointStore? store = null, int savePoint = 0, int number = 1) =>
        LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" }, number: number, armory: Pistols,
                sounds: Sounds(), gameSounds: GameSounds(), text: Text()),
            new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store ?? new MemoryCheckpointStore() });

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static Checkpoint Sample(int level = 1, int point = 2, int health = 150, int max = 0, bool ignore = false) =>
        new(level, point, new Vector3(30, 0, 40), 1.5f, health, max, 0, 2, 1, 3, 1, 0, true, 0, new[] { new WeaponSlot("pistol", 4) }, ignore);

    [Fact]
    public void Save_game_stores_every_field_sets_save_point_and_an_autosave_shows_and_sounds()
    {
        var store = new MemoryCheckpointStore();
        var world = World("sleep 5\nsave_game 3 autosave", store);
        world.Start();
        var player = world.Player!;
        player.Arm(new Weapon(WeaponClasses.Pistol(), 7));
        (player.Inventory.Clips, player.Inventory.Cells, player.Inventory.Hypos, player.Inventory.Shields, player.Inventory.Cloaks, player.Inventory.Lsi) =
            (2, 1, 4, 1, 100, true);
        player.SetHealth(player.MaxHealth / 2);
        player.Inventory.Hypos++;
        Assert.True(player.UseHypo());
        int pending = player.PendingHypo;
        Assert.True(pending > 0);
        player.Controller.Teleport(new Vector3(12, 0, 34));
        Run(world, 5);
        Assert.Null(store.Get(1, 3));
        float facing = player.Facing;   // the save runs in tick 5's Scripts phase, before she moves or turns in it
        Run(world, 1);
        var saved = store.Get(1, 3)!;
        int healthNow = player.Health + player.PendingHypo;
        Assert.Equal(new Checkpoint(1, 3, player.Position, facing, healthNow, player.MaxHealth, player.PendingHypo, 2, 1, 4, 1, saved.Cloaks, true, 0,
            new[] { new WeaponSlot("pistol", 7) }, false), saved);
        Assert.InRange(saved.Cloaks, 90, 99);   // the cloak's ticks run
        Assert.Equal(3, store.Latest(1));
        Assert.Equal(3, world.Variables["save_point"].Int);
        Assert.Equal(saved, world.Flow.Continue);
        Assert.Contains(world.Text.Messages, m => m.Key == "autosave" && m.EndTick == 5 + LevelFlow.AutosaveMessageTicks);
        Assert.Contains(world.Sound.Cues, c => c.Kind == SoundCueKind.Impulse && c.Name == "autosave_snd");
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Restore_game_applies_the_continue_the_level_was_entered_with()
    {
        var store = new MemoryCheckpointStore();
        var probe = World("");
        probe.Start();
        store.Put(Sample(max: probe.Player!.MaxHealth));
        var world = World("restore_game", store, savePoint: 2);
        world.Start();
        var player = world.Player!;
        Assert.Equal(new Vector3(30, 0, 40), player.Position);
        Assert.Equal(1.5f, player.Facing, 5);
        Assert.Equal(150, player.Health);
        Assert.Equal((2, 1, 3, 1, 0, true), (player.Inventory.Clips, player.Inventory.Cells, player.Inventory.Hypos,
            player.Inventory.Shields, player.Inventory.Cloaks, player.Inventory.Lsi));
        Assert.Equal("pistol", player.Weapon?.Class.Name);
        Assert.Equal(4, player.Weapon?.Magazine);
        Assert.True(player.Armed);
        Assert.Equal(0, world.Text.RestoredAt);
        Assert.Equal(2, world.Variables["save_point"].Int);
    }

    /// <summary>
    /// A level with Konoko and four Syndicate guards 50 units ahead, their backs to her (x −60, −20, 20, 60, facing +Z; the
    /// last in alarm group 1), whose
    /// main saves point 1 at tick 30 (from point 0) or restores it, then, 5 ticks on, orders the second guard to attack
    /// her, trips group 1 and makes an interesting noise at her.
    /// </summary>
    private static LevelData AiRetryLevel()
    {
        var guards = new[] { -60f, -20f, 20f, 60f }.Select((x, i) =>
            SpawnTests.Placement((uint)(2 + i), $"guard{i}", x: x) with
            {
                FacingDegrees = 0, Scripts = CharacterScripts.None, AlarmGroups = i == 3 ? 2u : 0u,
            }).ToList();
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        string bsl = "func void main(void)\n{\n" + spawns +
                     "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nsleep 30\nsave_game 1 autosave\n}\n" +
                     "sleep 5\nai2_attack guard1 0\nai2_tripalarm 1\nai2_debug_makesound interesting 300\n}";
        return LevelWorlds.Data(new[] { bsl }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList(),
            armory: Pistols, sounds: Sounds(), gameSounds: GameSounds(), text: Text());
    }

    [Fact]
    public void Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 4: the level saves, then its AIs fight, pursue and glance; a retry from that save point and a fresh
        // load from a copy of the store start every AI at its placement's alert on its job knowing nothing, and stay
        // hash-equal tick for tick.
        var store = new JsonCheckpointStore();
        var first = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { Checkpoints = store });
        first.Start();
        first.Scripts.Execute("chr_invincible 0 1");
        for (int i = 0; i < 40; i++) first.Step();   // tick 40: two glance at the noise, one fights, one pursues the alarm
        var states = first.Ai.Ais.Select(a => a.Brain.State).ToList();
        Assert.Equal(new[] { AiState.Glance, AiState.Combat, AiState.Glance, AiState.Pursuit }, states);
        Assert.All(first.Ai.Ais, a => Assert.NotNull(a.Brain.Ai.Knowledge.Top));

        Assert.Equal(1, store.Latest(1));
        var retry = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = store });
        var fresh = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = JsonCheckpointStore.Parse(store.ToJson()) });
        retry.Start();
        fresh.Start();
        retry.Step();
        fresh.Step();
        Assert.Equal(4, retry.Ai.Ais.Count());
        Assert.All(retry.Ai.Ais, a =>
        {
            Assert.Equal((AiState.Job, a.Character.Placement!.InitialAlert, 0), (a.Brain.State, a.Brain.Ai.Alert.Level, a.Brain.Ai.Knowledge.Contacts.Count));
            Assert.Null(a.Brain.ForcedTarget);
        });
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();   // the old world goes on beside the retry: nothing of it reaches the new one
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Contains(AiState.Combat, retry.Ai.Ais.Select(a => a.Brain.State));   // the retry's main alerted them again
        Assert.Equal(0, retry.Log.Errors);
    }

    /// <summary>
    /// Three guards with a MELE profile (<see cref="MeleeSamples.Gang"/>) set on an invincible Konoko; main saves point 1
    /// 275 ticks in (from point 0) or restores it before they are set on her.
    /// </summary>
    private static LevelWorld MeleeRetryLevel(ICheckpointStore store, int savePoint)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(3, before: "if (save_point eq 1)\n{\nrestore_game\n}\n",
                after: "if (save_point eq 0)\n{\nsleep 275\nsave_game 1 autosave\n}\n", armory: Pistols, sounds: Sounds(),
                gameSounds: GameSounds(), text: Text()),
            new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store });
        world.Start();
        return world;
    }

    [Fact]
    public void Retry_while_ais_fight_hand_to_hand_resets_techniques_tokens_and_dazes()
    {
        // Review Focus 1 (5b-3): the level saves while two guards hold Konoko's attack tokens mid-technique and the third
        // lies dazed; a retry from that save point and a fresh load from a copy of the store start with no technique, no
        // token and no daze, and stay hash-equal tick for tick (the hash covers every melee body and the tokens).
        var store = new JsonCheckpointStore();
        var first = MeleeRetryLevel(store, 0);
        var guards = Enumerable.Range(0, 3).Select(i => (ScriptedBrain)first.Characters.Find(BslValue.Of($"g{i}"))!.Brain).ToList();
        bool knocked = false;
        for (int i = 0; i < 300 && store.Latest(1) != 1; i++)
        {
            if (!knocked && first.Tick >= 180)   // the third guard is knocked down as soon as its state allows
                knocked = guards[2].Character.Fighter.Controller.TryStart(AnimationType.KnockdownHead, force: true) is not null;
            first.Step();
        }
        Assert.Equal(1, store.Latest(1));
        Assert.Equal(2, first.Combat.MeleeTokens.Holders(first.Player!).Count);
        Assert.Contains(guards, g => g.Melee.Current is not null);
        Assert.True(guards[2].Melee.DazedUntil > first.Tick, "the third guard lies dazed");

        var retry = MeleeRetryLevel(store, 1);
        var fresh = MeleeRetryLevel(JsonCheckpointStore.Parse(store.ToJson()), 1);
        Assert.Empty(retry.Combat.MeleeTokens.Members(retry.Player!));
        Assert.All(retry.Ai.Ais, a =>
        {
            Assert.Null(a.Brain.Melee.Current);
            Assert.Equal(-1, a.Brain.Melee.DazedUntil);
            Assert.Null(CharacterLabel.Melee(a.Brain));
        });
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();   // the old fight goes on beside the retry: nothing of it reaches the new one
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.All(retry.Ai.Ais, a => Assert.True(a.Brain.Ai.InMelee));   // the retry's main set them on her again
        Assert.Equal(0, retry.Log.Errors);
    }

    /// <summary>
    /// The comb (<see cref="NavOverlayTests.Comb"/>) with door 1 in its frame (activation radius 12): the porter at
    /// (216, 0, 6) and twelve walkers (w0–w11) below the wall, all TCTF, Konoko far outside every room. Main saves point 1
    /// (from point 0) with the porter sent through the door to flag 1 (276, 0, 6) at once and the walkers sent above the
    /// wall to flag 2 (100, 0, 40) at tick 28, so that the save, a tick later, finds the porter at the closed door,
    /// some walkers on their routes and the rest queued for the search budget; or it restores point 1.
    /// </summary>
    private static LevelWorld NavRetryLevel(ICheckpointStore store, int savePoint)
    {
        var porter = SpawnTests.Placement(2, "porter", team: CharacterTeam.TCTF) with { Position = new Vector3(216, 0, 6), Scripts = CharacterScripts.None };
        var walkers = Enumerable.Range(0, 12).Select(i => SpawnTests.Placement((uint)(3 + i), $"w{i}", team: CharacterTeam.TCTF) with
        {
            Position = new Vector3(8 + i % 6 * 24, 0, 116 + i / 6 * 24), Scripts = CharacterScripts.None,
        });
        string send = string.Concat(Enumerable.Range(0, 12).Select(i => $"ai2_movetoflag w{i} 2\n"));
        string main = "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nai2_movetoflag porter 1\nsleep 28\n" + send +
                      "sleep 1\nsave_game 1 autosave\n}";
        return NavWorlds.World(NavOverlayTests.Comb(), new Vector3(-400, 0, -400), new[] { porter }.Concat(walkers).ToList(),
            new[] { NavWorlds.Door(1, new Vector3(240, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { PathFollowerTests.Flag(1, 276, 6), PathFollowerTests.Flag(2, 100, 40) }, main: main,
            options: new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store }, doorHalfWidth: 8);
    }

    [Fact]
    public void Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 5 (5b-2): the level saves while one AI waits at a closed door, others walk their routes and the rest
        // wait for the search budget; a retry from that save point and a fresh load from a copy of the store start with no
        // route, no wait and no queue, and stay hash-equal tick for tick while the old world goes on beside them.
        var store = new JsonCheckpointStore();
        var first = NavRetryLevel(store, 0);
        int saved = -1;
        for (int i = 0; i < 60 && saved < 0; i++)
        {
            first.Step();
            if (store.Latest(1) == 1) saved = first.Tick;
        }
        Assert.True(saved > 0, "saved");
        var porter = CharacterLabel.MoverOf(first, first.Characters.Find(BslValue.Of("porter"))!.Fighter);
        Assert.Equal(NavMoveState.WaitingForDoor, porter?.State);
        var walkers = Enumerable.Range(0, 12).Select(i => first.Characters.Find(BslValue.Of($"w{i}"))!.Fighter).ToList();
        Assert.Contains(walkers, w => CharacterLabel.MoverOf(first, w) is { State: NavMoveState.Walking, Route: not null });
        Assert.NotEmpty(first.Nav.Queue);

        var retry = NavRetryLevel(store, 1);
        var fresh = NavRetryLevel(JsonCheckpointStore.Parse(store.ToJson()), 1);
        retry.Step();
        fresh.Step();
        Assert.Empty(retry.Nav.Queue);
        Assert.All(retry.Ai.Ais, a => Assert.Null(CharacterLabel.MoverOf(retry, a.Character.Fighter)));
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Equal(0, retry.Log.Errors);
        Assert.Equal(0, first.Log.Errors);
    }

    [Fact]
    public void Health_is_scaled_when_the_maximum_differs()
    {
        var store = new MemoryCheckpointStore();
        store.Put(Sample(health: 50, max: 100));
        var world = World("restore_game", store, savePoint: 2);
        world.Start();
        Assert.Equal(50 * world.Player!.MaxHealth / 100, world.Player.Health);
    }

    [Fact]
    public void An_ignore_continue_and_a_missing_one_restore_nothing_but_still_count_as_a_restore()
    {
        var world = World("sleep 3\nrestore_game", savePoint: 1);   // level 1's built-in save point 1
        world.Start();
        Assert.True(world.Flow.Continue!.Ignore);
        var start = world.Player!.Position;
        int health = world.Player.Health;
        Run(world, 4);
        Assert.Equal(start, world.Player.Position);
        Assert.Equal(health, world.Player.Health);
        Assert.Equal(3, world.Text.RestoredAt);

        var other = World("restore_game", savePoint: 1, number: 2);   // only level 1 has it
        other.Start();
        Assert.Null(other.Flow.Continue);
        Assert.Contains(other.Log.Diagnostics, d => d.Message.Contains("no continue"));
        Assert.Equal(0, other.Text.RestoredAt);
        Assert.Equal(0, other.Log.Errors);
    }

    [Fact]
    public void Save_points_past_9_are_refused()
    {
        var store = new MemoryCheckpointStore();
        var world = World("save_game 10", store);
        world.Start();
        Assert.Null(store.Latest(1));
        Assert.Equal(0, world.Variables["save_point"].Int);
    }

    [Fact]
    public void A_json_store_round_trips_and_keeps_each_levels_latest_point()
    {
        var store = new JsonCheckpointStore();
        store.Put(Sample(point: 5));
        store.Put(Sample(level: 2, point: 1, ignore: true) with { Weapons = Array.Empty<WeaponSlot>(), Position = new Vector3(-1.25f, 2.5e-3f, 1e6f) });
        store.Put(Sample(point: 3));
        var json = store.ToJson();
        var back = JsonCheckpointStore.Parse(json);
        Assert.Equal(store.Get(1, 5), back.Get(1, 5));
        Assert.Equal(store.Get(1, 3), back.Get(1, 3));
        Assert.Equal(store.Get(2, 1), back.Get(2, 1));
        Assert.Equal(3, back.Latest(1));
        Assert.Equal(1, back.Latest(2));
        Assert.Null(back.Latest(3));
        Assert.Equal(json, back.ToJson());
        back.Clear(1);
        Assert.Null(back.Get(1, 5));
        Assert.Null(back.Latest(1));
        Assert.NotNull(back.Get(2, 1));
        Assert.Null(JsonCheckpointStore.Parse("").Latest(1));
        Assert.Throws<FormatException>(() => JsonCheckpointStore.Parse("{\"version\":1}"));
        Assert.Throws<FormatException>(() => JsonCheckpointStore.Parse("not json"));
    }

    [Theory]
    [InlineData("{\"version\":1,\"latest\":{\"99999999999\":1},\"checkpoints\":[]}")]   // OverflowException
    [InlineData("{\"version\":1,\"latest\":{\"x\":1},\"checkpoints\":[]}")]
    [InlineData("{\"version\":1,\"latest\":{},\"checkpoints\":[{\"level\":1}]}")]
    [InlineData("{\"version\":1,\"latest\":{},\"checkpoints\":[{\"level\":1,\"savePoint\":1,\"position\":[1]}]}")]
    [InlineData("[]")]
    [InlineData("{\"version\":\"1\"}")]
    public void Any_malformed_continue_file_is_a_format_error(string json)
    {
        Assert.Throws<FormatException>(() => JsonCheckpointStore.Parse(json));
    }

    [Fact]
    public void A_corrupt_or_missing_continue_file_loads_as_an_empty_store_with_a_warning()
    {
        using var dir = new TempDir();
        var warnings = new List<string>();
        string corrupt = dir.Write("checkpoints-ae.json", Encoding.UTF8.GetBytes("{\"version\":1,\"latest\":{\"99999999999\":1},\"checkpoints\":[]}"));
        Assert.Null(JsonCheckpointStore.Load(corrupt, warnings.Add).Latest(1));
        Assert.Single(warnings);
        Assert.Null(JsonCheckpointStore.Load(Path.Combine(dir.Path, "none.json"), warnings.Add).Latest(1));
        Assert.Single(warnings);   // a missing file is simply no continues
    }

    [Fact]
    public void A_store_is_saved_atomically_and_each_data_set_has_its_own_file()
    {
        Assert.NotEqual(JsonCheckpointStore.FileName(DataEdition.AnniversaryEdition), JsonCheckpointStore.FileName(DataEdition.Vanilla));
        using var dir = new TempDir();
        string ae = Path.Combine(dir.Path, JsonCheckpointStore.FileName(DataEdition.AnniversaryEdition));
        string vanilla = Path.Combine(dir.Path, JsonCheckpointStore.FileName(DataEdition.Vanilla));
        var store = new JsonCheckpointStore();
        store.Put(Sample(point: 5));
        store.Save(ae);
        store.Put(Sample(point: 3));
        store.Save(ae);   // over the existing file
        var warnings = new List<string>();
        Assert.Equal(3, JsonCheckpointStore.Load(ae, warnings.Add).Latest(1));
        Assert.Null(JsonCheckpointStore.Load(vanilla, warnings.Add).Latest(1));
        Assert.Empty(warnings);
        Assert.Equal(new[] { ae }, Directory.GetFiles(dir.Path));   // no temporary file left behind
    }

    [Fact]
    public void The_level_order_skips_the_levels_that_are_not_played()
    {
        Assert.Equal(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 }, LevelOrder.Numbers);
        Assert.Equal(2, LevelOrder.Next(1));
        Assert.Equal(6, LevelOrder.Next(4));
        Assert.Equal(18, LevelOrder.Next(14));
        Assert.Null(LevelOrder.Next(19));
    }

    private static LevelWorld GunRetryLevel(ICheckpointStore store, int savePoint)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(3, before: "if (save_point eq 1)\n{\nrestore_game\n}\n",
                after: "if (save_point eq 0)\n{\nsleep 200\nsave_game 1 autosave\n}\n", armory: MeleeSamples.ArmedPistols, sounds: Sounds(),
                gameSounds: GameSounds(), text: Text(), weapon: "pistol"),
            new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store });
        world.Start();
        return world;
    }

    [Fact]
    public void Retry_mid_firefight_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 1 (5b-4): the level saves while three armed guards shoot Konoko (bursts in flight, shot groups and
        // charge stops drawn); a retry and a fresh load from a copy of the store stay hash-equal tick for tick (the hash
        // covers every gun body, gun search and dodge).
        var store = new JsonCheckpointStore();
        var first = GunRetryLevel(store, 0);
        for (int i = 0; i < 300 && store.Latest(1) != 1; i++) first.Step();
        Assert.Equal(1, store.Latest(1));
        Assert.Contains(first.Ai.Ais, a => a.Brain.Gun.Pulls > 0);
        var retry = GunRetryLevel(store, 1);
        var fresh = GunRetryLevel(JsonCheckpointStore.Parse(store.ToJson()), 1);
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Contains(retry.Ai.Ais, a => a.Brain.Gun.Pulls > 0);
        Assert.Equal(0, retry.Log.Errors);
    }

    [Fact]
    public void Two_runs_of_a_firefight_hash_alike_and_the_hash_sees_the_gun_state()
    {
        var a = GunRetryLevel(new JsonCheckpointStore(), 0);
        var b = GunRetryLevel(new JsonCheckpointStore(), 0);
        for (int i = 0; i < 400; i++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.StateHash(), b.StateHash());
        }
        var brain = a.Ai.Ais.First().Brain;
        brain.Gun.WildShotDue = !brain.Gun.WildShotDue;   // a gun body's state alone changes the hash
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
