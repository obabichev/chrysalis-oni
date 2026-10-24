using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Callouts (D11; ruling "Callouts"): the AIs' vocalisations, their chances, timing, sound and subtitles.</summary>
public class AiCalloutTests
{
    /// <summary>TextStateTests' line with a subtitle (100 ticks) and the one without (40).</summary>
    private const string Line = "c00_01_10griffin", NoSub = "nosub";

    [Fact]
    public void Callout_chance_rolls_on_the_ais_seeded_random()
    {
        var chances = new int[10];
        var lines = new string[10];
        Array.Fill(lines, "");
        chances[(int)AiVocalisation.Alert] = 50;
        lines[(int)AiVocalisation.Alert] = "alert";
        chances[(int)AiVocalisation.Startle] = 100;   // no line: never said, but rolled
        var callouts = new AiCallouts(new OnccVocalisations(chances, lines));
        var random = new Random(7);
        var reference = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            Assert.Equal(reference.Next(100) < 50 ? "alert" : null, callouts.Pick(AiVocalisation.Alert, random));
            Assert.Null(callouts.Pick(AiVocalisation.Startle, random));
            reference.Next(100);
        }
        Assert.Equal(reference.Next(), random.Next());
    }

    [Fact]
    public void A_callout_never_drops_a_script_dialogue_line()
    {
        var (world, _) = TextStateTests.World("");
        world.Start();
        var konoko = world.Player!;
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
        Assert.False(world.Sound.DialoguePlaying);   // a callout never takes the dialogue slot
        world.Scripts.Execute($"sound_dialog_play {NoSub}");
        Assert.Equal(NoSub, world.Sound.DialogueLine);
        Assert.Equal(new[] { SoundCueKind.Callout, SoundCueKind.DialogueStart }, world.Sound.Cues.Select(c => c.Kind));
        var callout = world.Sound.Cues[0];
        Assert.Equal((Line, SoundBus.Dialogue, konoko.Id, (Vector3?)konoko.Position), (callout.Name, callout.Bus, callout.Slot, callout.Position));
    }

    [Fact]
    public void A_callout_is_skipped_while_dialogue_plays()
    {
        var (world, _) = TextStateTests.World($"sound_dialog_play {NoSub}");
        world.Start();
        var konoko = world.Player!;
        Assert.False(world.Sound.Callout(Line, konoko.Position, konoko));
        Assert.DoesNotContain(world.Sound.Cues, c => c.Kind == SoundCueKind.Callout);
        for (int i = 0; i < 40; i++) world.Step();
        Assert.False(world.Sound.Callout("no_such_line", konoko.Position, konoko));   // the library lacks it
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
    }

    [Fact]
    public void A_callout_shows_its_subtitle_outside_cutscenes_only()
    {
        var (world, _) = TextStateTests.World("");
        world.Start();
        var konoko = world.Player!;
        world.Sound.Callout(Line, konoko.Position, konoko);
        world.Step();
        var s = world.Text.Subtitle!;
        Assert.Equal(("00_01_10", "Griffin: check the readings", TextArea.Subtitle, 0, 160), (s.Key, s.Text, s.Area, s.StartTick, s.EndTick));
        for (int i = 0; i < 160; i++) world.Step();
        Assert.Null(world.Text.Subtitle);

        // A dialogue subtitle stays until its end even when a callout comes after its line has ended.
        world.Scripts.Execute($"sound_dialog_play {Line}");
        world.Step();
        var dialogue = world.Text.Subtitle!;
        for (int i = 0; i < 101; i++) world.Step();
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
        world.Step();
        Assert.Same(dialogue, world.Text.Subtitle);

        // In a cutscene a callout shows no subtitle.
        for (int i = 0; i < 100; i++) world.Step();
        Assert.Null(world.Text.Subtitle);
        world.Scripts.Execute("begin_cutscene");
        world.Sound.Callout(Line, konoko.Position, konoko);
        world.Step();
        Assert.Null(world.Text.Subtitle);
    }

    [Fact]
    public void The_pursue_line_comes_120_ticks_in_then_every_720_to_900()
    {
        // A gunshot: the startle line at once; 30 ticks running there (no pursue line while going), then the
        // look-around and the Look mode: the pursue line 120 ticks after the pursuit began counting, then every 720–900 [L].
        var (brain, guard, konoko, said) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Run(brain, guard, 30);
        Arrive(brain, guard);
        Run(brain, guard, 2600);
        Assert.Equal("startle 0", said[0]);
        var pursue = said.Skip(1).Select(s => int.Parse(s["pursue ".Length..])).ToList();
        Assert.All(said.Skip(1), s => Assert.StartsWith("pursue ", s));
        Assert.Equal(31 + AiBrain.PursueLineFirst, pursue[0]);
        Assert.InRange(pursue.Count, 3, 4);
        Assert.All(pursue.Zip(pursue.Skip(1)), p => Assert.InRange(p.Second - p.First, AiBrain.PursueLineMin, AiBrain.PursueLineMax - 1));
    }

    [Fact]
    public void Callouts_do_not_change_the_state_hash_with_sound_off()
    {
        // A guard whose every line is TextStateTests' line sees Konoko (startle line) and fights; with the line in the
        // sound library and without any sound library the world runs tick for tick the same.
        var talker = CombatDriver.Konoko with
        {
            Name = "talker",
            Ai = Talker with { Vocalisations = new OnccVocalisations(Enumerable.Repeat(100, 10).ToArray(), Enumerable.Repeat(Line, 10).ToArray()) },
        };
        var hashes = new List<ulong>[2];
        int callouts = 0;
        for (int run = 0; run < 2; run++)
        {
            var guard = new CharacterPlacement(2, "talker", "guard", "", new Vector3(0, 0, 60), 180, CharacterFlags.NotInitiallyPresent,
                CharacterTeam.Syndicate);
            var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\n}" },
                placements: new[] { LevelWorlds.Player(), guard }, sounds: run == 0 ? TextStateTests.Sounds() : null,
                text: TextStateTests.Text(), setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko, ["talker"] = talker });
            var world = LevelWorlds.World(data);
            world.Start();
            hashes[run] = new List<ulong>();
            for (int i = 0; i < 300; i++)
            {
                world.Step();
                hashes[run].Add(world.StateHash());
                if (run == 0) callouts += world.Sound.Cues.Count(c => c.Kind == SoundCueKind.Callout);
            }
        }
        Assert.True(callouts > 0);
        Assert.Equal(hashes[0], hashes[1]);
    }

    [Fact]
    public void The_taunt_technique_says_the_taunt_line_by_its_chance()
    {
        // A guard whose only melee action is a one-second taunt, fighting Konoko 12 units away: every taunt it starts
        // rolls the class's Taunt line (chance 100: always said; 0: never).
        foreach (int chance in new[] { 100, 0 })
        {
            var chances = new int[10];
            chances[(int)AiVocalisation.Taunt] = chance;
            var lines = Enumerable.Repeat("", 10).ToArray();
            lines[(int)AiVocalisation.Taunt] = "taunt";
            var taunter = CombatDriver.Konoko with { Name = "taunter", Ai = OnccAi.Default with { Vocalisations = new OnccVocalisations(chances, lines) } };
            var placement = new CharacterPlacement(2, "taunter", "guard", "", new Vector3(0, 0, 12), 180, CharacterFlags.NotInitiallyPresent,
                CharacterTeam.Syndicate) { MeleeId = 39 };
            var profile = MeleeSamples.Profile(MeleeSamples.Technique("Taunt", 10, MeleeSamples.Taunt(1)));
            var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\nai2_attack guard 0\n}" },
                placements: new[] { LevelWorlds.Player(), placement }, meleeProfiles: new Dictionary<int, MeleeProfile> { [39] = profile },
                setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko, ["taunter"] = taunter });
            var world = LevelWorlds.World(data);
            world.Start();
            var brain = (ScriptedBrain)world.Characters.Find(OniNextgen.Scripting.BslValue.Of("guard"))!.Brain;
            var said = new List<string>();
            brain.Ai.Speak = said.Add;
            int taunts = 0;
            var taunted = brain.Melee.Taunted!;
            brain.Melee.Taunted = () =>
            {
                taunts++;
                taunted();
            };
            for (int i = 0; i < 600; i++) world.Step();
            Assert.True(taunts >= 3, $"{taunts} taunts");
            Assert.Equal(chance == 100 ? taunts : 0, said.Count(l => l == "taunt"));
        }
    }
}
