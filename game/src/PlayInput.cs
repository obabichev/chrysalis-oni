using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The Play input actions (spec §3.4, §8.10), registered in the project's input map at startup so a gamepad can be bound
/// to the same names later. Keys are physical (WASD stays put on other layouts). Mouse look is raw mouse motion
/// (an action cannot carry a delta); zoom is an action on the wheel.
/// </summary>
public static class PlayInput
{
    public const string Forward = "move_forward", Back = "move_back", Left = "move_left", Right = "move_right";
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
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
        AddButton(ZoomIn, MouseButton.WheelUp);
        AddButton(ZoomOut, MouseButton.WheelDown);
    }

    /// <summary>The intent from the held actions, with directions relative to the camera yaw (W = into the screen).</summary>
    public static MovementIntent Read(float cameraYaw)
    {
        float forward = Input.GetActionStrength(Forward) - Input.GetActionStrength(Back);
        float right = Input.GetActionStrength(Right) - Input.GetActionStrength(Left);
        return new MovementIntent(MovementIntent.FromCamera(forward, right, cameraYaw),
            Walk: Input.IsActionPressed(Walk), Sprint: Input.IsActionPressed(Sprint),
            Jump: Input.IsActionPressed(Jump), Crouch: Input.IsActionPressed(Crouch));
    }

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
