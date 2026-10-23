using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using A = OniNextgen.Formats.Templates.CharacterAlert;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Alert (ai.md §2.3): the alert level, raised by contact kinds and decaying slowly on the job.</summary>
public class AiAlertTests
{
    private static readonly AiTimers Timers = AiTimers.From(OnccAi.Default);

    [Fact]
    public void Kinds_raise_the_alert_to_their_level()
    {
        var expected = new Dictionary<ContactKind, A>
        {
            [ContactKind.UnimportantSound] = A.Lull, [ContactKind.InterestingSound] = A.Low, [ContactKind.DangerSound] = A.Medium,
            [ContactKind.MeleeSound] = A.Medium, [ContactKind.GunshotSound] = A.High, [ContactKind.Glimpse] = A.Low,
            [ContactKind.Sight] = A.Combat, [ContactKind.HitMelee] = A.Combat, [ContactKind.HitGun] = A.Combat,
            [ContactKind.Alarm] = A.High, [ContactKind.Forced] = A.Combat,
        };
        Assert.Equal(Enum.GetValues<ContactKind>().Length, expected.Count);
        foreach (var (kind, level) in expected)
        {
            Assert.Equal(level, AiAlert.For(kind));
            var alert = new AiAlert(A.Lull, A.Lull, Timers);
            Assert.Equal(level > A.Lull, alert.Raise(AiAlert.For(kind), 7));
            Assert.Equal(level, alert.Level);
        }
    }

    [Fact]
    public void Alert_never_rises_by_a_lower_kind()
    {
        var alert = new AiAlert(A.Low, A.Low, Timers);
        Assert.Equal((A.Low, 0, -1), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.True(alert.Raise(A.High, 10));
        Assert.Equal((A.High, 10, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.False(alert.Raise(A.Low, 20));
        Assert.False(alert.Raise(A.High, 30));      // the same level: no rise (but the decay restarts)
        Assert.Equal((A.High, 10, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.True(alert.Raise(A.Combat, 40));
        Assert.Equal((A.Combat, 40, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));   // first alerted stays
    }

    /// <summary>Steps <paramref name="alert"/> on its job from <paramref name="from"/> until its level changes; the clock then.</summary>
    private static int StepUntilChange(AiAlert alert, int from, bool onJob = true, int limit = 100000)
    {
        var level = alert.Level;
        for (int clock = from; clock < from + limit; clock++)
        {
            alert.Step(clock, onJob);
            if (alert.Level != level) return clock;
        }
        return -1;
    }

    [Fact]
    public void Alert_decays_high_to_medium_after_3600_medium_to_low_after_18000_low_to_lull_after_36000()
    {
        var alert = new AiAlert(A.Lull, A.Lull, Timers);
        alert.Raise(A.High, 0);
        Assert.Equal(3600, StepUntilChange(alert, 1));
        Assert.Equal((A.Medium, 3600, 0), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.Equal(3600 + 18000, StepUntilChange(alert, 3601));
        Assert.Equal((A.Low, -1), (alert.Level, alert.FirstAlertedAt));   // below medium: startles again later
        Assert.Equal(3600 + 18000 + 36000, StepUntilChange(alert, 3601 + 18000));
        Assert.Equal(A.Lull, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 60000, limit: 50000));   // nothing below lull
    }

    [Fact]
    public void Alert_never_decays_below_the_minimum()
    {
        var alert = new AiAlert(A.Low, A.Medium, Timers);
        Assert.Equal(A.Low, alert.Level);   // an initial level below the minimum is kept
        alert.Raise(A.High, 0);
        Assert.Equal(3600, StepUntilChange(alert, 1));
        Assert.Equal(A.Medium, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 3601, limit: 60000));
    }

    [Fact]
    public void Alert_decays_only_on_the_job_and_combat_becomes_high_after_the_fight()
    {
        var alert = new AiAlert(A.Low, A.Low, Timers);
        alert.Raise(A.Combat, 0);
        Assert.Equal(-1, StepUntilChange(alert, 1, onJob: false, limit: 50000));   // fighting, pursuing: no decay [L]
        alert.LeaveCombat(50001);
        Assert.Equal((A.High, 50001), (alert.Level, alert.ChangedAt));
        alert.LeaveCombat(50002);                                                    // only from combat
        Assert.Equal((A.High, 50001), (alert.Level, alert.ChangedAt));

        // The decay counts only ticks on the job: 3000 on it, 1000 away, 600 more on it.
        for (int clock = 50002; clock < 53002; clock++) alert.Step(clock, onJob: true);
        for (int clock = 53002; clock < 54002; clock++) alert.Step(clock, onJob: false);
        Assert.Equal(A.High, alert.Level);
        Assert.Equal(54601, StepUntilChange(alert, 54002));
        Assert.Equal(A.Medium, alert.Level);

        // A combat level met on the job (a script set it) decays on the high timer.
        var set = new AiAlert(A.Lull, A.Lull, Timers);
        set.Set(A.Combat, 0);
        Assert.Equal(3600, StepUntilChange(set, 1));
        Assert.Equal(A.High, set.Level);
    }

    [Fact]
    public void Set_alert_sets_any_level_and_decay_stops_at_the_minimum()
    {
        // ai2_setalert raises or lowers to the named level, even below the minimum [L]; the alert never decays below
        // the minimum, and does not rise back to it by itself.
        var alert = new AiAlert(A.Medium, A.Medium, Timers);
        alert.Set(A.High, 5);
        Assert.Equal((A.High, 5, 5), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        alert.Set(A.Lull, 9);
        Assert.Equal((A.Lull, 9, -1), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.Equal(-1, StepUntilChange(alert, 10, limit: 40000));
        alert.Set(A.Lull, 11);
        Assert.Equal(9, alert.ChangedAt);    // no change
        alert.Set(A.High, 20);
        Assert.Equal(20 + 3600, StepUntilChange(alert, 21));
        Assert.Equal(A.Medium, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 3621, limit: 40000));
    }

    [Fact]
    public void Alert_hash_changes_with_level_and_timers()
    {
        ulong Hash(Action<AiAlert> change)
        {
            var a = new AiAlert(A.Low, A.Low, Timers);
            change(a);
            var h = new StateHasher();
            a.Hash(h);
            return h.Value;
        }
        var hashes = new[]
        {
            Hash(_ => { }), Hash(a => a.Raise(A.Medium, 0)), Hash(a => a.Raise(A.Medium, 1)), Hash(a => a.Raise(A.High, 1)),
            Hash(a => { a.Raise(A.High, 1); a.Step(2, true); }),
        };
        Assert.Equal(hashes.Length, hashes.Distinct().Count());
    }
}
