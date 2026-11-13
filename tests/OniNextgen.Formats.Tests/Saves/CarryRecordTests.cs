using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>Spec §4.4, §6.1: readable across game versions.</summary>
public class CarryRecordTests
{
    private static readonly CarryRecord Sample = new(8, 120, 200, 2, 0, 1, 0, 0, true, "w1_tap", 12, "normal", 3120.5, "v0.1.0 (1a2b3c4)", 1, 48211, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Round_trips_through_its_json() => Assert.Equal(Sample, CarryRecord.Parse(Sample.ToJson()));

    [Fact]
    public void The_story_flags_round_trip_and_a_record_from_before_them_has_none()
    {
        // Review of d8-pt1-saves (2026-11-13): a save records the slot's story flags; one from before them records none (null), which is not "no flag set" ({}).
        var flagged = Sample with { StoryFlags = new Dictionary<string, int> { [LevelFlow.GriffinFlag] = 1 } };
        Assert.Equal(new Dictionary<string, int> { [LevelFlow.GriffinFlag] = 1 }, CarryRecord.Parse(flagged.ToJson()).StoryFlags);
        Assert.Empty(CarryRecord.Parse((Sample with { StoryFlags = new Dictionary<string, int>() }).ToJson()).StoryFlags!);
        string old = Sample.ToJson().Replace(",\"storyFlags\":null", "");
        Assert.DoesNotContain("storyFlags", old);
        Assert.Null(CarryRecord.Parse(old).StoryFlags);
    }

    [Fact]
    public void An_unknown_field_is_ignored_and_a_missing_one_is_a_format_error()
    {
        string extra = Sample.ToJson().Insert(1, "\"fromTheFuture\":1,");
        Assert.Equal(Sample, CarryRecord.Parse(extra));
        Assert.Throws<FormatException>(() => CarryRecord.Parse("{\"level\":8}"));
        Assert.Throws<FormatException>(() => CarryRecord.Parse("not json"));
    }

    [Fact]
    public void Of_takes_health_inventory_and_weapon_from_the_player()
    {
        var world = LevelWorlds.World(LevelWorlds.Data());
        world.Start();
        world.Player!.Inventory.Hypos = 3;
        world.Player.SetHealth(40);
        var carry = CarryRecord.Of(world, "test", Difficulty.Hard, 12, DateTimeOffset.UnixEpoch);
        Assert.Equal((world.Data.Number, 40, 3, "hard"), (carry.Level, carry.Health, carry.Hypos, carry.Difficulty));
        Assert.Null(carry.Weapon);
    }

    /// <summary>A carry file holding valid JSON of the wrong shape is damaged like any other, not a crash in the list of saves.</summary>
    [Theory]
    [InlineData("[1]")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    public void Json_that_is_not_an_object_is_a_format_error(string json) => Assert.Throws<FormatException>(() => CarryRecord.Parse(json));

    /// <summary>Spec §6.1: the level's start with what she carried, at the start's own position (<c>LevelFlow.Apply</c> with Ignore false).</summary>
    [Fact]
    public void A_carry_applied_at_the_start_gives_back_health_and_inventory_and_leaves_her_there()
    {
        var world = LevelWorlds.World(LevelWorlds.Data());
        world.Start();
        var p = world.Player!;
        var (at, facing) = (p.Position, p.Facing);
        Assert.Equal(0, p.Inventory.Clips);   // so what comes back below did come from the record
        var carry = new CarryRecord(world.Data.Number, p.MaxHealth / 2, p.MaxHealth, 2, 1, 3, 4, 5, true, null, 0, "hard", 12, "old", 0, 900, DateTimeOffset.UnixEpoch);
        var checkpoint = carry.AtStart(at, facing);
        Assert.False(checkpoint.Ignore);
        world.Flow.Apply(checkpoint);
        Assert.Equal(p.MaxHealth / 2, p.Health);
        var i = p.Inventory;
        Assert.Equal((2, 1, 3, 4, 5, true), (i.Clips, i.Cells, i.Hypos, i.Shields, i.Cloaks, i.Lsi));
        Assert.Equal((at, facing), (p.Position, p.Facing));
        Assert.Null(p.Weapon);
    }

    [Fact]
    public void A_carried_weapon_goes_into_the_checkpoint_with_its_magazine()
    {
        var carry = Sample.AtStart(default, 0);
        var slot = Assert.Single(carry.Weapons);
        Assert.Equal(("w1_tap", 12), (slot.Class, slot.Magazine));
        Assert.Empty((Sample with { Weapon = null }).AtStart(default, 0).Weapons);
    }

    [Theory]
    [InlineData("level")]
    [InlineData("health")]
    [InlineData("maxHealth")]
    [InlineData("gameVersion")]
    [InlineData("formatVersion")]
    [InlineData("written")]
    public void Each_required_field_is_refused_when_missing(string field)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(Sample.ToJson())!.AsObject();
        Assert.True(json.Remove(field));   // the record really wrote it, under this name
        Assert.Throws<FormatException>(() => CarryRecord.Parse(json.ToJsonString()));
    }

    /// <summary>Every field, each with its own value, so no two can be swapped: armed, with a hypo still healing her (<c>Health + PendingHypo</c>).</summary>
    [Fact]
    public void Of_takes_every_field_from_an_armed_player_with_a_hypo_pending()
    {
        var data = LevelWorlds.Data(new[] { "func void main(void) { }" }, particles: WeaponClasses.Library(), armory: WeaponClasses.Armory(),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.KonokoArmed });
        var world = LevelWorlds.World(data, null, BoxCollisionWorld.Flat());
        world.Start();
        TwinRun.Steps(world, 3);
        var p = world.Player!;
        p.Arm(new Weapon(data.Armory.Find("pistol")!, 10));
        var i = p.Inventory;
        (i.Clips, i.Cells, i.Hypos, i.Shields, i.Cloaks, i.Lsi) = (2, 3, 5, 6, 7, true);
        p.SetHealth(40);
        Assert.True(p.UseHypo());
        Assert.True(p.PendingHypo > 0);
        Assert.Equal(40, p.Health);
        var carry = CarryRecord.Of(world, "v9", Difficulty.Hard, 12.5, DateTimeOffset.UnixEpoch);
        Assert.Equal(new CarryRecord(data.Number, 40 + p.PendingHypo, p.MaxHealth, 2, 3, 4, 6, 7, true, "pistol", 10, "hard", 12.5, "v9", OniNextgen.Simulation.Snapshot.FormatVersion, 3, DateTimeOffset.UnixEpoch), carry);
    }
}
