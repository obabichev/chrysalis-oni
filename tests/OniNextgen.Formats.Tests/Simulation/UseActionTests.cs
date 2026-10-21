using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.ConsoleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The use key (spec §7.1; the ruling "Use key": console &gt; neutral &gt; door; the press edge; <c>lock_keys</c>).</summary>
public class UseActionTests
{
    private static List<string> DoorFails(LevelWorld world, int ticks, int heldTicks)
    {
        var heard = new List<string>();
        for (int i = 0; i < ticks; i++)
        {
            Step(world, use: i < heldTicks);
            heard.AddRange(world.Sound.Cues.Where(c => c.Name == "door_fail").Select(c => $"{c.Name} {c.Tick}"));
        }
        return heard;
    }

    [Fact]
    public void With_a_console_and_a_neutral_both_in_reach_the_use_key_uses_the_console()
    {
        var (world, _) = World("ai2_spawn guide", consoles: new[] { Facing(7000, 2, 0, 5) },
            placements: new[] { NeutralTalkTests.Guide() with { Position = new Vector3(5, 0, 25) } },
            neutrals: new[] { NeutralTalkTests.Behavior() });
        var konoko = world.Player!;
        var marker = world.Consoles.All[0].Console.Marker;
        Place(konoko, new Vector3(marker.X, 0, marker.Z - 2), 0);
        Step(world);
        var guide = world.Characters.Find(OniNextgen.Scripting.BslValue.Of("guide"))!;
        Assert.True(world.Neutrals.CanTalk(konoko, guide));
        Assert.Equal(new UsePrompt(UseKind.Console, "autoprompt_useconsole"), world.Use.Prompt);
        Step(world, use: true);
        Assert.Equal(UseKind.Console, world.Use.LastUse);
        Assert.True(world.Consoles.Using(konoko));
        Assert.False(world.Neutrals.Talking);
    }

    [Fact]
    public void A_locked_manual_door_plays_door_fail_once_per_press_and_an_open_one_prompts_and_opens()
    {
        var (world, _) = World("", doors: new[] { DoorTests.Door(1, DoorFlags.InDoorFrame | DoorFlags.Manual | DoorFlags.InitialLocked) });
        var konoko = world.Player!;
        Place(konoko, new Vector3(0, 0, 20), 0);
        Step(world);
        Assert.Equal(UsePrompt.None, world.Use.Prompt);   // locked: no prompt
        var fails = DoorFails(world, 20, heldTicks: 10);
        Assert.Single(fails);
        Assert.Equal(UseKind.Door, world.Use.LastUse);
        Assert.Equal(DoorPhase.Closed, world.Doors.All[0].Phase);

        world.Scripts.Execute("door_unlock 1");
        Step(world);
        Assert.Equal(new UsePrompt(UseKind.Door, "autoprompt_usedoor"), world.Use.Prompt);
        Step(world, use: true);
        Assert.Equal(DoorPhase.Opening, world.Doors.All[0].Phase);
    }

    [Fact]
    public void Lock_keys_without_keys_action_blocks_the_use_key()
    {
        var (world, _) = World("lock_keys\nlock_keys keys_movement", doors: new[] { DoorTests.Door(1, DoorFlags.InDoorFrame | DoorFlags.Manual) });
        var konoko = world.Player!;
        Place(konoko, new Vector3(0, 0, 20), 0);
        Step(world);
        Step(world, use: true);
        Assert.Equal(DoorPhase.Closed, world.Doors.All[0].Phase);
        world.Scripts.Execute("lock_keys keys_action");
        Step(world);
        Step(world, use: true);
        Assert.Equal(DoorPhase.Opening, world.Doors.All[0].Phase);
    }

    [Fact]
    public void With_nothing_to_use_the_key_does_nothing_and_ui_suppress_prompt_hides_the_prompt()
    {
        var (world, _) = World("", consoles: new[] { Facing(7000, 2, 0, 5) });
        var konoko = world.Player!;
        Place(konoko, new Vector3(200, 0, 0), 0);
        Step(world);
        Step(world, use: true);
        Assert.Equal((UseKind.None, UsePrompt.None), (world.Use.LastUse, world.Use.Prompt));
        Assert.DoesNotContain(world.Sound.Cues, c => c.Kind == SoundCueKind.Impulse);

        var marker = world.Consoles.All[0].Console.Marker;
        Place(konoko, new Vector3(marker.X, 0, marker.Z), 0);
        Step(world);
        Assert.Equal(UseKind.Console, world.Use.Prompt.Kind);
        world.Scripts.Execute("ui_suppress_prompt = 1");
        Step(world);
        Assert.Equal(UsePrompt.None, world.Use.Prompt);
    }

    [Fact]
    public void An_alarm_class_console_prompts_usealarm()
    {
        var (world, _) = World("", consoles: new[] { Facing(7000, 6, 0, 5, alarm: true) });
        var marker = world.Consoles.All[0].Console.Marker;
        Place(world.Player!, new Vector3(marker.X, 0, marker.Z), 0);
        Step(world);
        Assert.Equal(new UsePrompt(UseKind.Console, "autoprompt_usealarm"), world.Use.Prompt);
    }
}
