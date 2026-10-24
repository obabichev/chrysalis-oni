using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using G = OniNextgen.Simulation.Presentation.AwarenessGlyph;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The awareness indicator's model (the user's decision; ruling "The awareness indicator"): glyphs and their fades.</summary>
public class AwarenessMarksTests
{
    private const int Fade = AwarenessMarks<string>.FadeTicks;

    [Fact]
    public void Unaware_shows_nothing()
    {
        var marks = new AwarenessMarks<string>();
        for (int t = 0; t < 30; t++) marks.Observe(t, "guard", AiAwareness.Unaware, shown: true);
        Assert.Null(marks.Mark("guard", 30));
        Assert.Null(marks.Outgoing("guard", 30));
        Assert.Null(marks.Mark("nobody", 30));
    }

    [Fact]
    public void Suspicious_fades_a_question_mark_in_over_12_ticks()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(100, "guard", AiAwareness.Unaware, true);
        marks.Observe(101, "guard", AiAwareness.Suspicious, true);
        Assert.Null(marks.Mark("guard", 101));   // alpha 0 on the tick it starts
        Assert.Equal(new AwarenessMark(G.Question, 0.5f), marks.Mark("guard", 101 + Fade / 2));
        Assert.Equal(new AwarenessMark(G.Question, 1f), marks.Mark("guard", 101 + Fade));
        marks.Observe(200, "guard", AiAwareness.Suspicious, true);   // unchanged: stays
        Assert.Equal(new AwarenessMark(G.Question, 1f), marks.Mark("guard", 200));
    }

    [Fact]
    public void Alerted_cross_fades_to_an_exclamation_mark()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "guard", AiAwareness.Suspicious, true);
        marks.Observe(50, "guard", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 0.25f), marks.Mark("guard", 53));
        Assert.Equal(new AwarenessMark(G.Question, 0.75f), marks.Outgoing("guard", 53));
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", 50 + Fade));
        Assert.Null(marks.Outgoing("guard", 50 + Fade));

        // Straight from unaware to alerted (a sight): "!" fades in, nothing fades out.
        marks.Observe(0, "other", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 0.5f), marks.Mark("other", Fade / 2));
        Assert.Null(marks.Outgoing("other", Fade / 2));
    }

    [Fact]
    public void The_exclamation_mark_holds_two_seconds_then_fades_out_while_the_fight_goes_on()
    {
        const int Hold = AwarenessMarks<string>.HoldTicks;
        Assert.Equal(120, Hold);   // 2 s at 60 ticks/s
        var marks = new AwarenessMarks<string>();
        for (int t = 0; t < Hold; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", Hold - 1));
        marks.Observe(Hold, "guard", AiAwareness.Alerted, true);   // still fighting: the "!" is spent
        Assert.Null(marks.Mark("guard", Hold));
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Outgoing("guard", Hold));
        Assert.Equal(new AwarenessMark(G.Exclamation, 0.5f), marks.Outgoing("guard", Hold + Fade / 2));
        for (int t = Hold; t < 2000; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.Null(marks.Mark("guard", 2000));
        Assert.Null(marks.Outgoing("guard", 2000));
    }

    [Fact]
    public void A_new_alert_after_losing_her_shows_the_exclamation_mark_again()
    {
        const int Hold = AwarenessMarks<string>.HoldTicks;
        var marks = new AwarenessMarks<string>();
        for (int t = 0; t <= 300; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.Null(marks.Mark("guard", 300));
        marks.Observe(301, "guard", AiAwareness.Suspicious, true);   // lost her: "?" as before
        Assert.Equal(new AwarenessMark(G.Question, 1f), marks.Mark("guard", 301 + Fade));
        marks.Observe(400, "guard", AiAwareness.Alerted, true);   // re-noticed: a new alert
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", 400 + Fade));
        for (int t = 400; t < 400 + Hold; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.NotNull(marks.Mark("guard", 400 + Hold - 1));
        marks.Observe(400 + Hold, "guard", AiAwareness.Alerted, true);
        Assert.Null(marks.Mark("guard", 400 + Hold));

        marks.Observe(600, "guard", AiAwareness.Unaware, true);   // back to its job, later alerted again
        marks.Observe(700, "guard", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", 700 + Fade));
    }

    [Fact]
    public void The_hold_starts_when_the_exclamation_mark_is_first_shown_and_a_cutscene_does_not_renew_it()
    {
        const int Hold = AwarenessMarks<string>.HoldTicks;
        var marks = new AwarenessMarks<string>();
        // Alerted during a cutscene: nothing; the hold starts when the cutscene ends.
        for (int t = 0; t < 500; t++) marks.Observe(t, "guard", AiAwareness.Alerted, false);
        Assert.Null(marks.Mark("guard", 500));
        for (int t = 500; t < 500 + Hold; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", 500 + Hold - 1));
        // Spent, then a cutscene while it stays alerted: no "!" after it.
        for (int t = 500 + Hold; t < 1000; t++) marks.Observe(t, "guard", AiAwareness.Alerted, t < 800);
        for (int t = 1000; t < 1100; t++) marks.Observe(t, "guard", AiAwareness.Alerted, true);
        Assert.Null(marks.Mark("guard", 1100));
        Assert.Null(marks.Outgoing("guard", 1100));
    }

    [Fact]
    public void Returning_to_the_job_fades_the_mark_out()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "guard", AiAwareness.Suspicious, true);
        marks.Observe(6, "guard", AiAwareness.Unaware, true);   // half faded in, then back to its job
        Assert.Null(marks.Mark("guard", 6));
        Assert.Equal(new AwarenessMark(G.Question, 0.5f), marks.Outgoing("guard", 6));
        Assert.Equal(new AwarenessMark(G.Question, 0.25f), marks.Outgoing("guard", 9));
        Assert.Null(marks.Outgoing("guard", 12));
        marks.Observe(9, "guard", AiAwareness.Suspicious, true);   // suspicious again while fading: from where it was
        Assert.Equal(new AwarenessMark(G.Question, 0.25f), marks.Mark("guard", 9));
        Assert.Null(marks.Outgoing("guard", 9));
    }

    [Fact]
    public void Awareness_marks_are_hidden_in_cutscenes_for_the_dead_and_for_friends()
    {
        // Review Focus 5: a Syndicate guard and a TCTF cop that both fight Konoko's enemies; the guard is alerted.
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var cop = SpawnTests.Placement(3, "cop", x: 300, team: CharacterTeam.TCTF) with { Scripts = CharacterScripts.None };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nai2_spawn cop\n}" },
            placements: new[] { LevelWorlds.Player(), guard, cop }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        var g = world.Characters.Find(BslValue.Of("guard"))!;
        var c = world.Characters.Find(BslValue.Of("cop"))!;
        ((ScriptedBrain)g.Brain).Ai.Force(world.Player!);
        ((ScriptedBrain)c.Brain).Ai.Force(g.Fighter);
        Assert.Equal((AiAwareness.Alerted, true), Awareness.Of(world, g.Fighter));
        Assert.Equal((AiAwareness.Alerted, false), Awareness.Of(world, c.Fighter));   // a friend: never
        Assert.False(Awareness.Of(world, world.Player!).Shown);

        var marks = new AwarenessMarks<Fighter>();
        void Observe()
        {
            foreach (var f in world.Combat.Fighters)
            {
                var (awareness, shown) = Awareness.Of(world, f);
                marks.Observe(world.Tick, f, awareness, shown);
            }
        }

        Observe();
        world.Step();
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Equal(G.Exclamation, marks.Mark(g.Fighter, world.Tick)?.Glyph);
        Assert.Null(marks.Mark(c.Fighter, world.Tick));

        world.Scripts.Execute("begin_cutscene");   // any cutscene, letterboxed or not: the mark fades out
        Assert.False(Awareness.Of(world, g.Fighter).Shown);
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Null(marks.Mark(g.Fighter, world.Tick));
        Assert.Null(marks.Outgoing(g.Fighter, world.Tick));
        world.Scripts.Execute("end_cutscene");   // still alerted: it returns
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark(g.Fighter, world.Tick));

        world.Scripts.Execute("chr_set_health guard 0");
        Assert.False(Awareness.Of(world, g.Fighter).Shown);
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Null(marks.Mark(g.Fighter, world.Tick));
    }

    [Fact]
    public void Departed_characters_are_dropped()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "a", AiAwareness.Alerted, true);
        marks.Observe(0, "b", AiAwareness.Suspicious, true);
        marks.Retain(new[] { "b" });
        Assert.Null(marks.Mark("a", Fade));
        Assert.NotNull(marks.Mark("b", Fade));
        marks.Clear();
        Assert.Null(marks.Mark("b", Fade));
    }
}
