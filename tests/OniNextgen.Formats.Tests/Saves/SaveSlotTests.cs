using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The save slot model: a slot's levels, its story flags, its JSON, damage, the three slots and Continue (milestone 6 Task 4; mid-level saves Task 13).</summary>
public class SaveSlotTests
{
    internal static readonly DateTimeOffset T0 = new(2026, 10, 24, 9, 30, 0, TimeSpan.Zero);

    private static readonly int[] AllLevels = LevelOrder.Numbers.ToArray();

    [Fact]
    public void New_slot_has_its_difficulty_and_no_last_level()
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
        Assert.Empty(slot.StoryFlags);
        Assert.Equal(SlotState.Empty, SaveSlot.Empty(3).State);
        var damaged = SaveSlot.Damaged(1, "truncated");
        Assert.Equal(SlotState.Damaged, damaged.State);
        Assert.Equal("truncated", damaged.DamageReason);
    }

    [Fact]
    public void Reaching_a_level_makes_it_the_last_and_writes_the_slot()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(2, T0.AddHours(1));
        Assert.Equal(2, slot.Last);
        Assert.Equal(new[] { 2 }, slot.Reached);
        Assert.Equal(T0.AddHours(1), slot.Written);
        slot.Reach(1, T0.AddHours(2));   // back to level 1 from Chapter Select: Continue goes there
        Assert.Equal(1, slot.Last);
        Assert.Equal(new[] { 1, 2 }, slot.Reached);
        Assert.Equal(T0, slot.Created);
    }

    [Fact]
    public void Unlock_all_adds_every_level()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(2, T0);
        var levels = new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 };   // vanilla's playable levels
        Assert.Equal(levels, slot.ChapterList(levels, unlockAll: true).Where(e => e.SavePoint == 0).Select(e => e.Level));
        Assert.Equal(new[] { 2 }, slot.ChapterList(levels, unlockAll: false).Select(e => e.Level));
        Assert.Empty(SaveSlot.New(1, Difficulty.Normal, T0).ChapterList(levels, unlockAll: false));
    }

    [Fact]
    public void Json_round_trip_keeps_everything()
    {
        var slot = SaveSlot.New(3, Difficulty.Easy, T0);
        slot.Reach(1, T0.AddMinutes(5));
        slot.Reach(2, T0.AddMinutes(20));
        slot.SetStoryFlag(LevelFlow.GriffinFlag, 1);
        slot.AddPlayTime(1234.5);
        string json = SlotJson.Write(slot);
        var back = SlotJson.Read(3, json);
        Assert.Equal(SlotState.Ready, back.State);
        Assert.Equal(3, back.Number);
        Assert.Equal(Difficulty.Easy, back.Difficulty);
        Assert.Equal(slot.Created, back.Created);
        Assert.Equal(slot.Written, back.Written);
        Assert.Equal(1234.5, back.PlaySeconds);
        Assert.Equal(2, back.Last);
        Assert.Equal(new[] { 1, 2 }, back.Reached);
        Assert.Equal(1, back.StoryFlag(LevelFlow.GriffinFlag));
        Assert.Equal(json, SlotJson.Write(back));
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"difficulty\": \"easy\"", json);
        Assert.Contains("\"written\": \"2026-10-24T09:50:00.0000000Z\"", json);
        Assert.DoesNotContain("checkpoints", json);
        Assert.DoesNotContain("savePoint", json);
    }

    [Fact]
    public void A_slot_keeps_its_costume_seed_and_one_from_before_it_has_the_fixed_seed()
    {
        // R-Class (ai.md §1.3): the game's costume seed is drawn at New Game and read back with the slot, so every level start of the game draws alike.
        var slot = SaveSlot.New(2, Difficulty.Normal, T0, costumeSeed: -123456789);
        slot.Reach(1, T0);
        string json = SlotJson.Write(slot);
        Assert.Contains("\"costumeSeed\": -123456789", json);
        Assert.Equal(-123456789, SlotJson.Read(2, json).CostumeSeed);
        Assert.Equal(json, SlotJson.Write(SlotJson.Read(2, json)));
        // A slot written before the seed (or an unattended run's, seed 0) has none in its file and reads as the fixed seed.
        Assert.Equal(0, SlotJson.Read(1, Valid).CostumeSeed);
        Assert.DoesNotContain("costumeSeed", SlotJson.Write(SlotJson.Read(1, Valid)));
        Assert.Equal(0, SlotJson.Read(1, Valid1).CostumeSeed);
    }

    [Fact]
    public void A_new_game_draws_its_costume_seed_unless_unattended_or_given()
    {
        var random = new Random(7);
        int first = SaveSlot.NewCostumeSeed(null, unattended: false, random), second = SaveSlot.NewCostumeSeed(null, unattended: false, random);
        Assert.NotEqual(0, first);
        Assert.NotEqual(0, second);
        Assert.NotEqual(first, second);   // two new games, two seeds
        // The checks' runs keep the fixed seed; --costume-seed wins either way.
        Assert.Equal(0, SaveSlot.NewCostumeSeed(null, unattended: true, random));
        Assert.Equal(42, SaveSlot.NewCostumeSeed(42, unattended: true, random));
        Assert.Equal(42, SaveSlot.NewCostumeSeed(42, unattended: false, random));
    }

    [Fact]
    public void A_restore_sets_the_story_flags_back_to_the_saves()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        int changed = 0;
        slot.FlagChanged += _ => changed++;
        slot.SetStoryFlag(LevelFlow.GriffinFlag, 1);
        Assert.True(slot.RestoreStoryFlags(new Dictionary<string, int>()));   // saved before the choice
        Assert.Equal(0, slot.StoryFlag(LevelFlow.GriffinFlag));
        Assert.Empty(slot.StoryFlags);
        Assert.False(slot.RestoreStoryFlags(new Dictionary<string, int>()));
        Assert.True(slot.RestoreStoryFlags(new Dictionary<string, int> { [LevelFlow.GriffinFlag] = 1 }));
        Assert.Equal(1, slot.StoryFlag(LevelFlow.GriffinFlag));
        Assert.Equal(1, changed);   // the caller writes the slot; only SetStoryFlag raised it
    }

    [Fact]
    public void A_slot_keeps_its_story_flags()
    {
        // The Griffin choice (spec issue 8): killed_griffen (level 18) is read by did_kill_griffen (level 19); the slot keeps it and is
        // written at once (FlagChanged); an unchanged value writes nothing; a file without "flags" has none set.
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var changed = new List<SaveSlot>();
        slot.FlagChanged += changed.Add;
        Assert.Equal(0, slot.StoryFlag(LevelFlow.GriffinFlag));
        Assert.DoesNotContain("flags", SlotJson.Write(slot));
        IStoryFlags flags = slot;
        flags.SetStoryFlag(LevelFlow.GriffinFlag, 1);
        flags.SetStoryFlag(LevelFlow.GriffinFlag, 1);   // unchanged: nothing to write
        Assert.Equal(new[] { slot }, changed);
        string json = SlotJson.Write(slot);
        Assert.Contains("\"killed_griffen\": 1", json);
        var back = SlotJson.Read(1, json);
        Assert.Equal(1, back.StoryFlag(LevelFlow.GriffinFlag));
        Assert.Equal(json, SlotJson.Write(back));
        flags.SetStoryFlag(LevelFlow.GriffinFlag, 0);
        Assert.Equal(2, changed.Count);
        Assert.Equal(0, SlotJson.Read(1, SlotJson.Write(slot)).StoryFlag(LevelFlow.GriffinFlag));
    }

    [Fact]
    public void A_version_1_slot_reads_and_keeps_its_flags_and_drops_its_continues()
    {
        // Milestone 6's file: save points in "reached" and "last", continues in "latest" and "checkpoints". Its levels, last level and flags
        // stay; the rest goes, and the next write is version 2.
        const string old = "{\"version\":1,\"difficulty\":\"hard\",\"created\":\"2026-10-24T09:30:00Z\",\"written\":\"2026-10-24T10:30:00Z\"," +
            "\"playSeconds\":600,\"last\":{\"level\":2,\"savePoint\":3},\"reached\":{\"1\":[0,2,5],\"2\":[0,3]},\"latest\":{\"1\":5,\"2\":3}," +
            "\"checkpoints\":[{\"level\":1,\"savePoint\":5,\"position\":[1,2,3]}],\"flags\":{\"killed_griffen\":1}}";
        var slot = SlotJson.Read(1, old);
        Assert.Equal(SlotState.Ready, slot.State);
        Assert.Equal(Difficulty.Hard, slot.Difficulty);
        Assert.Equal(600, slot.PlaySeconds);
        Assert.Equal(2, slot.Last);
        Assert.Equal(new[] { 1, 2 }, slot.Reached);
        Assert.Equal(1, slot.StoryFlag(LevelFlow.GriffinFlag));
        string json = SlotJson.Write(slot);
        Assert.Contains("\"version\": 2", json);
        Assert.DoesNotContain("checkpoints", json);
        Assert.DoesNotContain("latest", json);
        Assert.Equal(json, SlotJson.Write(SlotJson.Read(1, json)));
        // A version 1 file without flags (every slot before D3) reads with none set.
        Assert.Empty(SlotJson.Read(1, Valid1).StoryFlags);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{\"version\":2,\"difficulty\":\"normal\",\"created\":\"2026-10-24T09:30:00Z\",\"wri", "JSON")]
    [InlineData("{\"version\":3}", "version 3")]
    [InlineData("[]", "object")]
    [InlineData("{\"version\":2}", "difficulty")]
    [InlineData(Valid, null)]
    [InlineData(Valid1, null)]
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

    private const string Valid = "{\"version\":2,\"difficulty\":\"hard\",\"created\":\"2026-10-24T09:30:00Z\",\"written\":\"2026-10-24T09:30:00Z\"," +
        "\"playSeconds\":0,\"last\":1,\"reached\":[1]}";

    private const string Valid1 = "{\"version\":1,\"difficulty\":\"hard\",\"created\":\"2026-10-24T09:30:00Z\",\"written\":\"2026-10-24T09:30:00Z\"," +
        "\"playSeconds\":0,\"last\":{\"level\":1,\"savePoint\":0},\"reached\":{\"1\":[0]},\"latest\":{},\"checkpoints\":[]}";

    [Theory]
    [InlineData("\"last\":1", "\"last\":99", "level 99")]
    [InlineData("\"reached\":[1]", "\"reached\":[5]", "level 5")]
    [InlineData("\"last\":1", "\"last\":2", "not reached")]
    [InlineData("\"difficulty\":\"hard\"", "\"difficulty\":\"nightmare\"", "difficulty")]
    [InlineData("\"playSeconds\":0", "\"playSeconds\":-5", "play time")]
    [InlineData("\"created\":\"2026-10-24T09:30:00Z\"", "\"created\":\"yesterday\"", "created")]
    public void Out_of_range_values_make_a_slot_damaged(string from, string to, string reason)
    {
        Assert.Contains(from, Valid);
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, Valid.Replace(from, to)));
        Assert.Contains(reason, error.Message);
    }

    [Theory]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":99,\"savePoint\":0}", "level 99")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"1\":[0,-1]}", "save point -1")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"5\":[0]}", "level 5")]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":2,\"savePoint\":0}", "not reached")]
    public void Out_of_range_values_make_a_version_1_slot_damaged(string from, string to, string reason)
    {
        Assert.Contains(from, Valid1);
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, Valid1.Replace(from, to)));
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void Three_slots_are_independent()
    {
        var slots = new SaveSlots(new[] { SaveSlot.New(1, Difficulty.Easy, T0), SaveSlot.Empty(2), SaveSlot.New(3, Difficulty.Hard, T0) });
        slots[1].Reach(1, T0);
        var two = SaveSlot.New(2, Difficulty.Normal, T0.AddDays(1));
        two.Reach(2, T0.AddDays(1));
        two.SetStoryFlag(LevelFlow.GriffinFlag, 1);
        slots.Set(two);
        Assert.Same(two, slots[2]);
        Assert.Equal(1, slots[1].Last);
        Assert.Equal(0, slots[1].StoryFlag(LevelFlow.GriffinFlag));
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
        one.Reach(2, T0.AddHours(3));
        var two = SaveSlot.New(2, Difficulty.Hard, T0);
        two.Reach(1, T0.AddHours(5));
        var three = SaveSlot.New(3, Difficulty.Easy, T0);
        three.Reach(1, T0.AddHours(4));
        var slots = new SaveSlots(new[] { one, two, three });
        Assert.Same(two, slots.ContinueSlot(AllLevels));
        one.Reach(3, T0.AddHours(6));
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Equal(new[] { 1, 2, 3 }, slots.LevelsReached);
    }

    [Fact]
    public void Continue_skips_a_slot_whose_level_the_data_set_lacks()
    {
        // Review Focus 4: the newest slot's last level is 12, which vanilla lacks.
        var one = SaveSlot.New(1, Difficulty.Normal, T0);
        one.Reach(12, T0.AddHours(2));
        var two = SaveSlot.New(2, Difficulty.Normal, T0);
        two.Reach(11, T0.AddHours(1));
        var slots = new SaveSlots(new[] { one, two, SaveSlot.Empty(3) });
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Same(two, slots.ContinueSlot(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 }));
        Assert.Null(slots.ContinueSlot(new[] { 1, 2 }));
    }

    [Fact]
    public void Continue_ignores_damaged_and_empty_slots()
    {
        var fresh = SaveSlot.New(3, Difficulty.Normal, T0);   // nothing reached yet: nothing to continue
        var slots = new SaveSlots(new[] { SaveSlot.Damaged(1, "bad"), SaveSlot.Empty(2), fresh });
        Assert.Null(slots.ContinueSlot(AllLevels));
        Assert.Empty(slots.LevelsReached);
        fresh.Reach(1, T0);
        Assert.Same(fresh, slots.ContinueSlot(AllLevels));
    }

    /// <summary>The main menu's Chapter Select is enabled only when some ready slot has a level the data can load (not every row greyed out).</summary>
    [Fact]
    public void Chapter_select_is_possible_only_with_an_available_row()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(3, T0);
        var slots = new SaveSlots(new[] { slot, SaveSlot.Empty(2), SaveSlot.Empty(3) });
        Assert.True(slots.CanChapter(AllLevels, unlockAll: false));
        Assert.False(slots.CanChapter(new[] { 1 }, unlockAll: false));   // level 3 is not in this data set
        Assert.False(SaveSlots.None().CanChapter(AllLevels, unlockAll: false));
    }

    /// <summary>
    /// Unlock all levels from a fresh install (demo D3): Chapter Select is enabled with no game anywhere, and an empty slot can be
    /// chosen to start a level in (New Game's difficulty first); a damaged slot still cannot.
    /// </summary>
    [Fact]
    public void Unlock_all_selects_an_empty_slot_from_a_fresh_install()
    {
        var none = SaveSlots.None();
        Assert.True(none.CanChapter(AllLevels, unlockAll: true));
        Assert.False(none.CanChapter(Array.Empty<int>(), unlockAll: true));
        Assert.True(none.Selectable(none[2], AllLevels, unlockAll: true));
        Assert.False(none.Selectable(none[2], AllLevels, unlockAll: false));
        Assert.False(none.Selectable(SaveSlot.Damaged(3, "bad"), AllLevels, unlockAll: true));
        Assert.Equal(new[] { 1, 1, 2 }, SaveSlot.Empty(1).ChapterList(new[] { 2, 1 }, unlockAll: true).Select(e => e.Level));
    }

    /// <summary>Review Focus 5: a slot's level the data set lacks is listed greyed out, and a chosen row must be Available.</summary>
    [Fact]
    public void A_level_the_data_set_lacks_is_not_offered()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, DateTimeOffset.UnixEpoch);
        slot.Reach(1, DateTimeOffset.UnixEpoch);
        slot.Reach(3, DateTimeOffset.UnixEpoch);
        Assert.Equal(new[] { new ChapterEntry(1, true, null), new ChapterEntry(1, true, null, SavePoint: 1), new ChapterEntry(3, false, "load.missing_level") },
            slot.ChapterList(new[] { 1, 2 }, unlockAll: false));
        Assert.Equal(new[]
            {
                new ChapterEntry(1, true, null), new ChapterEntry(1, true, null, SavePoint: 1), new ChapterEntry(2, true, null),
                new ChapterEntry(3, false, "load.missing_level"),
            },
            slot.ChapterList(new[] { 1, 2 }, unlockAll: true));
    }

    /// <summary>The original's load-menu entry "Syndicate Warehouse": level 1 at save point 1, right after level 1's row, only when level 1 is listed.</summary>
    [Fact]
    public void Level_1_is_followed_by_the_warehouse_row()
    {
        var levels = new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 };
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(1, T0);
        slot.Reach(2, T0);
        Assert.Equal(new[] { (1, 0), (1, 1), (2, 0) }, slot.ChapterList(levels, unlockAll: false).Select(e => (e.Level, e.SavePoint)));
        var all = slot.ChapterList(levels, unlockAll: true);
        Assert.Equal((1, 1), (all[1].Level, all[1].SavePoint));
        Assert.Single(all, e => e.SavePoint != 0);
        Assert.Equal(levels.Length + 1, all.Count);
        Assert.Equal(ChapterEntry.Warehouse(new ChapterEntry(1, true, null)), all[1]);
    }

    [Fact]
    public void No_warehouse_row_without_level_1()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(2, T0);
        slot.Reach(3, T0);
        Assert.DoesNotContain(slot.ChapterList(new[] { 1, 2, 3 }, unlockAll: false), e => e.SavePoint != 0 || e.Level == 1);
        // Unlock all levels in a data set without level 1: no level 1, no warehouse.
        Assert.DoesNotContain(slot.ChapterList(new[] { 2, 3 }, unlockAll: true), e => e.SavePoint != 0 || e.Level == 1);
    }

    [Fact]
    public void The_warehouse_row_is_unavailable_with_level_1()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(1, T0);
        slot.Reach(2, T0);
        var list = slot.ChapterList(new[] { 2 }, unlockAll: false);
        Assert.Equal(new[] { new ChapterEntry(1, false, "load.missing_level"), new ChapterEntry(1, false, "load.missing_level", SavePoint: 1), new ChapterEntry(2, true, null) },
            list);
    }
}
