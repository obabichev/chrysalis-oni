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
            (2, 1, 4, 1, 1, true);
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
        Assert.Equal(new Checkpoint(1, 3, player.Position, facing, healthNow, player.MaxHealth, player.PendingHypo, 2, 1, 4, 1, 1, true, 0,
            new[] { new WeaponSlot("pistol", 7) }, false), saved);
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
}
