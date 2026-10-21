using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.ConsoleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Neutral, the 5a minimum (scripted-characters.md §8).</summary>
public class NeutralTalkTests
{
    /// <summary>
    /// A synthetic NEUT 18: trigger 100, talk 40, follow 200, enemy 70; enemy line <c>bye</c>; AfterTalk <c>after</c>;
    /// one line <c>hello</c> with ActTalk (202) unless other lines are given.
    /// </summary>
    internal static NeutralBehavior Behavior(NeutralFlags flags = NeutralFlags.Uninterruptible, int clips = 0, int hypos = 0,
        int other = 0, params NeutralLine[] lines) =>
        new(1, "Talk_Test", 18, flags, 100, 40, 200, 70, "", "", "bye", "after", "none", clips, 0, hypos, other,
            lines.Length > 0 ? lines : new[] { new NeutralLine(0, 202, 0, "hello") });

    /// <summary>The neutral <c>guide</c> (team Konoko, NEUT 18) at (0, 0, 30) facing the player, not initially present.</summary>
    internal static CharacterPlacement Guide(CharacterTeam team = CharacterTeam.Konoko) =>
        SpawnTests.Placement(3, "guide", team: team) with { Position = new Vector3(0, 0, 30), FacingDegrees = 180, NeutralId = 18 };

    private static CharacterPlacement Thug(uint id, string name, float z) =>
        SpawnTests.Placement(id, name) with { Position = new Vector3(0, 0, z), FacingDegrees = 180 };

    private const string After = "func void after(string ai_name)\n{\ndprint(ai_name)\nconsole_activate 3\n}";

    [Fact]
    public void Accepted_with_the_use_key_the_neutral_says_its_line_then_runs_its_after_talk_and_never_talks_again()
    {
        var (world, log) = World("ai2_spawn guide", After, consoles: new[] { Facing(7000, 3, 500, 40, ConsoleFlags.None) },
            placements: new[] { Guide() }, neutrals: new[] { Behavior() });
        var guide = world.Characters.Find(BslValue.Of("guide"))!;
        var konoko = world.Player!;
        Step(world);
        Assert.Same(guide, world.Neutrals.Partner);   // the automatic trigger: it comes to her
        Assert.False(world.Neutrals.Talking);
        Assert.Equal(new UsePrompt(UseKind.Neutral, "autoprompt_nci"), world.Use.Prompt);
        Step(world, use: true);
        Assert.Equal(UseKind.Neutral, world.Use.LastUse);
        Step(world);
        Assert.True(world.Neutrals.Talking);
        Assert.NotNull(konoko.Driver);
        var start = konoko.Position;
        var cues = new List<SoundCue>();
        for (int i = 0; i < 200 && log.Count == 0; i++)
        {
            Step(world, forward: 1);   // her controls do nothing while they talk
            cues.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.DialogueStart));
        }
        Assert.True(Vector3.Distance(start, konoko.Position) < 0.01f);
        var line = Assert.Single(cues);
        Assert.Equal("hello", line.Name);
        Assert.True(Vector3.Distance(guide.Fighter.Position, line.Position!.Value) < 0.01f);   // said where it stands
        Assert.Equal(new[] { $"guide {line.Tick + 101}" }, log);   // the line's 100 ticks, then the end on the next tick
        Assert.True(world.Consoles.All[0].Active);
        Assert.False(world.Neutrals.Talking);
        Assert.Null(world.Neutrals.Partner);
        Assert.Null(konoko.Driver);
        Assert.Null(guide.Fighter.Driver);

        Steps(world, 400);
        Step(world, use: true);
        Assert.Equal(UseKind.None, world.Use.LastUse);
        Assert.Null(world.Neutrals.Partner);
    }

    [Fact]
    public void An_enemy_in_range_postpones_the_trigger_300_ticks_and_one_coming_close_aborts_with_the_enemy_line()
    {
        var (world, _) = World("ai2_spawn guide\nai2_spawn thug\nai2_passive thug 1", After,
            placements: new[] { Guide(), Thug(4, "thug", 60), Thug(5, "thug2", 60) }, neutrals: new[] { Behavior() });
        Step(world);
        Assert.Null(world.Neutrals.Partner);
        world.Scripts.Execute("chr_delete thug");
        for (int i = 0; i < 298; i++)
        {
            Step(world);
            Assert.Null(world.Neutrals.Partner);
        }
        Step(world);   // tick 299 → the check postponed at tick 0 runs on tick 300
        Assert.Null(world.Neutrals.Partner);
        Step(world);
        Assert.NotNull(world.Neutrals.Partner);
        Assert.Equal(300, world.Tick - 1);

        world.Scripts.Execute("ai2_spawn thug2");
        world.Scripts.Execute("ai2_passive thug2 1");
        var said = new List<string>();
        for (int i = 0; i < 12; i++)
        {
            Step(world);
            said.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.DialogueStart).Select(c => c.Name));
        }
        Assert.Null(world.Neutrals.Partner);
        Assert.Equal(new[] { "bye" }, said);
        Assert.Null(world.Characters.Find(BslValue.Of("guide"))!.Fighter.Driver);
    }

    [Fact]
    public void A_line_missing_from_the_sound_library_is_skipped_with_a_warning_and_the_talk_completes()
    {
        var behavior = Behavior(lines: new[] { new NeutralLine(0, 0, 0, "no_such_line"), new NeutralLine(0, 202, 0, "hello") });
        var (world, log) = World("ai2_spawn guide", After, placements: new[] { Guide() }, neutrals: new[] { behavior });
        Step(world);
        Step(world, use: true);
        var said = new List<string>();
        for (int i = 0; i < 400 && log.Count == 0; i++)
        {
            Step(world);
            said.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.DialogueStart).Select(c => c.Name));
        }
        Assert.Single(log);   // the talk ended and ran its AfterTalk
        Assert.Equal(new[] { "hello" }, said);
        Assert.Null(world.Player!.Driver);
        Assert.Contains(world.Data.Sounds.Warnings, w => w.Contains("no_such_line", StringComparison.Ordinal));
    }

    [Fact]
    public void A_give_items_line_hands_over_the_rewards()
    {
        var behavior = Behavior(NeutralFlags.NoResumeAfterGive, clips: 2, hypos: 1, other: 4,
            lines: new[] { new NeutralLine(0, 202, 0, "hello"), new NeutralLine(2, 0, 0, "thanks") });
        var (world, log) = World("ai2_spawn guide", After, placements: new[] { Guide() }, neutrals: new[] { behavior });
        var inventory = world.Player!.Inventory;
        Step(world);
        Step(world, use: true);
        for (int i = 0; i < 400 && log.Count == 0; i++) Step(world);
        Assert.Single(log);
        Assert.Equal((2, 1, true), (inventory.Clips, inventory.Hypos, inventory.Lsi));
    }

    [Fact]
    public void Hostile_and_passive_characters_do_not_talk()
    {
        var (hostile, _) = World("ai2_spawn guide", After, placements: new[] { Guide(CharacterTeam.Syndicate) }, neutrals: new[] { Behavior() });
        Steps(hostile, 40);
        Assert.Null(hostile.Neutrals.Partner);

        var (world, _) = World("ai2_spawn guide\nai2_passive guide 1", After, placements: new[] { Guide() }, neutrals: new[] { Behavior() });
        Steps(world, 40);
        Assert.Null(world.Neutrals.Partner);
        Assert.Null(world.Neutrals.Candidate(world.Player!));
        world.Scripts.Execute("ai2_passive guide 0");
        Steps(world, 31);
        Assert.NotNull(world.Neutrals.Partner);
    }
}
