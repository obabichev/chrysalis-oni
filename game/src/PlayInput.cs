using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The Play input actions (spec §3.4, §8.10; milestone 4 spec §1; milestone 4b spec §7.2: Oni's own layout), registered
/// in the project's input map at startup so a gamepad can be bound to the same names later. Keys are physical (WASD
/// stays put on other layouts). Mouse look is raw mouse motion (an action cannot carry a delta); zoom, fire (left
/// button), the secondary fire (middle button) and kick (right button) are mouse actions; F punches, Q picks up or
/// holsters and draws, E drops, R reloads, F5 respawns, B lays out the weapon rack (a testing aid).
/// </summary>
public static class PlayInput
{
    public const string Forward = "move_forward", Back = "move_back", Left = "move_left", Right = "move_right";
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
    public const string Fire = "fire", AltFire = "fire2", Punch = "punch", Kick = "kick";
    public const string Swap = "swap", DropWeapon = "drop_weapon", Reload = "reload", Respawn = "respawn";
    public const string WeaponRack = "weapon_rack";
    public const string SparSpawn = "spar_spawn", SparClear = "spar_clear", SparPrevious = "spar_previous", SparNext = "spar_next";
    public const string SparPassive = "spar_passive", SparCalmer = "spar_calmer", SparFiercer = "spar_fiercer";
    public const string ZoomIn = "camera_zoom_in", ZoomOut = "camera_zoom_out";

    public static void Register()
    {
        Add(Forward, Key.W, Key.Up);
        Add(Back, Key.S, Key.Down);
        Add(Left, Key.A, Key.Left);
        Add(Right, Key.D, Key.Right);
        Add(Sprint, Key.Capslock);
        Add(Walk, Key.Alt);
        Add(Jump, Key.Space);
        Add(Crouch, Key.Shift, Key.Ctrl, Key.C);
        Add(Punch, Key.F);
        Add(Swap, Key.Q);
        Add(DropWeapon, Key.E);
        Add(Reload, Key.R);
        Add(Respawn, Key.F5);
        Add(WeaponRack, Key.B);
        Add(SparSpawn, Key.G);
        Add(SparClear, Key.X);
        Add(SparPrevious, Key.Bracketleft);
        Add(SparNext, Key.Bracketright);
        Add(SparPassive, Key.P);
        Add(SparCalmer, Key.Minus);
        Add(SparFiercer, Key.Equal);
        AddButton(Fire, MouseButton.Left);
        AddButton(AltFire, MouseButton.Middle);
        AddButton(Kick, MouseButton.Right);
        AddButton(ZoomIn, MouseButton.WheelUp);
        AddButton(ZoomOut, MouseButton.WheelDown);
    }

    /// <summary>
    /// The held controls, with directions relative to the camera yaw (in the combat stance she faces the camera
    /// heading, so they are also hers) and the camera's centre ray <paramref name="aim"/>. The <c>clicked</c> flags count
    /// a press shorter than a tick (latched by the caller).
    /// </summary>
    public static PlayerInput Read(float cameraYaw, AimRay? aim, bool fireClicked = false, bool altFireClicked = false,
        bool punchClicked = false, bool kickClicked = false) => new(
        Input.GetActionStrength(Forward) - Input.GetActionStrength(Back),
        Input.GetActionStrength(Right) - Input.GetActionStrength(Left),
        cameraYaw, Input.IsActionPressed(Walk), Input.IsActionPressed(Sprint), Input.IsActionPressed(Jump),
        Input.IsActionPressed(Crouch), Input.IsActionPressed(Punch) || punchClicked, Input.IsActionPressed(Kick) || kickClicked,
        Input.IsActionPressed(Fire) || fireClicked, Input.IsActionPressed(AltFire) || altFireClicked,
        Input.IsActionPressed(Reload), Input.IsActionPressed(Swap), Input.IsActionPressed(DropWeapon), aim);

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
