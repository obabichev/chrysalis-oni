namespace OniNextgen.Game.Menus;

/// <summary>
/// What Play is doing when Esc or the pad's Start arrives: a level plays (<paramref name="Active"/>), a level loads, a
/// cutscene offers a skip, a skip fades or runs, a Play screen (text console, splash, death screen, script console)
/// owns the input, the level is lost (the death screen follows), a cutscene runs or the scripts hold her input
/// (<paramref name="Cutscene"/>).
/// </summary>
public readonly record struct PlayState(bool Active, bool Loading, bool SkipOffered, bool SkipRunning, bool ScreenOpen, bool Dying, bool Cutscene = false);

/// <summary>
/// The ruling "Pause, Esc and Start": the pause menu opens only while Play owns the input — not while loading, while a
/// skip runs, while a Play screen is up (that screen handles Esc) or once the level is lost; a cutscene without a skip
/// offer may be paused (it freezes). Esc skips when a skip is offered and pauses otherwise; the pad's Start always asks
/// for the pause. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public static class PauseGate
{
    public static bool CanPause(PlayState state) =>
        state.Active && !state.Loading && !state.SkipRunning && !state.ScreenOpen && !state.Dying;

    /// <summary>The info screen (F1, hud.md §3.5): when the pause may open, and neither a cutscene nor a skip is on.</summary>
    public static bool CanOpenInfo(PlayState state) => CanPause(state) && !state.Cutscene && !state.SkipOffered;

    public static bool EscapeSkips(PlayState state) =>
        state.Active && !state.Loading && state.SkipOffered && !state.SkipRunning && !state.ScreenOpen;

    /// <summary>
    /// A gamepad was unplugged in Play (milestone 6, Review Focus 5; the modern convention, the original had no pads):
    /// the pause menu opens when that pad was what she played with (<paramref name="padInUse"/>: the last input came
    /// from it) and the pause may open now; with the keyboard and mouse in use nothing happens.
    /// </summary>
    public static bool PauseOnPadLost(PlayState state, bool padInUse) => padInUse && CanPause(state);
}
