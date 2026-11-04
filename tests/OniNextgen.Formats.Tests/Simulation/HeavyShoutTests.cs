using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Shout (sound.md §10.4): a TRAM's vocalisation slot (0x56) says the class's super line through the callout path.</summary>
public class HeavyShoutTests
{
    private const string Punch = "shout_punch", Kick = "shout_kick";

    private static OnccVocalisations Lines(int punchChance, string punch = Punch)
    {
        var chances = new int[Oncc.VocalisationCount];
        var lines = Enumerable.Repeat("", Oncc.VocalisationCount).ToArray();
        (chances[(int)AiVocalisation.SuperPunch], lines[(int)AiVocalisation.SuperPunch]) = (punchChance, punch);
        (chances[(int)AiVocalisation.SuperKick], lines[(int)AiVocalisation.SuperKick]) = (100, Kick);
        (chances[(int)AiVocalisation.Taunt], lines[(int)AiVocalisation.Taunt]) = (100, "shout_taunt");
        return new OnccVocalisations(chances, lines);
    }

    private static LevelWorld World(OnccVocalisations lines, bool guard = false)
    {
        var konoko = CombatDriver.Konoko with { Ai = OnccAi.Default with { Vocalisations = lines } };
        var library = SoundLibraries.Of(new[] { Punch, Kick, "shout_taunt" }.SelectMany(SoundLibraries.Line));
        var placements = guard
            ? new[] { LevelWorlds.Player(), new CharacterPlacement(2, LevelWorlds.PlayerClass, "guard", "", new Vector3(0, 0, 40), 180,
                CharacterFlags.NotInitiallyPresent, CharacterTeam.Syndicate) }
            : new[] { LevelWorlds.Player() };
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{(guard ? "ai2_spawn guard\nchr_invincible 0 1" : "")}\n}}" },
            placements: placements, sounds: library, setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = konoko });
        var world = LevelWorlds.World(data);
        world.Start();
        return world;
    }

    private static MoveAnimation Anim(AiVocalisation? slot, T type = T.PunchHeavy) => new()
    {
        Name = "TRAMheavy", Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 30,
        Velocities = new Vector2[30], Heights = new float[30], Vocalization = slot is { } v ? (int)v : -1,
    };

    private static List<SoundCue> Callouts(LevelWorld world, int ticks)
    {
        var said = new List<SoundCue>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            said.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Callout));
        }
        return said;
    }

    [Fact]
    public void The_slot_says_the_classs_line_once_at_the_animations_start_at_her_feet()
    {
        var world = World(Lines(100));
        var konoko = world.Player!;
        konoko.Controller.PlayScripted(Anim(AiVocalisation.SuperPunch), 29, 0);
        var said = Callouts(world, 25);
        var cue = Assert.Single(said);
        Assert.Equal((Punch, SoundBus.Dialogue, konoko.Id), (cue.Name, cue.Bus, cue.Slot));
        Assert.Equal(konoko.Position, cue.Position);

        var kicking = World(Lines(100));
        kicking.Player!.Controller.PlayScripted(Anim(AiVocalisation.SuperKick, T.KickHeavy), 29, 0);
        Assert.Equal(new[] { Kick }, Callouts(kicking, 25).Select(c => c.Name));
    }

    [Fact]
    public void Each_new_start_of_the_move_shouts_again()
    {
        var world = World(Lines(100));
        var c = world.Player!.Controller;
        c.PlayScripted(Anim(AiVocalisation.SuperPunch), 29, 0);
        Assert.Single(Callouts(world, 5));
        c.PlayScripted(Anim(AiVocalisation.SuperPunch), 29, 0);
        Assert.Single(Callouts(world, 5));
    }

    [Theory]
    [InlineData(0, Punch)]    // chance 0
    [InlineData(100, "")]     // no line in the class
    public void A_class_without_the_line_or_its_chance_stays_silent(int chance, string line)
    {
        var world = World(Lines(chance, line));
        world.Player!.Controller.PlayScripted(Anim(AiVocalisation.SuperPunch), 29, 0);
        Assert.Empty(Callouts(world, 25));
    }

    [Fact]
    public void No_slot_is_silent_and_the_taunt_slot_stays_the_ai_techniques()
    {
        foreach (var slot in new AiVocalisation?[] { null, AiVocalisation.Taunt })
        {
            var world = World(Lines(100));
            world.Player!.Controller.PlayScripted(Anim(slot), 29, 0);
            Assert.Empty(Callouts(world, 25));
        }
    }

    [Fact]
    public void A_partial_chance_says_some_shouts_and_the_rolls_never_touch_the_simulation()
    {
        // The same fight with an AI on the level; only the shout's chance differs. R-SndRng: the world's state, the AI's
        // random numbers included, must not depend on the shouts.
        var runs = new[] { 0, 50, 100 }.Select(chance =>
        {
            var world = World(Lines(chance), guard: true);
            var hashes = new List<ulong>();
            int said = 0;
            for (int i = 0; i < 40; i++)
            {
                world.Player!.Controller.PlayScripted(Anim(AiVocalisation.SuperPunch), 29, 0);
                for (int t = 0; t < 8; t++)
                {
                    world.Step();
                    said += world.Sound.Cues.Count(c => c.Kind == SoundCueKind.Callout && c.Name == Punch);
                    hashes.Add(world.StateHash());
                }
            }
            return (said, hashes);
        }).ToList();
        Assert.Equal(0, runs[0].said);
        Assert.InRange(runs[1].said, 8, 32);
        Assert.Equal(40, runs[2].said);
        Assert.Equal(runs[0].hashes, runs[1].hashes);
        Assert.Equal(runs[0].hashes, runs[2].hashes);
    }
}
