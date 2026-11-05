using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Alert (ai.md §2.3): an AI's alert level (lull &lt; low &lt; medium &lt; high &lt; combat). New knowledge raises it to its
/// kind's level (<see cref="For"/>); a raise to the same level restarts the decay. It decays one step after the class's
/// timer (high → medium 3600, medium → low 18000, low → lull 36000; combat decays on the high timer) counted only on
/// ticks the AI spends on its job (idle or patrolling, not locked in): the original decays it only in those states [L].
/// It never decays below the CHAR minimum; a script may set any level, even below it (<see cref="Set"/>) [L]. Combat
/// becomes high when the fight ends (<see cref="LeaveCombat"/>) [L]. <see cref="FirstAlertedAt"/> is when it first rose
/// to medium or more since it was last below medium (the startle window counts from it [L]; −1 while below medium or
/// before any rise). Every change restarts the decay. Times are on the AI's clock.
/// </summary>
public sealed partial class AiAlert
{
    private readonly CharacterAlert _minimum;
    private readonly AiTimers _timers;

    public AiAlert(CharacterAlert initial, CharacterAlert minimum, AiTimers timers)
    {
        Level = initial;
        _minimum = minimum;
        _timers = timers;
    }

    public CharacterAlert Level { get; private set; }

    /// <summary>When the level last changed.</summary>
    public int ChangedAt { get; private set; }

    /// <summary>When it first rose to medium or more since it was last below medium; −1 while below medium or before any rise.</summary>
    public int FirstAlertedAt { get; private set; } = -1;

    /// <summary>Ticks on the job counted towards the next decay step.</summary>
    public int DecayTicks { get; private set; }

    /// <summary>The level a kind of knowledge raises the alert to [L].</summary>
    public static CharacterAlert For(ContactKind kind) => kind switch
    {
        ContactKind.UnimportantSound => CharacterAlert.Lull,
        ContactKind.InterestingSound or ContactKind.Glimpse => CharacterAlert.Low,
        ContactKind.DangerSound or ContactKind.MeleeSound => CharacterAlert.Medium,
        ContactKind.GunshotSound or ContactKind.Alarm => CharacterAlert.High,
        _ => CharacterAlert.Combat,
    };

    /// <summary>Raises the level to <paramref name="to"/> unless it is higher; true when it rose.</summary>
    public bool Raise(CharacterAlert to, int clock)
    {
        if (to < Level) return false;
        DecayTicks = 0;
        if (to == Level) return false;
        Change(to, clock);
        return true;
    }

    /// <summary><c>ai2_setalert</c>: the level becomes <paramref name="to"/>, up or down.</summary>
    public void Set(CharacterAlert to, int clock)
    {
        DecayTicks = 0;
        if (to != Level) Change(to, clock);
    }

    /// <summary>The fight ended: a combat level becomes high.</summary>
    public void LeaveCombat(int clock)
    {
        if (Level != CharacterAlert.Combat) return;
        DecayTicks = 0;
        Change(CharacterAlert.High, clock);
    }

    /// <summary>One tick of the AI's clock; the level decays only while <paramref name="onJob"/>.</summary>
    public void Step(int clock, bool onJob)
    {
        if (!onJob || Level <= _minimum) return;
        int timer = Level switch
        {
            CharacterAlert.Medium => _timers.AlertMedium,
            CharacterAlert.Low => _timers.AlertLow,
            _ => _timers.AlertHigh,
        };
        if (timer <= 0) return;
        if (++DecayTicks < timer) return;
        DecayTicks = 0;
        Change(Level - 1, clock);
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)Level);
        hasher.Add(ChangedAt);
        hasher.Add(FirstAlertedAt);
        hasher.Add(DecayTicks);
    }

    private void Change(CharacterAlert to, int clock)
    {
        if (to < CharacterAlert.Medium) FirstAlertedAt = -1;
        else if (to > Level && FirstAlertedAt < 0) FirstAlertedAt = clock;
        Level = to;
        ChangedAt = clock;
    }
}
