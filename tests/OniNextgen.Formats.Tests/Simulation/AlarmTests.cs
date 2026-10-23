using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Alarm's 5b-1 part (ai.md §4.4; ruling "Alarms"): a tripped alarm group gives its AIs a strong alarm contact on the
/// cause and runs their alarm scripts once; sources are <c>ai2_tripalarm</c> and a console's ActivateAlarm event.
/// Konoko stands at the origin; the guards are Syndicate AIs at (x, 0, 50) facing +X with the given alarm groups.
/// </summary>
public class AlarmTests
{
    private static CharacterPlacement Guard(uint id, string name, uint groups, float x = 0, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, x: x, team: team) with
        {
            AlarmGroups = groups, Scripts = CharacterScripts.None with { Alarm = "alarmed" },
        };

    /// <summary>A started level with Konoko and <paramref name="guards"/>; the alarm script logs <c>name tick</c>.</summary>
    private static (LevelWorld World, List<string> Log) Level(params CharacterPlacement[] guards)
    {
        var spawns = string.Concat(guards.Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void main(void)\n{{\n{spawns}}}\nfunc void alarmed(string ai_name)\n{{\ndprint(ai_name)\n}}",
        }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, log);
    }

    private static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    [Fact]
    public void Tripping_group_4_alerts_only_mask_16_ais_with_a_strong_contact_on_the_player()
    {
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16 | 2, x: 20), Guard(4, "c", 2, x: 40));
        world.Scripts.Execute("ai2_tripalarm 4");
        foreach (var name in new[] { "a", "b" })
        {
            var ai = Brain(world, name).Ai;
            var contact = ai.Knowledge.Top!;
            Assert.Equal((world.Player, ContactKind.Alarm, ContactStrength.Strong), (contact.Character, contact.Kind, contact.Strength));
            Assert.Equal(CharacterAlert.High, ai.Alert.Level);
            Assert.NotEqual(AiState.Job, ai.State);
        }
        var c = Brain(world, "c").Ai;
        Assert.Equal((AiState.Job, (AiContact?)null, CharacterAlert.Low), (c.State, c.Knowledge.Top, c.Alert.Level));
        world.Scripts.Execute("ai2_tripalarm 1 0");   // [L]: script id 0 is the player, the cause by default anyway
        Assert.Equal(world.Player, c.Knowledge.Top!.Character);
        world.Scripts.Execute("ai2_tripalarm 40");   // no such group: nothing
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Tripalarm_with_a_character_names_the_cause()
    {
        // A TCTF intruder (hostile to the Syndicate guard) 300 units away is the named cause.
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var intruder = world.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        world.Scripts.Execute("ai2_tripalarm 4 intruder");
        var contact = Brain(world, "a").Ai.Knowledge.Top!;
        Assert.Equal((intruder, ContactKind.Alarm, intruder.Position), (contact.Character, contact.Kind, contact.LastKnown));
        world.Scripts.Execute("ai2_tripalarm konoko 1");   // [D] level 2's mismatch: not executed (bsl.md)
        Assert.Equal(1, world.Log.Errors);
    }

    [Fact]
    public void A_console_activate_alarm_event_alerts_its_group_with_the_user_as_cause()
    {
        var events = new[] { new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4) };
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        world.RunEvents(events, world.Player, "console 6");
        Assert.Equal(world.Player, Brain(world, "a").Ai.Knowledge.Top!.Character);

        // An AI uses the console (its alarm run): the cause is the enemy it knows of, not itself.
        var (world2, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var a = world2.Characters.Find(BslValue.Of("a"))!.Fighter;
        var intruder = world2.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        Brain(world2, "a").Ai.Hurt(intruder, melee: false);
        world2.RunEvents(events, a, "console 9");
        Assert.Equal(intruder, Brain(world2, "b").Ai.Knowledge.Top!.Character);
        Assert.Equal(ContactKind.Alarm, Brain(world2, "b").Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void The_alarm_script_runs_once_per_character()
    {
        // ai.md §1.1: queued when the alarm contact comes, run in the Scripts phase with the AI's name; once per life.
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Step();
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Empty(log);
        int tick = world.Tick;
        world.Step();
        Assert.Equal(new[] { $"a {tick}", $"b {tick}" }, log);
        world.Scripts.Execute("ai2_tripalarm 4");
        world.Step();
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void Passive_ais_ignore_alarms()
    {
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Scripts.Execute("ai2_passive a 1");
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Null(Brain(world, "a").Ai.Knowledge.Top);
        Assert.NotNull(Brain(world, "b").Ai.Knowledge.Top);

        var (world2, log2) = Level(Guard(2, "a", 16));
        world2.Scripts.Execute("ai2_allpassive 1");
        world2.Scripts.Execute("ai2_tripalarm 4");
        world2.Step();
        Assert.Null(Brain(world2, "a").Ai.Knowledge.Top);
        Assert.Empty(log2);
        world.Step();   // b's alarm script ran, a's did not
        Assert.Equal(new[] { $"b {world.Tick - 1}" }, log);
    }

    [Fact]
    public void An_alerted_ai_pursues_the_alarm_cause_by_the_usual_rules()
    {
        // The built-in combat profile pursues within 200 units: the near guard runs to Konoko 50 units away at once; the
        // far one, 600 units away, glances 300 ticks towards her and returns to its job at high alert.
        var (world, _) = Level(Guard(2, "near", 16), Guard(3, "far", 16, x: 600));
        world.Scripts.Execute("ai2_tripalarm 4");
        var near = Brain(world, "near");
        var far = Brain(world, "far");
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (near.State, near.Ai.Mode));
        Assert.Equal((AiState.Glance, AiBrain.GlanceTicks(ContactKind.Alarm)), (far.State, far.Ai.Delay));
        world.Step();
        Assert.Equal("pursuit GoTo", near.Activity);
        for (int i = 0; i < 300; i++) world.Step();
        Assert.Equal((AiState.Job, CharacterAlert.High), (far.State, far.Ai.Alert.Level));
        Assert.True(Vector3.Distance(near.Character.Fighter.Position, world.Player!.Position) < 40);
    }
}
