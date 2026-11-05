using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>A controller's overlay tracks: the weapon's (recoil, reload, holster, draw) and the hit flinch (HitOverlay).</summary>
public enum OverlaySlot { Weapon, Hit }

/// <summary>
/// One overlay track (docs/formats/weapons.md §3.1): an overlay animation playing on top of whatever the base animation
/// does, stepped with the controller. Like the base animation it shows frame 0 when started and one frame more after
/// every tick; it ends after its last frame. <see cref="ActionNow"/> and <see cref="EndedNow"/> hold for the one tick
/// on which the action frame is reached or the overlay ends.
/// </summary>
public sealed partial class OverlayPlayer
{
    public MoveAnimation? Animation { get; private set; }

    /// <summary>The overlay frame shown after the last tick.</summary>
    public int Frame { get; private set; }

    public bool Active => Animation is not null;

    /// <summary>The overlay reached its action frame on the last tick (a reload refills, a holster puts the weapon away).</summary>
    public bool ActionNow { get; private set; }

    /// <summary>The overlay played its last frame on the last tick and is gone.</summary>
    public bool EndedNow { get; private set; }

    public void Start(MoveAnimation overlay)
    {
        Animation = overlay;
        Frame = 0;
        ActionNow = overlay.ActionFrame == 0;
        EndedNow = false;
    }

    /// <summary>Cancels the overlay: no action frame and no end are reported.</summary>
    public void Stop()
    {
        Animation = null;
        Frame = 0;
        ActionNow = EndedNow = false;
    }

    /// <summary>One tick: the next frame, or the end after the last one.</summary>
    internal void Step()
    {
        ActionNow = EndedNow = false;
        if (Animation is not { } overlay) return;
        Frame++;
        if (Frame >= overlay.FrameCount)
        {
            Animation = null;
            Frame = 0;
            EndedNow = true;
            return;
        }
        ActionNow = Frame == overlay.ActionFrame;
    }

    /// <summary>Recoils (types 149–156) restart on every shot and give way to every other weapon overlay.</summary>
    internal static bool IsRecoil(AnimationType type) => type is >= AnimationType.AutopistolRecoil and <= AnimationType.ScreamerRecoil;
}
