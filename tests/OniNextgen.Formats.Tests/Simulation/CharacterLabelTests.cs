using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The debug labels above the characters (spec §3.3 Debug; the ruling "Labels").</summary>
public class CharacterLabelTests
{
    private static readonly FlagObject[] Flags = { Flag(1, 0, 50), Flag(2, 0, 400) };

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void A_path_walker_shows_its_name_team_and_path_point()
    {
        var walk = Path("walk", 5, new PathPoint(P.MoveToFlag, Flag: 2));
        var (world, walker, _) = World(Flags, new[] { walk }, job: CharacterJob.Patrol, patrolId: 5);
        world.Step();
        Assert.Equal("walker · TCTF\npath walk #0\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));
    }

    [Fact]
    public void A_film_actor_shows_the_film_and_its_frame()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>());
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\nplayback walker walk\n}" },
            placements: world.Data.Placements, objects: LevelWorlds.Objects(flags: Flags,
                films: new[] { FilmPlayerTests.Film("walk", new Vector3(0, 0, 50), 0, 120) }), characters: world.Data.Characters);
        world = LevelWorlds.World(data);
        world.Start();
        walker = world.Characters.Find(BslValue.Of("walker"))!;
        Run(world, 10);
        Assert.Equal("walker · TCTF\nfilm walk 10/120\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
    }

    [Fact]
    public void A_fighting_ai_names_its_opponent_and_a_dead_one_says_so()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), team: CharacterTeam.Syndicate);
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        for (int i = 0; i < 600 && !brain.Fighting; i++) world.Step();
        Assert.True(brain.Fighting);
        Assert.Equal("walker · Syndicate\nfight konoko\nai: combat · combat · definite", CharacterLabel.Text(world, walker.Fighter));

        world.Scripts.Execute("chr_set_health walker 0");
        Run(world, 2);
        Assert.Equal("walker · Syndicate · dead\ndead", CharacterLabel.Text(world, walker.Fighter));
    }

    [Fact]
    public void Ai_line_shows_alert_state_and_top_contact()
    {
        // 5b-1: a scripted AI's alert, state and top contact strength; the debug overlay adds its clock.
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), team: CharacterTeam.Syndicate);
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        world.Step();
        Assert.Equal("walker · Syndicate\nidle\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        world.Step();
        Assert.Equal("walker · Syndicate\npursuit GoTo\nai: high · pursuit · strong", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("high · pursuit · strong", CharacterLabel.Ai(brain.Ai));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));   // the player has none
    }

    [Fact]
    public void A_task_stalled_on_the_character_is_listed_with_its_function_and_labels_never_change_the_world()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), "func void watch(void)\n{\nchr_wait_health walker 10\n}");
        world.Scripts.Execute("watch");
        world.Step();
        Assert.Equal("walker · TCTF\nidle\nai: low · job · -\nwaits: watch (chr_wait_health walker)", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));

        // Reading a label creates nothing in the world (no override record): the state hash is unchanged.
        var (other, otherWalker, _) = World(Flags, Array.Empty<PatrolPath>(), "func void watch(void)\n{\nchr_wait_health walker 10\n}");
        other.Scripts.Execute("watch");
        other.Step();
        Assert.Equal(other.StateHash(), world.StateHash());
        Run(world, 30);
        Run(other, 30);
        _ = CharacterLabel.Text(other, otherWalker.Fighter);
        Assert.Equal(other.StateHash(), world.StateHash());
    }
}
