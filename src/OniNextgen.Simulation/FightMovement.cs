using S = OniNextgen.Formats.Templates.AnimationState;
using G = OniNextgen.Simulation.CharacterController.StateGroup;

namespace OniNextgen.Simulation;

/// <summary>
/// The ruling "Fight movement" (docs/formats/movement.md §11; the user's decision, modern, away from the original): in
/// the unarmed fight stance the player runs, walks, sprints and turns exactly as out of it, and Oni's stance moves are
/// kept by asking for them as if she were in the stance state her direction would have put her in.
/// </summary>
public static class FightMovement
{
    /// <summary>The setting: false brings back Oni's stance movement (back runs and sidesteps, always facing the camera heading).</summary>
    public const bool Enabled = true;

    /// <summary>
    /// The lookup state an attack or flip asks from: where a press with <paramref name="direction"/> (relative to the
    /// camera heading) would have found her in the stance. Running or starting to run that way counts as Oni's back run or
    /// sidestep (same foot), a crouch-run other than forward as the crouch, a forward jump as the side or back jump
/// (<paramref name="direction"/> is then where she flies).
    /// </summary>
    public static S StanceState(S state, MoveDirection direction)
    {
        switch (CharacterController.Group(state))
        {
            case G.Running:
                bool leftDown = state == S.RunningLeftDown;
                return direction switch
                {
                    MoveDirection.Back => leftDown ? S.RunningBackLeftDown : S.RunningBackRightDown,
                    MoveDirection.Left => leftDown ? S.SidestepLeftLeftDown : S.SidestepLeftRightDown,
                    MoveDirection.Right => leftDown ? S.SidestepRightLeftDown : S.SidestepRightRightDown,
                    _ => state,
                };
            case G.RunStart:
                return direction switch
                {
                    MoveDirection.Back => S.RunBackStart,
                    MoveDirection.Left => S.SidestepLeftStart,
                    MoveDirection.Right => S.SidestepRightStart,
                    _ => state,
                };
            case G.CrouchMoving:
                return direction == MoveDirection.Forward ? state : S.Crouch;
            case G.Air when state == S.FlyingForward:
                return direction switch
                {
                    MoveDirection.Back => S.FlyingBack,
                    MoveDirection.Left => S.FlyingLeft,
                    MoveDirection.Right => S.FlyingRight,
                    _ => state,
                };
            case G.Air when state == S.FallingForward:
                return direction switch
                {
                    MoveDirection.Back => S.FallingBack,
                    MoveDirection.Left => S.FallingLeft,
                    MoveDirection.Right => S.FallingRight,
                    _ => state,
                };
            default:
                return state;
        }
    }
}
