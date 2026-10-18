using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The Play input actions (spec §3.4, §8.10; milestone 4 spec §1), registered in the project's input map at startup so a
/// gamepad can be bound to the same names later. Keys are physical (WASD stays put on other layouts). Mouse look is raw
/// mouse motion (an action cannot carry a delta); zoom, punch (left button) and kick (right button) are mouse actions.
/// </summary>
public static class PlayInput
{
    public const string Forward = "move_forward", Back = "move_back", Left = "move_left", Right = "move_right";
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
    public const string Punch = "punch", Kick = "kick", Respawn = "respawn";
    public const string ZoomIn = "camera_zoom_in", ZoomOut = "camera_zoom_out";

    public static void Register()
    {
        Add(Forward, Key.W, Key.Up);
        Add(Back, Key.S, Key.Down);
        Add(Left, Key.A, Key.Left);
        Add(Right, Key.D, Key.Right);
        Add(Sprint, Key.Shift);
        Add(Walk, Key.Alt);
        Add(Jump, Key.Space);
        Add(Crouch, Key.Ctrl, Key.C);
        Add(Respawn, Key.R);
        AddButton(Punch, MouseButton.Left);
        AddButton(Kick, MouseButton.Right);
        AddButton(ZoomIn, MouseButton.WheelUp);
        AddButton(ZoomOut, MouseButton.WheelDown);
    }

    /// <summary>
    /// The held controls, with directions relative to the camera yaw (the player brain turns them toward a soft-lock
    /// target). <paramref name="punchClicked"/>/<paramref name="kickClicked"/> count a click shorter than a tick.
    /// </summary>
    public static PlayerInput Read(float cameraYaw, bool punchClicked = false, bool kickClicked = false) => new(
        Input.GetActionStrength(Forward) - Input.GetActionStrength(Back),
        Input.GetActionStrength(Right) - Input.GetActionStrength(Left),
        cameraYaw, Input.IsActionPressed(Walk), Input.IsActionPressed(Sprint), Input.IsActionPressed(Jump),
        Input.IsActionPressed(Crouch), Input.IsActionPressed(Punch) || punchClicked, Input.IsActionPressed(Kick) || kickClicked);

    private static void Add(string action, params Key[] keys)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void AddButton(string action, MouseButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
