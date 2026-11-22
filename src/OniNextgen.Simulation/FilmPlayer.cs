using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// How <c>playback</c> puts a character at its film's start (cutscenes.md §1.2): teleport there (no mode), stay where
/// it is (<c>fromhere</c>), or glide there over some ticks ignoring collision (<c>interp N</c>).
/// </summary>
public enum FilmMode { Snap, FromHere, Interp }

/// <summary>
/// One playing FILM: recorded input fed through the normal controller (R-FILM-INPUT, R-FILM-PLAY; cutscenes.md §1.1,
/// §1.2; the ruling "Films are player input"). <see cref="Start"/> snaps the character's facing and aims to the film's
/// in every mode, then teleports it, leaves it, or sets up a collision-free glide (refused beyond
/// <see cref="MaxInterpDistance"/> units). Each tick <see cref="Next"/> gives the <see cref="PlayerInput"/> of the
/// current frame: the buttons of the last record at or before it (held; the controller and the player's brain find the
/// presses themselves, so a press happens only where a record changes the buttons), the record's mouse deltas only on
/// its own tick, turning a desired facing the input carries as <see cref="PlayerInput.CameraYaw"/> with
/// <see cref="PlayerInput.FaceCamera"/> set (so Forward, Backward and the steps are the character's own directions);
/// with LookMode held the turn goes to the aim instead. The film is finished once <see cref="FilmRecord.FrameCount"/>
/// frames have been given. Not reproduced: the Cutscene1/2 buttons' special TRAMs (no film of the data presses them)
/// and turning by the TurnLeft/TurnRight keys (unused).
/// </summary>
public sealed partial class FilmPlayer
{
    /// <summary><c>interp</c> without a tick count glides this many ticks [L].</summary>
    public const int DefaultInterpTicks = 30;

    /// <summary>An <c>interp</c> film is refused when its start is farther than this (units) [L].</summary>
    public const float MaxInterpDistance = 80;

    /// <summary>A mouse delta of 1 turns this many radians [L].</summary>
    public const float TurnPerDelta = 1 / 64f;

    private int _key = -1;

    public FilmPlayer(FilmRecord film, FilmMode mode, int interpTicks)
    {
        Film = film;
        Mode = mode;
        InterpTicks = Math.Max(1, interpTicks);
    }

    public FilmRecord Film { get; }
    public FilmMode Mode { get; }

    /// <summary>The glide's length in ticks (<see cref="FilmMode.Interp"/>; at least 1).</summary>
    public int InterpTicks { get; }

    /// <summary>The next frame to give (frames given so far).</summary>
    public int Frame { get; private set; }

    /// <summary>All <see cref="FilmRecord.FrameCount"/> frames have been given.</summary>
    public bool Finished => Frame >= Film.FrameCount;

    /// <summary>The facing the character turns to (radians; the film's desired facing turned by its mouse deltas).</summary>
    public float Yaw { get; private set; }

    /// <summary>The aim's left/right and up/down angles (radians; nothing aims by them in 5a).</summary>
    public float AimLeftRight { get; private set; }

    public float AimUpDown { get; private set; }

    /// <summary>The glide's move per tick (<see cref="FilmMode.Interp"/>) and the ticks of it left.</summary>
    public Vector3 GlideStep { get; private set; }

    public int GlideLeft { get; private set; }

    /// <summary>
    /// R-FILM-PLAY: snaps the facing and aims (in every mode, even when refused [L]), then teleports (landing an
    /// airborne character, standing up a fallen living one: R-CutsceneStand), stays, or prepares the glide; false (no film) when an <c>interp</c> start is too far.
    /// </summary>
    public bool Start(Fighter self)
    {
        var controller = self.Controller;
        controller.ClearSprint();
        controller.SetFacing(Film.Facing);
        Yaw = Film.DesiredFacing;
        AimLeftRight = Film.AimLeftRight;
        AimUpDown = Film.AimUpDown;
        switch (Mode)
        {
            case FilmMode.Snap:
                controller.Teleport(Film.Position);
                bool fallen = self.Alive && CharacterController.Group(controller.State) == CharacterController.StateGroup.Fallen;
                if (!controller.OnFloor || fallen)
                {
                    // Landed and forced to stand [L]: a fall loop left playing on the floor would never land (level 1's
                    // SwingKonokoSet after her swing through the window: she hopped in jump_idle until the health lesson).
                    // R-CutsceneStand (ours): knocked down or lying, alive, she is stood up in the film's pose too (AE
                    // level 9's Elev1KonokoSet kept her lying in the lift); a knockdown waiting for a landing is dropped.
                    controller.Place(Film.Position, null);
                    if (self.Alive)
                    {
                        controller.LandAs = null;
                        self.StopKnockback();
                    }
                    if (self.Alive || CharacterController.Group(controller.State) != CharacterController.StateGroup.Fallen) controller.ForceStand();
                }
                break;
            case FilmMode.Interp:
                var delta = Film.Position - self.Position;
                if (delta.LengthSquared() > MaxInterpDistance * MaxInterpDistance) return false;
                GlideStep = delta / InterpTicks;
                GlideLeft = InterpTicks;
                break;
        }
        self.Moved();
        return true;
    }

    /// <summary>
    /// R-FILM-INPUT: the input of the current frame (then the next frame). Deltas turn by
    /// <c>−turnLR/64</c> (yaw) and <c>+turnUD/64</c> (pitch) rad, times the held weapon's aiming speed × 0.5 when armed.
    /// </summary>
    public PlayerInput Next(Fighter self)
    {
        var keys = Film.Keys;
        while (_key + 1 < keys.Count && keys[_key + 1].Frame <= Frame) _key++;
        var key = _key >= 0 ? keys[_key] : default;
        var held = key.Keys;
        if (_key >= 0 && key.Frame == Frame)
        {
            float scale = TurnPerDelta * (self.Armed ? self.Weapon!.Class.Data.MouseSensitivity * 0.5f : 1);
            float turn = -key.TurnLeftRight * scale;
            if ((held & FilmButtons.LookMode) != 0) AimLeftRight += turn;
            else Yaw = Wrap(Yaw + turn);
            AimUpDown += key.TurnUpDown * scale;
        }
        Frame++;
        bool Has(FilmButtons b) => (held & b) != 0;
        float forward = (Has(FilmButtons.Forward) ? 1 : 0) - (Has(FilmButtons.Backward) ? 1 : 0);
        float right = (Has(FilmButtons.StepRight) ? 1 : 0) - (Has(FilmButtons.StepLeft) ? 1 : 0);
        return new PlayerInput(forward, right, Yaw + MathF.PI, Walk: Has(FilmButtons.Walk), Jump: Has(FilmButtons.Jump),
            Crouch: Has(FilmButtons.Crouch), Punch: Has(FilmButtons.Punch), Kick: Has(FilmButtons.Kick), Fire: Has(FilmButtons.Fire1),
            AltFire: Has(FilmButtons.Fire2), Reload: Has(FilmButtons.Reload), Swap: Has(FilmButtons.Swap), DropWeapon: Has(FilmButtons.Drop),
            Use: Has(FilmButtons.Action), Hypo: Has(FilmButtons.Hypo), FaceCamera: true, Block: Has(FilmButtons.Block),
            LookMode: Has(FilmButtons.LookMode));
    }

    /// <summary>One tick of the <c>interp</c> glide (after the film's first frame; ignores collision) [L]; false when none is left.</summary>
    public bool Glide(Fighter self)
    {
        if (GlideLeft <= 0 || Frame == 0) return false;
        self.Controller.Shift(GlideStep);
        self.Moved();
        GlideLeft--;
        return true;
    }

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
