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

/// <summary>Soft-lock tuning (spec §1, §3.2), in Oni units, degrees and ticks.</summary>
public sealed record LockSettings
{
    public bool Enabled { get; init; } = true;

    /// <summary>Combat range: an opponent this close (horizontally) can be locked (the farthest running attacks reach about 35).</summary>
    public float Range { get; init; } = 40f;

    /// <summary>A new target must be within this many degrees of her facing ("in front of her").</summary>
    public float ConeDegrees { get; init; } = 60f;

    /// <summary>A locked target is kept up to this multiple of the range…</summary>
    public float KeepRangeFactor { get; init; } = 1.25f;

    /// <summary>…and for this many ticks after it left it (the lock is kept for a short time once chosen).</summary>
    public int KeepTicks { get; init; } = 30;

    /// <summary>Targets more than this far above or below her feet are ignored (another floor).</summary>
    public float MaxHeightDifference { get; init; } = 20f;
}

/// <summary>
/// The player's brain (spec §3.2): turns the controls into a combat intent. Without a target, directions are relative to
/// the camera (milestone 3). With the soft lock, the nearest living opponent in combat range and in front of her becomes
/// the target: she faces it, and W/A/S/D go toward it, around it and away from it, so Oni's direction attacks and throws
/// work as designed.
/// </summary>
public sealed class PlayerBrain(LockSettings? settings = null) : IBrain
{
    private int _outOfRangeTicks;

    public LockSettings Settings { get; set; } = settings ?? new LockSettings();

    /// <summary>The controls of the next tick (the host sets them before each world step).</summary>
    public PlayerInput Input { get; set; }

    /// <summary>The current soft-lock target, if any.</summary>
    public Fighter? LockTarget { get; private set; }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        LockTarget = Settings.Enabled ? ChooseTarget(world, self) : null;
        var i = Input;
        var direction = LockTarget is { } target
            ? MovementIntent.FromHeading(i.Forward, i.Right, self.Toward(target))
            : MovementIntent.FromCamera(i.Forward, i.Right, i.CameraYaw);
        return new CombatIntent(new MovementIntent(direction, i.Walk, i.Sprint, i.Jump, i.Crouch), i.Punch, i.Kick, LockTarget);
    }

    private Fighter? ChooseTarget(CombatWorld world, Fighter self)
    {
        if (LockTarget is { } kept && Lockable(world, self, kept))
        {
            float distance = Vector2.Distance(self.Ground, kept.Ground);
            _outOfRangeTicks = distance <= Settings.Range ? 0 : _outOfRangeTicks + 1;
            if (distance <= Settings.Range * Settings.KeepRangeFactor && _outOfRangeTicks <= Settings.KeepTicks) return kept;
        }
        _outOfRangeTicks = 0;
        Fighter? best = null;
        float bestDistance = float.MaxValue;
        foreach (var other in world.Fighters)
        {
            if (!Lockable(world, self, other)) continue;
            float distance = Vector2.Distance(self.Ground, other.Ground);
            if (distance > Settings.Range || distance >= bestDistance) continue;
            if (self.BearingTo(other) * 180f / MathF.PI > Settings.ConeDegrees) continue;
            best = other;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>A living opponent still in the world (a cleared partner drops out at once), on about the same floor.</summary>
    private bool Lockable(CombatWorld world, Fighter self, Fighter other) =>
        other != self && other.Alive && other.Team != self.Team && world.Fighters.Contains(other)
        && MathF.Abs(other.Position.Y - self.Position.Y) <= Settings.MaxHeightDifference;
}
