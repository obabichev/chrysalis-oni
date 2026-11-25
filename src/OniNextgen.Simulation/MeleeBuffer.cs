namespace OniNextgen.Simulation;

/// <summary>
/// How long a punch or kick press made while she is busy is kept (R-PressWindow, docs/formats/throws-and-inputs.md §4).
/// </summary>
public enum MeleeBuffer
{
    /// <summary>
    /// AI fighters (kept as built for the melee AI): a press made while she is busy in an atomic animation or a pause
    /// waits for its end, however early it came; the combo window is the whole attack.
    /// </summary>
    Ai,

    /// <summary>
    /// The original player [L]: a press counts only in the last <c>InputBufferTicks + 1</c> ticks before the busy
    /// animation ends (an earlier one is dropped, at most one waits); an attack press during a pause is dropped, and so is
    /// a waiting press that is not a direct link when the attack ends into a pause; a combo press still counts up to
    /// <see cref="AttackControl.ComboLateTicks"/> ticks after the attack ended.
    /// </summary>
    Original,
}
