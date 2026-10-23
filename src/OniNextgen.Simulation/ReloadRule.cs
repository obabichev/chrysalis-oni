namespace OniNextgen.Simulation;

/// <summary>What an empty magazine does when the trigger is pulled (R-ManualReload, docs/formats/weapons.md).</summary>
public enum ReloadRule
{
    /// <summary>AI holders (the original's AI rule, kept): a dry pull or the trigger held into an empty magazine reloads when there is a spare.</summary>
    Ai,

    /// <summary>The original player [L]: a new press on an empty magazine reloads (clicks without a spare); holding the trigger through the last round only clicks.</summary>
    Original,

    /// <summary>The remaster's player (default): only the reload key reloads; a press or a held trigger on an empty magazine clicks.</summary>
    Manual,
}

/// <summary>R-ManualReload's decisions, one tick of the shooting phase at a time.</summary>
public static class Reloads
{
    /// <summary>Whether this tick starts a reload: <paramref name="dryPull"/> is a new press on an empty magazine, <paramref name="held"/> the trigger held on one.</summary>
    public static bool Starts(ReloadRule rule, bool dryPull, bool held) => rule switch
    {
        ReloadRule.Ai => dryPull || held,
        ReloadRule.Original => dryPull,
        _ => false,
    };

    /// <summary>
    /// Whether the weapon clicks (its empty sound): <paramref name="ranDry"/> is the first tick the held trigger finds
    /// the magazine empty; <paramref name="spare"/> that a reload started or could start. AI holders stay silent.
    /// </summary>
    public static bool Clicks(ReloadRule rule, bool dryPull, bool ranDry, bool spare) => rule switch
    {
        ReloadRule.Original => dryPull && !spare || ranDry,
        ReloadRule.Manual => dryPull || ranDry,
        _ => false,
    };
}
