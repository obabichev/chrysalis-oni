using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>
/// How a MELE move is reached through our own input path (ruling "Moves in our inputs", ai.md §4.2 "Move table"): the
/// animation type the class must have from the lookup state <see cref="From"/>, and the inputs that make the controller
/// and <see cref="AttackInput"/> ask for it: the punch or kick button, the direction held (facing-relative), crouch,
/// jump, running, and whether the press is a combo step inside the previous attack's combo window.
/// </summary>
public readonly record struct MeleeInput(AnimationType Type, AnimationState From, bool Kick, MoveDirection Direction, bool Crouch,
    bool Jump, bool Run, bool Combo)
{
    public static MeleeInput Press(T type, S from, bool kick, MoveDirection direction = MoveDirection.None, bool crouch = false,
        bool jump = false, bool run = false, bool combo = false) => new(type, from, kick, direction, crouch, jump, run, combo);
}

/// <summary>
/// The MELE moves in our inputs (ai.md §4.2 "Move table"). Attacks are presses that <see cref="AttackInput"/> turns into
/// their type (combos as presses inside the combo window, direction attacks with the direction held, low attacks with
/// crouch, running ones while running, jump attacks in the air, get-up attacks lying down); throws are forward + punch
/// or kick next to the target (R-Throw picks the side's throw); evades are a direction with crouch (rolls, the running
/// slide) or jump (jumps, the running jump); positions and maneuvers are movement intents, the taunt its animation.
/// </summary>
public static class MeleeMoveTable
{
    /// <summary>The input of an attack type; null for a type the table does not know.</summary>
    public static MeleeInput? Attack(int type)
    {
        const MoveDirection F = MoveDirection.Forward, B = MoveDirection.Back, L = MoveDirection.Left, R = MoveDirection.Right;
        return MeleeMoveNames.Name(MeleeMoveKind.Attack, type) switch
        {
            "P" => MeleeInput.Press(T.Punch, S.Standing, false),
            "PP" => MeleeInput.Press(T.Punch2, S.Standing, false, combo: true),
            "PPP" => MeleeInput.Press(T.Punch3, S.Standing, false, combo: true),
            "PPPP" => MeleeInput.Press(T.Punch4, S.Standing, false, combo: true),
            "PF" => MeleeInput.Press(T.PunchForward, S.Standing, false, F),
            "PL" => MeleeInput.Press(T.PunchLeft, S.Standing, false, L),
            "PR" => MeleeInput.Press(T.PunchRight, S.Standing, false, R),
            "PB" => MeleeInput.Press(T.PunchBack, S.Standing, false, B),
            "PD" => MeleeInput.Press(T.PunchLow, S.Standing, false, crouch: true),
            "K" => MeleeInput.Press(T.Kick, S.Standing, true),
            "KK" => MeleeInput.Press(T.Kick2, S.Standing, true, combo: true),
            "KKK" => MeleeInput.Press(T.Kick3, S.Standing, true, combo: true),
            "KKKF" => MeleeInput.Press(T.Kick3Fw, S.Standing, true, F, combo: true),
            "KF" => MeleeInput.Press(T.KickForward, S.Standing, true, F),
            "KL" => MeleeInput.Press(T.KickLeft, S.Standing, true, L),
            "KR" => MeleeInput.Press(T.KickRight, S.Standing, true, R),
            "KB" => MeleeInput.Press(T.KickBack, S.Standing, true, B),
            "KD" => MeleeInput.Press(T.KickLow, S.Standing, true, crouch: true),
            "PPK" => MeleeInput.Press(T.PPK, S.Standing, true, combo: true),
            "PPKK" => MeleeInput.Press(T.PPKK, S.Standing, true, combo: true),
            "PPKKK" => MeleeInput.Press(T.PPKKK, S.Standing, true, combo: true),
            "PPKKKKK" => MeleeInput.Press(T.PPKKKK, S.Standing, true, combo: true),
            // Rising from the crouch start with crouch released: the heavy attacks (R-AttackInput).
            "CS_P" => MeleeInput.Press(T.Punch, S.CrouchStart, false),
            "CS_K" => MeleeInput.Press(T.Kick, S.CrouchStart, true),
            // Crouched: our input makes only the low attacks and the forward ones; both crouched kicks are the low kick.
            "C_P2" => MeleeInput.Press(T.PunchLow, S.Crouch, false, crouch: true),
            "C_PF" => MeleeInput.Press(T.PunchForward, S.Crouch, false, F, crouch: true),
            "C_K1" or "C_K2" => MeleeInput.Press(T.KickLow, S.Crouch, true, crouch: true),
            "C_KF" => MeleeInput.Press(T.KickForward, S.Crouch, true, F, crouch: true),
            "GETUP_KF" => MeleeInput.Press(T.Kick, S.FallenBack, true),
            "GETUP_KB" => MeleeInput.Press(T.GetupKickBack, S.FallenBack, true, B),
            "R_P" => MeleeInput.Press(T.RunPunch, S.RunningLeftDown, false, F, run: true),
            "R_K" => MeleeInput.Press(T.RunKick, S.RunningLeftDown, true, F, run: true),
            "RB_P" => MeleeInput.Press(T.RunBackPunch, S.RunningBackLeftDown, false, B, run: true),
            "RB_K" => MeleeInput.Press(T.RunBackKick, S.RunningBackLeftDown, true, B, run: true),
            "RL_P" => MeleeInput.Press(T.SidestepLeftPunch, S.SidestepLeftLeftDown, false, L, run: true),
            "RL_K" => MeleeInput.Press(T.SidestepLeftKick, S.SidestepLeftLeftDown, true, L, run: true),
            "RR_P" => MeleeInput.Press(T.SidestepRightPunch, S.SidestepRightLeftDown, false, R, run: true),
            "RR_K" => MeleeInput.Press(T.SidestepRightKick, S.SidestepRightLeftDown, true, R, run: true),
            // The running slide: crouch pressed while running (movement.md §6.3: Konoko's is a CrouchForward).
            "R_SLIDE" => MeleeInput.Press(T.CrouchForward, S.RunningLeftDown, false, F, crouch: true, run: true),
            // In the air from a jump: the attack shortcuts start from the falling states.
            "J_P" => MeleeInput.Press(T.Punch, S.Falling, false, jump: true),
            "J_K" => MeleeInput.Press(T.Kick, S.Falling, true, jump: true),
            "JF_P" => MeleeInput.Press(T.Punch, S.FallingForward, false, F, jump: true),
            "JF_K" => MeleeInput.Press(T.Kick, S.FallingForward, true, F, jump: true),
            "JB_K" => MeleeInput.Press(T.KickBack, S.FallingBack, true, B, jump: true),
            "JL_K" => MeleeInput.Press(T.Kick, S.FallingLeft, true, L, jump: true),
            "JR_K" => MeleeInput.Press(T.Kick, S.FallingRight, true, R, jump: true),
            _ => null,
        };
    }

    /// <summary>
    /// The input of a throw: forward + punch or kick standing next to the target, or punch or kick while running; the
    /// type is the thrower's animation type for that side (R-Throw chooses the side by where the AI stands). Disarms
    /// are the plain throws (the target's animation decides, R-Disarm). Null for a type the table does not know.
    /// </summary>
    public static MeleeInput? Throw(int type)
    {
        string name = MeleeMoveNames.Name(MeleeMoveKind.Throw, type);
        bool running = name.StartsWith('R');
        bool kick = name.StartsWith("K", StringComparison.Ordinal) || name.StartsWith("RK", StringComparison.Ordinal);
        bool? front = name.Contains("_Front", StringComparison.Ordinal) ? true : name.Contains("_Behind", StringComparison.Ordinal) ? false : null;
        if (front is not { } f || name.StartsWith('?')) return null;
        return MeleeInput.Press(Throws.Kind(running, f, kick), running ? S.RunningLeftDown : S.Standing, kick, MoveDirection.Forward, run: running);
    }

    /// <summary>
    /// The input of an evade: rolls are crouch + direction standing; jumps are jump + direction standing; the running
    /// jump is jump while running; the forward slide is crouch while running. Our controller has no backward or side
    /// slides from a run: those are null, as are unknown types.
    /// </summary>
    public static MeleeInput? Evade(int type) => MeleeMoveNames.Name(MeleeMoveKind.Evade, type) switch
    {
        "JumpForward" => MeleeInput.Press(T.Jump, S.Standing, false, MoveDirection.Forward, jump: true),
        "JumpBack" => MeleeInput.Press(T.Jump, S.Standing, false, MoveDirection.Back, jump: true),
        "JumpLeft" => MeleeInput.Press(T.Jump, S.Standing, false, MoveDirection.Left, jump: true),
        "JumpRight" => MeleeInput.Press(T.Jump, S.Standing, false, MoveDirection.Right, jump: true),
        "RunJumpForward" => MeleeInput.Press(T.Jump, S.RunningLeftDown, false, MoveDirection.Forward, jump: true, run: true),
        "RollForward" => MeleeInput.Press(T.CrouchForward, S.Standing, false, MoveDirection.Forward, crouch: true),
        "RollBackward" => MeleeInput.Press(T.CrouchBack, S.Standing, false, MoveDirection.Back, crouch: true),
        "RollLeft" => MeleeInput.Press(T.CrouchLeft, S.Standing, false, MoveDirection.Left, crouch: true),
        "RollRight" => MeleeInput.Press(T.CrouchRight, S.Standing, false, MoveDirection.Right, crouch: true),
        "SlideForward" => MeleeInput.Press(T.CrouchForward, S.RunningLeftDown, false, MoveDirection.Forward, crouch: true, run: true),
        _ => null,
    };

    /// <summary>The animation a maneuver plays: the taunt; every other maneuver is movement (or standing still).</summary>
    public static AnimationType? ManeuverAnimation(int type) =>
        MeleeMoveNames.Name(MeleeMoveKind.Maneuver, type) == "Taunt" ? T.Taunt : null;

    /// <summary>
    /// A position move as movement: the direction to close or run in (facing-relative), whether it runs, crouches or
    /// jumps. Close* walks or runs as the distance needs; Run* and RunJump* run; StartToCrouch and Crouch crouch;
    /// Stand stands; JumpUp and JumpForward jump. False for a type the table does not know.
    /// </summary>
    public static bool IsPosition(int type, out MoveDirection direction, out bool run, out bool crouch, out bool jump)
    {
        string name = MeleeMoveNames.Name(MeleeMoveKind.Position, type);
        direction = name.EndsWith("Forward", StringComparison.Ordinal) ? MoveDirection.Forward
            : name.EndsWith("Back", StringComparison.Ordinal) ? MoveDirection.Back
            : name.EndsWith("Left", StringComparison.Ordinal) ? MoveDirection.Left
            : name.EndsWith("Right", StringComparison.Ordinal) ? MoveDirection.Right
            : MoveDirection.None;
        run = name.StartsWith("Run", StringComparison.Ordinal);
        crouch = name is "StartToCrouch" or "Crouch";
        jump = name.Contains("Jump", StringComparison.Ordinal);
        return !name.StartsWith('?');
    }

    /// <summary>
    /// What the class must be able to play for <paramref name="move"/>, as the lookup the controller will make: an
    /// attack's, throw's or evade's input; for a crouching position or the Crouch maneuver the crouch, for a jumping
    /// position the jump (running for RunJump*), for the taunt the taunt, for a get-up maneuver its get-up from lying on
    /// the back. Null when the move needs nothing beyond walking, running and standing (closing in, runs, advance,
    /// retreat, circles, pause, random stop, stand). BarabasWave rises from the crouch start with the kick: the class's
    /// heavy kick, whose animation sets off the wave. <paramref name="known"/> is false for types the table does not
    /// know: such a move breaks its technique.
    /// </summary>
    public static MeleeInput? Required(MeleeMove move, out bool known)
    {
        known = true;
        switch (move.Kind)
        {
            case MeleeMoveKind.Attack:
                return Attack(move.Type) ?? Unknown(out known);
            case MeleeMoveKind.Throw:
                return Throw(move.Type) ?? Unknown(out known);
            case MeleeMoveKind.Evade:
                return Evade(move.Type) ?? Unknown(out known);
            case MeleeMoveKind.Position:
                if (!IsPosition(move.Type, out var direction, out bool run, out bool crouch, out bool jump)) return Unknown(out known);
                if (crouch) return MeleeInput.Press(T.Crouch, S.Standing, false, crouch: true);
                if (jump) return MeleeInput.Press(T.Jump, run ? S.RunningLeftDown : S.Standing, false, direction, jump: true, run: run);
                return null;
            default:
                return MeleeMoveNames.Name(MeleeMoveKind.Maneuver, move.Type) switch
                {
                    "Advance" or "Retreat" or "CircleLeft" or "CircleRight" or "Pause" or "RandomStop" => null,
                    "Crouch" => MeleeInput.Press(T.Crouch, S.Standing, false, crouch: true),
                    "BarabasWave" => MeleeInput.Press(T.Kick, S.CrouchStart, true),
                    "Taunt" => MeleeInput.Press(T.Taunt, S.Standing, false),
                    "GetUpForward" => MeleeInput.Press(T.Run, S.FallenBack, false, MoveDirection.Forward),
                    "GetUpBackward" => MeleeInput.Press(T.RunBackwards, S.FallenBack, false, MoveDirection.Back),
                    "GetUpRollLeft" => MeleeInput.Press(T.StandingTurnLeft, S.FallenBack, false, MoveDirection.Left),
                    "GetUpRollRight" => MeleeInput.Press(T.StandingTurnRight, S.FallenBack, false, MoveDirection.Right),
                    _ => Unknown(out known),
                };
        }
    }

    private static MeleeInput? Unknown(out bool known)
    {
        known = false;
        return null;
    }
}
