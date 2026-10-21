using System.Collections.Generic;
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The Play input actions (spec §3.4, §8.10; milestone 4 spec §1; milestone 4b spec §7.2: Oni's own layout), registered
/// in the project's input map at startup so a gamepad can be bound to the same names later. Keys are physical (WASD
/// stays put on other layouts). Mouse look is raw mouse motion (an action cannot carry a delta); zoom, fire (left
/// button), the secondary fire (middle button) and kick (right button) are mouse actions; F punches, Q picks up or
/// holsters and draws, E drops, R reloads, F5 respawns, B lays out the weapon rack (a testing aid).
/// Milestone 5a (the rulings "Use key" and "Other keys"): Ctrl uses (consoles, neutral characters, manual doors), so
/// crouch is Shift and C only; Tab uses a hypo; O shows the current objective; backquote opens the script console; L
/// toggles the character labels; Esc or Enter skip a cutscene when one can be skipped (Esc otherwise opens the level
/// picker).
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
    public const string Use = "use", Hypo = "hypo", Objective = "objective", ScriptConsoleKey = "script_console";
    public const string Labels = "labels", Skip = "skip";

    public static void Register()
    {
        Add(Forward, Key.W, Key.Up);
        Add(Back, Key.S, Key.Down);
        Add(Left, Key.A, Key.Left);
        Add(Right, Key.D, Key.Right);
        Add(Sprint, Key.Capslock);
        Add(Walk, Key.Alt);
        Add(Jump, Key.Space);
        Add(Crouch, Key.Shift, Key.C);
        Add(Use, Key.Ctrl);
        Add(Hypo, Key.Tab);
        Add(Objective, Key.O);
        Add(ScriptConsoleKey, Key.Quoteleft);
        Add(Labels, Key.L);
        Add(Skip, Key.Escape, Key.Enter, Key.KpEnter);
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
    /// a press shorter than a tick (latched by the caller). Ctrl and Tab are passed raw (<see cref="PlayerInput.Use"/>,
    /// <see cref="PlayerInput.Hypo"/>): the level world applies <c>lock_keys</c> and <c>input</c> itself.
    /// </summary>
    public static PlayerInput Read(float cameraYaw, AimRay? aim, bool fireClicked = false, bool altFireClicked = false,
        bool punchClicked = false, bool kickClicked = false, IReadOnlySet<string>? masked = null)
    {
        bool Held(string action) => masked?.Contains(action) != true && Input.IsActionPressed(action);
        float Strength(string action) => masked?.Contains(action) == true ? 0 : Input.GetActionStrength(action);
        return new(
            Strength(Forward) - Strength(Back),
            Strength(Right) - Strength(Left),
            cameraYaw, Held(Walk), Held(Sprint), Held(Jump),
            Held(Crouch), Held(Punch) || punchClicked, Held(Kick) || kickClicked,
            Held(Fire) || fireClicked, Held(AltFire) || altFireClicked,
            Held(Reload), Held(Swap), Held(DropWeapon), aim,
            Use: Held(Use), Hypo: Held(Hypo));
    }

    /// <summary>The actions <see cref="Read"/> polls (what a closing screen's key may still be holding).</summary>
    public static readonly IReadOnlyList<string> Controls = new[]
    {
        Forward, Back, Left, Right, Walk, Sprint, Jump, Crouch, Punch, Kick, Fire, AltFire, Reload, Swap, DropWeapon, Use, Hypo,
    };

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
