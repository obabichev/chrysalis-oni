using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of the player's controls: forward/right (−1..1, W/S and D/A), the camera yaw (Godot's convention, see
/// <see cref="MovementIntent.FromCamera"/>) and the held buttons (left mouse = punch, right mouse = kick).
/// </summary>
public readonly record struct PlayerInput(float Forward, float Right, float CameraYaw, bool Walk = false, bool Sprint = false,
    bool Jump = false, bool Crouch = false, bool Punch = false, bool Kick = false)
{
    /// <summary>The same controls with punch and kick released (a click on a free mouse, e.g. over the F10 panel, does not attack).</summary>
    public PlayerInput WithoutAttacks() => this with { Punch = false, Kick = false };
}

/// <summary>
/// The player's brain (spec §3.2, §8): turns the controls into a combat intent. There is no target lock: directions are
/// always relative to the camera. Outside a fight she turns toward where she moves (milestone 3). In the combat stance
/// she faces where the camera looks, as Oni's mouse turned her, so W/S/A/D are her forward, back and sides and Oni's
/// direction attacks, combos and throws work as designed. The stance starts with a punch or kick press and lasts as long
/// as her combat mode (the class's fight-mode timer, renewed by every press and every hit dealt or taken).
/// </summary>
public sealed class PlayerBrain : IBrain
{
    private int _stanceUntil = int.MinValue;

    /// <summary>The controls of the next tick (the host sets them before each world step).</summary>
    public PlayerInput Input { get; set; }

    /// <summary>Whether the last tick was in the combat stance.</summary>
    public bool InStance { get; private set; }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        var i = Input;
        if (i.Punch || i.Kick) _stanceUntil = world.Tick + self.Stats.FightModeTicks;
        InStance = self.Alive && (self.InCombat || world.Tick < _stanceUntil);
        var direction = MovementIntent.FromCamera(i.Forward, i.Right, i.CameraYaw);
        Vector2? face = InStance ? MovementIntent.FromCamera(1, 0, i.CameraYaw) : null;
        return new CombatIntent(new MovementIntent(direction, i.Walk, i.Sprint, i.Jump, i.Crouch, face), i.Punch, i.Kick);
    }

    /// <summary>Leaves the combat stance at once (respawn).</summary>
    public void Reset()
    {
        _stanceUntil = int.MinValue;
        InStance = false;
    }
}
