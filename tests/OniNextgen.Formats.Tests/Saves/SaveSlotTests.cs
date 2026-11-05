using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The save slot model: a slot's points, its JSON, damage, the three slots and Continue, the slot-backed store (milestone 6 Task 4).</summary>
public class SaveSlotTests
{
    internal static readonly DateTimeOffset T0 = new(2026, 10, 24, 9, 30, 0, TimeSpan.Zero);

    internal static Checkpoint Point(int level, int savePoint, int health = 150) =>
        new(level, savePoint, new Vector3(30.5f, -2.25f, 40), 1.5f, health, 200, 10, 2, 1, 3, 1, 0, true, 0,
            new[] { new WeaponSlot("w1_tap", 7), new WeaponSlot("w3_phr", 0) }, Ignore: false);

    private static readonly int[] AllLevels = LevelOrder.Numbers.ToArray();

    [Fact]
    public void New_slot_has_its_difficulty_and_no_last_point()
    {
        var slot = SaveSlot.New(2, Difficulty.Hard, T0);
        Assert.Equal(2, slot.Number);
        Assert.Equal(SlotState.Ready, slot.State);
        Assert.Equal(Difficulty.Hard, slot.Difficulty);
        Assert.Equal(T0, slot.Created);
        Assert.Equal(T0, slot.Written);
        Assert.Equal(0, slot.PlaySeconds);
        Assert.Null(slot.Last);
        Assert.Empty(slot.Reached);
        Assert.Null(slot.Checkpoints.Latest(1));
        Assert.Equal(SlotState.Empty, SaveSlot.Empty(3).State);
        var damaged = SaveSlot.Damaged(1, "truncated");
        Assert.Equal(SlotState.Damaged, damaged.State);
        Assert.Equal("truncated", damaged.DamageReason);
    }

    [Fact]
    public void Recording_a_checkpoint_sets_last_reached_latest_and_written()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var later = T0.AddMinutes(12);
        slot.Record(Point(1, 2), later);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Equal(new[] { 0, 2 }, slot.Reached[1].Order());
        Assert.Equal(2, slot.Checkpoints.Latest(1));
        Assert.Equal(Point(1, 2), slot.Checkpoints.Get(1, 2));
        Assert.Equal(later, slot.Written);
        Assert.Equal(T0, slot.Created);
    }

    [Fact]
    public void Reaching_a_level_adds_its_start()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(2, 0, T0.AddHours(1));
        Assert.Equal(new SavePointRef(2, 0), slot.Last);
        Assert.Equal(new[] { 0 }, slot.Reached[2].Order());
        slot.Reach(3, 4, T0.AddHours(2));
        Assert.Equal(new[] { 0, 4 }, slot.Reached[3].Order());
        Assert.Null(slot.Checkpoints.Latest(3));   // reaching stores no continue
    }

    [Fact]
    public void Load_list_shows_only_points_reached_in_this_slot_per_level()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(1, 0, T0);
        slot.Record(Point(1, 3), T0);
        slot.Record(Point(1, 1), T0);
        slot.Reach(2, 0, T0);
        slot.Record(Point(2, 2), T0);
        var other = SaveSlot.New(2, Difficulty.Normal, T0);
        other.Record(Point(4, 5), T0);
        var list = slot.LoadList(AllLevels, unlockAll: false);
        Assert.Equal(new[] { (1, 0), (1, 1), (1, 3), (2, 0), (2, 2) }, list.Select(e => (e.Level, e.SavePoint)));
        Assert.All(list, e => Assert.True(e.Available));
        Assert.All(list, e => Assert.Null(e.UnavailableKey));
    }

    [Fact]
    public void Unlock_all_adds_every_level_start()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Record(Point(2, 3), T0);
        var levels = new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 };   // vanilla's playable levels
        var list = slot.LoadList(levels, unlockAll: true);
        Assert.Equal(levels.Select(l => (l, 0)).Append((2, 3)).OrderBy(e => e.Item1).ThenBy(e => e.Item2),
            list.Select(e => (e.Level, e.SavePoint)));
        Assert.Empty(SaveSlot.New(1, Difficulty.Normal, T0).LoadList(levels, unlockAll: false));
    }

    [Fact]
    public void Load_list_greys_out_levels_the_data_set_lacks()
    {
        // Review Focus 4: a migrated or copied slot names level 12, which vanilla has no level of.
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Record(Point(11, 2), T0);
        slot.Record(Point(12, 1), T0);
        var list = slot.LoadList(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 }, unlockAll: false);
        Assert.Equal(new[] { (11, 0, true), (11, 2, true), (12, 0, false), (12, 1, false) }, list.Select(e => (e.Level, e.SavePoint, e.Available)));
        Assert.All(list.Where(e => !e.Available), e => Assert.Equal("load.missing_level", e.UnavailableKey));
    }

    [Fact]
    public void Json_round_trip_keeps_everything()
    {
        var slot = SaveSlot.New(3, Difficulty.Easy, T0);
        slot.Record(Point(1, 2), T0.AddMinutes(5));
        slot.Record(Point(1, 4, health: 80) with { Ignore = true, Weapons = Array.Empty<WeaponSlot>() }, T0.AddMinutes(9));
        slot.Record(Point(1, 2, health: 120), T0.AddMinutes(11));   // point 2 again: the latest of level 1 is 2
        slot.Reach(2, 0, T0.AddMinutes(20));
        slot.AddPlayTime(1234.5);
        string json = SlotJson.Write(slot);
        var back = SlotJson.Read(3, json);
        Assert.Equal(SlotState.Ready, back.State);
        Assert.Equal(3, back.Number);
        Assert.Equal(Difficulty.Easy, back.Difficulty);
        Assert.Equal(slot.Created, back.Created);
        Assert.Equal(slot.Written, back.Written);
        Assert.Equal(1234.5, back.PlaySeconds);
        Assert.Equal(new SavePointRef(2, 0), back.Last);
        Assert.Equal(new[] { 1, 2 }, back.Reached.Keys.Order());
        Assert.Equal(new[] { 0, 2, 4 }, back.Reached[1].Order());
        Assert.Equal(new[] { 0 }, back.Reached[2].Order());
        Assert.Equal(2, back.Checkpoints.Latest(1));
        Assert.Equal(slot.Checkpoints.Get(1, 2), back.Checkpoints.Get(1, 2));
        Assert.Equal(slot.Checkpoints.Get(1, 4), back.Checkpoints.Get(1, 4));
        Assert.Equal(json, SlotJson.Write(back));
        Assert.Contains("\"difficulty\": \"easy\"", json);
        Assert.Contains("\"written\": \"2026-10-24T09:50:00.0000000Z\"", json);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{\"version\":1,\"difficulty\":\"normal\",\"created\":\"2026-10-24T09:30:00Z\",\"wri", "JSON")]
    [InlineData("{\"version\":2}", "version 2")]
    [InlineData("[]", "object")]
    [InlineData("{\"version\":1}", "difficulty")]
    [InlineData(Valid, null)]
    public void A_truncated_slot_file_loads_as_damaged(string json, string? reason)
    {
        // Review Focus 1: a file cut off by a crash, an empty one, a future version, a hand-edited one.
        if (reason is null)
        {
            Assert.Equal(SlotState.Ready, SlotJson.Read(1, json).State);
            return;
        }
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, json));
        Assert.Contains(reason, error.Message);
    }

    private const string Valid = "{\"version\":1,\"difficulty\":\"hard\",\"created\":\"2026-10-24T09:30:00Z\",\"written\":\"2026-10-24T09:30:00Z\"," +
        "\"playSeconds\":0,\"last\":{\"level\":1,\"savePoint\":0},\"reached\":{\"1\":[0]},\"latest\":{},\"checkpoints\":[]}";

    [Theory]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":99,\"savePoint\":0}", "level 99")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"1\":[0,-1]}", "save point -1")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"5\":[0]}", "level 5")]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":1,\"savePoint\":3}", "not reached")]
    [InlineData("\"difficulty\":\"hard\"", "\"difficulty\":\"nightmare\"", "difficulty")]
    [InlineData("\"playSeconds\":0", "\"playSeconds\":-5", "play time")]
    [InlineData("\"created\":\"2026-10-24T09:30:00Z\"", "\"created\":\"yesterday\"", "created")]
    [InlineData("\"checkpoints\":[]", "\"checkpoints\":[{\"level\":1}]", "checkpoint")]
    [InlineData("\"latest\":{}", "\"latest\":{\"1\":10}", "save point 10")]
    public void Out_of_range_values_make_a_slot_damaged(string from, string to, string reason)
    {
        Assert.Contains(from, Valid);
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, Valid.Replace(from, to)));
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void Three_slots_are_independent()
    {
        var slots = new SaveSlots(new[] { SaveSlot.New(1, Difficulty.Easy, T0), SaveSlot.Empty(2), SaveSlot.New(3, Difficulty.Hard, T0) });
        slots[1].Record(Point(1, 2), T0);
        var two = SaveSlot.New(2, Difficulty.Normal, T0.AddDays(1));
        two.Record(Point(2, 5), T0.AddDays(1));
        slots.Set(two);
        Assert.Same(two, slots[2]);
        Assert.Equal(2, slots[1].Checkpoints.Latest(1));
        Assert.Null(slots[1].Checkpoints.Latest(2));
        Assert.Null(slots[3].Checkpoints.Latest(2));
        Assert.Null(slots[3].Last);
        Assert.Equal(Difficulty.Easy, slots[1].Difficulty);
        Assert.Equal(Difficulty.Hard, slots[3].Difficulty);
        Assert.Equal(new[] { 1, 2, 3 }, slots.All.Select(s => s.Number));
        Assert.Throws<ArgumentException>(() => new SaveSlots(new[] { SaveSlot.Empty(1), SaveSlot.Empty(2) }));
        Assert.Throws<ArgumentException>(() => new SaveSlots(new[] { SaveSlot.Empty(1), SaveSlot.Empty(3), SaveSlot.Empty(2) }));
    }

    [Fact]
    public void Continue_is_the_most_recently_written_ready_slot()
    {
        var one = SaveSlot.New(1, Difficulty.Normal, T0);
        one.Record(Point(2, 1), T0.AddHours(3));
        var two = SaveSlot.New(2, Difficulty.Hard, T0);
        two.Record(Point(1, 2), T0.AddHours(5));
        var three = SaveSlot.New(3, Difficulty.Easy, T0);
        three.Reach(1, 0, T0.AddHours(4));
        var slots = new SaveSlots(new[] { one, two, three });
        Assert.Same(two, slots.ContinueSlot(AllLevels));
        one.Reach(3, 0, T0.AddHours(6));
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Equal(new[] { 1, 2, 3 }, slots.LevelsReached);
    }

    [Fact]
    public void Continue_skips_a_slot_whose_level_the_data_set_lacks()
    {
        // Review Focus 4: the newest slot's last point is in level 12, which vanilla lacks.
        var one = SaveSlot.New(1, Difficulty.Normal, T0);
        one.Record(Point(12, 1), T0.AddHours(2));
        var two = SaveSlot.New(2, Difficulty.Normal, T0);
        two.Record(Point(11, 3), T0.AddHours(1));
        var slots = new SaveSlots(new[] { one, two, SaveSlot.Empty(3) });
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Same(two, slots.ContinueSlot(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 }));
        Assert.Null(slots.ContinueSlot(new[] { 1, 2 }));
    }

    [Fact]
    public void Continue_ignores_damaged_and_empty_slots()
    {
        var fresh = SaveSlot.New(3, Difficulty.Normal, T0);   // no point yet: nothing to continue
        var slots = new SaveSlots(new[] { SaveSlot.Damaged(1, "bad"), SaveSlot.Empty(2), fresh });
        Assert.Null(slots.ContinueSlot(AllLevels));
        Assert.Empty(slots.LevelsReached);
        fresh.Reach(1, 0, T0);
        Assert.Same(fresh, slots.ContinueSlot(AllLevels));
    }

    [Fact]
    public void Slot_store_put_raises_changed_once_per_save()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var clock = T0;
        var store = new SlotCheckpointStore(slot, () => clock);
        var changed = new List<SaveSlot>();
        store.Changed += changed.Add;
        clock = T0.AddMinutes(3);
        store.Put(Point(1, 2));
        Assert.Equal(new[] { slot }, changed);
        Assert.Equal(T0.AddMinutes(3), slot.Written);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Same(slot, store.Slot);
        _ = store.Get(1, 2);
        _ = store.Latest(1);
        store.Clear(2);
        Assert.Single(changed);   // reading and clearing write nothing
    }

    [Fact]
    public void The_griffin_choice_is_kept_in_the_slot_and_its_file()
    {
        // D3: killed_griffen (level 18) is read by did_kill_griffen (level 19); the slot keeps it, written at once; a file
        // without "flags" (every slot before D3) has none set.
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var store = new SlotCheckpointStore(slot, () => T0);
        var changed = new List<SaveSlot>();
        store.Changed += changed.Add;
        Assert.Equal(0, store.StoryFlag(LevelFlow.GriffinFlag));
        Assert.DoesNotContain("flags", SlotJson.Write(slot));
        store.SetStoryFlag(LevelFlow.GriffinFlag, 1);
        store.SetStoryFlag(LevelFlow.GriffinFlag, 1);   // unchanged: nothing to write
        Assert.Single(changed);
        string json = SlotJson.Write(slot);
        Assert.Contains("\"killed_griffen\": 1", json);
        var back = SlotJson.Read(1, json);
        Assert.Equal(1, back.Checkpoints.StoryFlag(LevelFlow.GriffinFlag));
        Assert.Equal(json, SlotJson.Write(back));
    }

    [Fact]
    public void Slot_store_latest_matches_a_memory_store()
    {
        // The 5a contract (ICheckpointStore): Get, Put, Latest and Clear behave as MemoryCheckpointStore's.
        var memory = new MemoryCheckpointStore();
        var store = new SlotCheckpointStore(SaveSlot.New(1, Difficulty.Normal, T0), () => T0);
        foreach (ICheckpointStore s in new ICheckpointStore[] { memory, store })
        {
            s.Put(Point(1, 3));
            s.Put(Point(1, 1));
            s.Put(Point(2, 2));
            s.Put(Point(1, 3, health: 90));
            s.Clear(2);
        }
        foreach (int level in new[] { 1, 2, 3 })
        {
            Assert.Equal(memory.Latest(level), store.Latest(level));
            for (int point = 0; point <= LevelFlow.MaxSavePoint; point++) Assert.Equal(memory.Get(level, point), store.Get(level, point));
        }
        Assert.Equal(3, store.Latest(1));
        Assert.Equal(90, store.Get(1, 3)!.Health);
    }

    /// <summary>The main menu's Load is enabled only when some ready slot has a row the data can load (not every row greyed out).</summary>
    [Fact]
    public void Load_is_possible_only_with_an_available_row()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(3, 0, T0);
        var slots = new SaveSlots(new[] { slot, SaveSlot.Empty(2), SaveSlot.Empty(3) });
        Assert.True(slots.CanLoad(AllLevels, unlockAll: false));
        Assert.False(slots.CanLoad(new[] { 1 }, unlockAll: false));   // level 3 is not in this data set
        Assert.False(SaveSlots.None().CanLoad(AllLevels, unlockAll: false));
    }

    /// <summary>
    /// Unlock all levels from a fresh install (demo D3): Load is enabled with no game anywhere, and an empty slot can be
    /// chosen to start a level in (New Game's difficulty first); a damaged slot still cannot.
    /// </summary>
    [Fact]
    public void Unlock_all_loads_into_an_empty_slot_from_a_fresh_install()
    {
        var none = SaveSlots.None();
        Assert.True(none.CanLoad(AllLevels, unlockAll: true));
        Assert.False(none.CanLoad(Array.Empty<int>(), unlockAll: true));
        Assert.True(none.Loadable(none[2], AllLevels, unlockAll: true));
        Assert.False(none.Loadable(none[2], AllLevels, unlockAll: false));
        Assert.False(none.Loadable(SaveSlot.Damaged(3, "bad"), AllLevels, unlockAll: true));
        Assert.Equal(new[] { 1, 2 }, SaveSlot.Empty(1).LoadList(new[] { 2, 1 }, unlockAll: true).Select(e => e.Level));
    }

    /// <summary>Review Focus 5: a slot's level the data set lacks is listed greyed out, and a chosen row must be Available.</summary>
    [Fact]
    public void A_level_the_data_set_lacks_is_not_offered()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, DateTimeOffset.UnixEpoch);
        slot.Reach(1, 0, DateTimeOffset.UnixEpoch);
        slot.Reach(3, 0, DateTimeOffset.UnixEpoch);
        Assert.Equal(new[] { new ChapterEntry(1, true, null), new ChapterEntry(3, false, "load.missing_level") }, slot.ChapterList(new[] { 1, 2 }, unlockAll: false));
        Assert.Equal(new[] { new ChapterEntry(1, true, null), new ChapterEntry(2, true, null), new ChapterEntry(3, false, "load.missing_level") }, slot.ChapterList(new[] { 1, 2 }, unlockAll: true));
    }

    /// <summary>An autosave must not move Last: <c>until saved</c> and <c>expect continue</c> read it until Task 13.</summary>
    [Fact]
    public void Marking_a_level_reached_keeps_the_last_save_point()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, DateTimeOffset.UnixEpoch);
        slot.Reach(1, 2, DateTimeOffset.UnixEpoch);
        var later = DateTimeOffset.UnixEpoch.AddHours(1);
        slot.MarkLevelReached(3, later);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Equal(later, slot.Written);
        Assert.Contains(3, slot.Reached.Keys);
    }
}
