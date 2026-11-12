using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>The camera's centre ray (Oni units, world space): where the player aims (R-AimPoint).</summary>
public readonly record struct AimRay(Vector3 Origin, Vector3 Direction);

/// <summary>
/// One tick of the player's controls (spec §7.2): forward/right (−1..1, W/S and D/A), the camera yaw (Godot's
/// convention, see <see cref="MovementIntent.FromCamera"/>) and the held buttons: punch (F), kick (right mouse), fire
/// (left mouse: fires a drawn weapon, punches otherwise), fire2 (middle mouse), reload (R), swap (Q: pick up, holster,
/// draw), drop (E); the camera's centre ray; use (Ctrl: consoles, talk, manual doors) and hypo (Tab). Films (R-FILM-INPUT)
/// also set <see cref="FaceCamera"/> (face <see cref="CameraYaw"/>'s heading always, as Oni's mouse turned her),
/// <see cref="Block"/> (the block key: guard) and <see cref="LookMode"/> (held while the film turns the aim, not the
/// body; the film player applies it). <see cref="MouseTurn"/> (R-MouseTurn, set by <see cref="InputLock"/> while the
/// scripts lock the movement keys): mouse look turns her where she stands, with the standing turns, as in Oni.
/// </summary>
public readonly record struct PlayerInput(float Forward, float Right, float CameraYaw, bool Walk = false, bool Sprint = false,
    bool Jump = false, bool Crouch = false, bool Punch = false, bool Kick = false, bool Fire = false, bool AltFire = false,
    bool Reload = false, bool Swap = false, bool DropWeapon = false, AimRay? Aim = null, bool Use = false, bool Hypo = false,
    bool FaceCamera = false, bool Block = false, bool LookMode = false, bool MouseTurn = false)
{
    /// <summary>The same controls with punch, kick and both triggers released (a click on a free mouse, e.g. over the F10 panel, does nothing).</summary>
    public PlayerInput WithoutAttacks() => this with { Punch = false, Kick = false, Fire = false, AltFire = false };
}

/// <summary>
/// The player's brain (spec §3.2, §8, §7.2): turns the controls into a combat intent. There is no target lock:
/// directions are always relative to the camera. Outside a fight she turns toward where she moves (milestone 3). In the
/// combat stance she faces where the camera looks, as Oni's mouse turned her, so W/S/A/D are her forward, back and
/// sides and Oni's direction attacks, combos and throws work as designed. The stance starts with a punch or kick press
/// and lasts as long as her combat mode (the class's fight-mode timer, renewed by every press and every hit dealt or
/// taken), and for as long as a weapon is drawn. Left mouse fires a drawn weapon and punches otherwise; F always
/// punches (R-ArmedMelee); the weapon aims where the camera's centre ray first meets the level or a character (R-AimPoint).
/// Q (swap) picks up the item in reach, else holsters or draws the weapon; E drops it (R-Pickup, R-Holster, R-Drop).
/// Her <see cref="SemiAutomatic"/> weapons fire once per press (R-SemiAuto). <see cref="FightMovement"/>: in the unarmed
/// stance she moves as outside it, facing the camera heading again when she stands and for every attack.
/// </summary>
public sealed partial class PlayerBrain : IBrain
{
    private int _stanceUntil = int.MinValue;
    private bool _swapHeld, _fireHeld, _fireBuffered;
    private int _fireBlocked;

    /// <summary><see cref="FightMovement.Enabled"/>, for this brain (the tests compare both).</summary>
    public bool MoveFreelyInFight { get; set; } = FightMovement.Enabled;

    /// <summary>
    /// R-DiagonalRun (<see cref="MoveDirections.DiagonalFacing"/>): facing the camera, a diagonal move turns her body
    /// toward it. Off for films (their recorded keys play as recorded).
    /// </summary>
    public bool DiagonalRun { get; set; } = true;

    /// <summary>The controls of the next tick (the host sets them before each world step).</summary>
    public PlayerInput Input { get; set; }

    /// <summary>Whether the last tick was in the combat stance.</summary>
    public bool InStance { get; private set; }

    /// <summary>The character the aim ray was on last tick (the crosshair's Locked look), or null.</summary>
    public Fighter? AimTarget { get; private set; }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        var i = Input;
        bool armed = self.Armed;
        bool punch = i.Punch || !armed && i.Fire;
        bool fire = armed && i.Fire;
        bool firePressed = i.Fire && !_fireHeld;
        _fireHeld = i.Fire;
        if (armed && self.Weapon is { } held && SemiAutomatic.Applies(held.Class))
        {
            // R-SemiAuto: a press is one tick of trigger. One made while the last shot is under way waits for it as
            // long as that takes; one she cannot use (draw, pickup, stun, melee, reload) waits at most the input buffer.
            if (firePressed)
            {
                _fireBuffered = true;
                _fireBlocked = 0;
            }
            fire = false;
            if (_fireBuffered && !held.TriggerBusy)
            {
                if (self.CanPullTrigger)
                {
                    fire = true;
                    _fireBuffered = false;
                }
                else if (++_fireBlocked > self.Controller.Settings.InputBufferTicks) _fireBuffered = false;
            }
        }
        else _fireBuffered = false;
        if (punch || i.Kick) _stanceUntil = world.Tick + self.Stats.FightModeTicks;
        InStance = self.Alive && (self.InCombat || world.Tick < _stanceUntil || armed);
        Vector3? aimPoint = null;
        AimTarget = null;
        if (i.Aim is { } ray) (aimPoint, AimTarget) = world.Aim(ray, self);
        bool swap = i.Swap && !_swapHeld;
        _swapHeld = i.Swap;
        bool pickUp = swap && Pickups.Nearest(world, self) is not null;
        bool holster = swap && !pickUp && self.Weapon is not null;
        var direction = MovementIntent.FromCamera(i.Forward, i.Right, i.CameraYaw);
        Vector2? face = InStance || i.FaceCamera || i.MouseTurn ? MovementIntent.FromCamera(1, 0, i.CameraYaw) : null;
        // A drawn weapon keeps aiming along the camera, and films and locked keys turn her themselves.
        bool freeMove = MoveFreelyInFight && InStance && !armed && !i.FaceCamera && !i.MouseTurn;
        // R-DiagonalRun: only where she is held to the camera (free movement already runs her any way); the trigger held
        // or a shot under way keeps her body on the camera so the shot leaves toward the screen centre.
        bool firing = armed && (i.Fire || i.AltFire || _fireBuffered || self.Weapon is { TriggerBusy: true });
        var diagonal = !DiagonalRun || face is null || freeMove || i.MouseTurn ? DiagonalMode.Off
            : firing ? DiagonalMode.Hold : DiagonalMode.Run;
        return new CombatIntent(new MovementIntent(direction, i.Walk, i.Sprint, i.Jump, i.Crouch, face, i.MouseTurn, freeMove,
                Diagonal: diagonal), punch, i.Kick,
            Guard: i.Block, Fire: fire, AltFire: armed && i.AltFire, Reload: i.Reload, PickUp: pickUp, Holster: holster,
            Drop: i.DropWeapon, AimPoint: aimPoint, Use: i.Use, Hypo: i.Hypo);
    }

    /// <summary>Leaves the combat stance at once (respawn).</summary>
    public void Reset()
    {
        _stanceUntil = int.MinValue;
        _fireHeld = _fireBuffered = false;
        InStance = false;
        AimTarget = null;
    }
}

/// <summary>
/// R-SemiAuto (remaster): weapon classes the player fires once per press, though their data says Automatic (hold to
/// repeat). Original: w1_tap is Automatic (5 shots/s held); remaster: the player's w1 fires one shot per press, a press
/// during the shot delay firing as soon as it ends, a press she cannot use yet (<see cref="Fighter.CanPullTrigger"/>)
/// waiting at most the input buffer (ControllerSettings.InputBufferTicks). Other holders (AI) and other classes keep
/// the data's behaviour.
/// </summary>
public static class SemiAutomatic
{
    /// <summary>The class names (ONWC names) the player's brain fires semi-automatically.</summary>
    public static readonly IReadOnlySet<string> Classes = new HashSet<string>(StringComparer.Ordinal) { "w1_tap" };

    public static bool Applies(WeaponClass weaponClass) => Classes.Contains(weaponClass.Name);
}
