using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-WaitAnim's name table (scripted-characters.md §7.4): the animation-type and state names BSL uses (the engine's,
/// e.g. <c>Throw_Forward_Punch</c>, <c>Autopistol_Recoil</c>, <c>Run_Slide</c>) match our enum names ignoring case and
/// underscores, except the reloads the engine names by their weapon: <c>Reload_Rifle</c> is
/// <see cref="AnimationType.ReloadPhaseRifle"/> and <c>Reload_Stream</c> <see cref="AnimationType.ReloadPhaseStream"/>.
/// </summary>
public static class AnimationTypeNames
{
    private static readonly Dictionary<string, AnimationType> Types = Table<AnimationType>();
    private static readonly Dictionary<string, AnimationState> States = Table<AnimationState>();

    static AnimationTypeNames()
    {
        Types["reloadrifle"] = AnimationType.ReloadPhaseRifle;
        Types["reloadstream"] = AnimationType.ReloadPhaseStream;
    }

    /// <summary>The animation type a BSL name stands for; null when there is none (also for <c>None</c>).</summary>
    public static AnimationType? Type(string bslName) =>
        Types.TryGetValue(Key(bslName), out var t) && t != AnimationType.None ? t : null;

    /// <summary>The animation state a BSL name stands for; null when there is none (also for <c>None</c>).</summary>
    public static AnimationState? State(string bslName) =>
        States.TryGetValue(Key(bslName), out var s) && s != AnimationState.None ? s : null;

    private static string Key(string name) => name.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();

    private static Dictionary<string, T> Table<T>() where T : struct, Enum =>
        Enum.GetValues<T>().GroupBy(v => Key(v.ToString())).ToDictionary(g => g.Key, g => g.First());
}
