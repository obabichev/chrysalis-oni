using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Controls;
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
/// Milestone 6 (the rulings "Rebindable actions" and "Mouse and pad look"): the rebindable actions come from the
/// player's <see cref="InputBindings"/> (<see cref="InputMapAdapter.Apply"/>; the defaults are the keys above and the
/// ruling's pad layout), H is the action <see cref="HudHelp"/>, the right stick drives the four <c>look_*</c> actions, and
/// Esc and the pad's Start are the fixed <see cref="Pause"/> (Esc still skips when a skip is offered). The other fixed
/// actions (F5, B, the sparring keys, L, backquote) are registered here as before. F1 is the action <see cref="Info"/>,
/// the info screen with the list of moves (hud.md §3.5).
/// </summary>
public static class PlayInput
{
    public const string Forward = "move_forward", Back = "move_back", Left = "move_left", Right = "move_right";
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
    public const string Fire = "fire", AltFire = "fire2", Punch = "punch", Kick = "kick";
    public const string Swap = "swap", DropWeapon = "drop_weapon", Reload = "reload", Respawn = "respawn";
    public const string WeaponRack = "weapon_rack";

    /// <summary>The user's test key: back to full health. Works with the developer tools off, so it goes before the build is shared (demo roadmap, "To do later").</summary>
    public const string TestHeal = "test_heal";
    public const string SparSpawn = "spar_spawn", SparClear = "spar_clear", SparPrevious = "spar_previous", SparNext = "spar_next";
    public const string SparPassive = "spar_passive", SparCalmer = "spar_calmer", SparFiercer = "spar_fiercer";
    public const string ZoomIn = "camera_zoom_in", ZoomOut = "camera_zoom_out";
    public const string Use = "use", Hypo = "hypo", Objective = "objective", ScriptConsoleKey = "script_console";
    public const string Labels = "labels", Skip = "skip";
    public const string Info = "info", HudHelp = "hud_help", LookLeft = "look_left", LookRight = "look_right", LookUp = "look_up", LookDown = "look_down";
    public const string Pause = "pause";

    /// <summary>The rebindable actions from <paramref name="bindings"/>, then the fixed ones (registered once).</summary>
    public static void Register(InputBindings bindings)
    {
        InputMapAdapter.Apply(bindings);
        Add(ScriptConsoleKey, Key.Quoteleft);
        Add(Labels, Key.L);
        if (!InputMap.HasAction(Pause))
        {
            Add(Pause, Key.Escape);
            InputMap.ActionAddEvent(Pause, new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Device = InputMapAdapter.AllDevices });
        }
        Add(Respawn, Key.F5);
        Add(TestHeal, Key.F9);
        Add(WeaponRack, Key.B);
        Add(SparSpawn, Key.G);
        Add(SparClear, Key.X);
        Add(SparPrevious, Key.Bracketleft);
        Add(SparNext, Key.Bracketright);
        Add(SparPassive, Key.P);
        Add(SparCalmer, Key.Minus);
        Add(SparFiercer, Key.Equal);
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
        bool Held(string action) => masked?.Contains(action) != true && Input.IsActionPressed(Name(action));
        float Strength(string action) => masked?.Contains(action) == true ? 0 : Input.GetActionStrength(Name(action));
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

    /// <summary>
    /// The action's name for Godot's input calls, kept: passing the string makes a new <see cref="StringName"/> per call,
    /// which only .NET's finalizer thread frees, and these calls run every frame and for every input event.
    /// </summary>
    public static StringName Name(string action)
    {
        if (!Names.TryGetValue(action, out var name)) Names[action] = name = action;
        return name;
    }

    /// <summary><c>e.IsActionPressed(action)</c> through the kept name (<see cref="Name"/>).</summary>
    public static bool Hits(this InputEvent e, string action) => e.IsActionPressed(Name(action));

    private static readonly Dictionary<string, StringName> Names = new();

    private static void Add(string action, params Key[] keys)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }
}
