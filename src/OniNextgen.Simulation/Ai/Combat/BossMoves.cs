using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>
/// The special attacks of the boss behaviours (ai.md §4.6): Mutant Muro's thunderbolt (MUTCOMthunderbolt_start, then the
/// idle loop that attaches w13_muro_e01 to his fist, then the stop), the super ninja's fireball (NINCOMfireball, whose
/// frame 28 starts w10_sni_e01) and teleport (NINCOMteleport_in, moved, NINCOMteleport_out, 31 ticks each as level 12's
/// cutscenes play them). The animations, particles and damage are the data's; how often and how long the data does not
/// say: <see cref="ThunderboltHold"/>, <see cref="ThunderboltRest"/>, <see cref="FireballRest"/>,
/// <see cref="TeleportRest"/> and where a teleport lands are ours. Barabas's power-up (BARABpowerup_start, BARABpowerup) heals
/// him when nothing has struck him for a while: that it heals and when are ours (R-BarabasHeal; he has no other use for it).
/// </summary>
public sealed partial class BossMoves(Random random)
{
    /// <summary>Ours: how long the thunderbolt's idle loop plays (3 loops; the data gives a bolt 15 damage but no length).</summary>
    public const int ThunderboltHold = 30;

    /// <summary>Ours: from a thunderbolt's end to the next one, and between fireballs and between teleports.</summary>
    public const int ThunderboltRest = 240, FireballRest = 180, TeleportRest = 300;

    /// <summary>Level 12's cutscenes hold each teleport animation for this many ticks.</summary>
    public const int TeleportFrames = 31;

    /// <summary>Ours: a teleport lands this far from its target, on a floor, in the target's sight, behind her if it can.</summary>
    public const float TeleportDistance = 25;

    /// <summary>How far above or below the target's feet a teleport may land.</summary>
    private const float TeleportStep = 12;

    /// <summary>
    /// R-BarabasHeal, ours: how long nothing must have struck him before he powers up, and from the end of one power-up to
    /// the next. The data has the animations and no rule for them; the numbers are for a feel test.
    /// </summary>
    public const int HealQuietTicks = 600, HealRestTicks = 600;

    /// <summary>R-BarabasHeal: how long the power-up lasts: the range BARABpowerup attaches its <c>powerup</c> particle over [D] (the loop is 124 frames).</summary>
    public const int HealHoldTicks = 468;

    private const int MaxStandTicks = 30;

    private enum Move { None, Thunderbolt, Fireball, TeleportIn, TeleportOut, Powerup }

    private Move _move;
    private int _readyAt, _teleportAt, _healAt, _moveAt, _waitingSince = -1;   // the thunderbolt or fireball, the teleport and the power-up, on clocks of their own
    private int _transitions;

    /// <summary>What it is doing, for the overlay.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>Thunderbolts, fireballs and teleports begun (for the checks).</summary>
    public int Thunderbolts { get; private set; }
    public int Fireballs { get; private set; }
    public int Teleports { get; private set; }
    public int Powerups { get; private set; }

    /// <summary>Why the last teleport did not start: blocked by its clock, the line, or having nowhere to land (the check's status line).</summary>
    public string TeleportWhy { get; private set; } = "-";

    /// <summary>Whether a special attack is under way; its intent keeps it facing the target.</summary>
    public CombatIntent? Going(Fighter self, Fighter target, int tick)
    {
        if (_move == Move.None) return null;
        var c = self.Controller;
        bool still = _move switch
        {
            // The start's transition counts; so does each of the idle's (one per loop), then the stop's.
            Move.Thunderbolt => c.HoldTicks > 0 || c.Animation.Type == T.MuroThunderbolt || c.State == AnimationState.Thunderbolt,
            Move.Fireball => c.Animation.Type == T.NinjaFireball && c.Transitions == _transitions,
            Move.TeleportIn => c.Animation.Type == T.TeleportIn && c.Transitions == _transitions,
            Move.TeleportOut => c.Animation.Type == T.TeleportOut && c.Transitions == _transitions,
            Move.Powerup => c.Animation.Type == T.Powerup && self.LastStruck < _moveAt && self.Alive,
            _ => false,
        };
        if (_move == Move.Powerup)
        {
            int held = tick - _moveAt;
            if (still && held > 0 && held % Fighter.HypoTicks == 0) self.HealPoint();
            if (still && held < c.Animation.FrameCount + HealHoldTicks && self.Health < self.MaxHealth) return Stand(self, target);
            // Done, or struck out of it: nothing in the data leaves the state Powerup, so he stands (a reaction has already taken over).
            if (c.Animation.Type == T.Powerup) c.ForceStand();
            c.Hold(0);
            _move = Move.None;
            _healAt = tick + HealRestTicks;
            return null;
        }
        if (_move == Move.TeleportIn && still && tick - _moveAt >= TeleportFrames)
        {
            // In and moved and out: it lands where the target's sight still reaches, or comes back where it stood.
            if (Landing(self, target) is { } spot) c.Teleport(spot);
            c.SetFacing(MathF.Atan2(target.Ground.X - c.Position.X, target.Ground.Y - c.Position.Z));
            if (Standing(self, T.TeleportOut) is { } outward)
            {
                c.PlayScripted(outward, TeleportFrames, 0);
                _transitions = c.Transitions;
                _move = Move.TeleportOut;
                _moveAt = tick;
                return Stand(self, target);
            }
            c.ForceStand();
            still = false;
        }
        if (still) return Stand(self, target);
        if (_move == Move.Thunderbolt) c.Hold(0);   // knocked out of it: the rest of the hold is not owed
        _move = Move.None;
        return null;
    }

    /// <summary>The thunderbolt when it is ready and the line to the target is clear; null: not now.</summary>
    public CombatIntent? Thunderbolt(CombatWorld world, Fighter self, Fighter target, int tick)
    {
        if (!Ready(world, self, target, tick, T.MuroThunderbolt, _readyAt)) return Settle(self, target, tick, _readyAt);
        if (self.Controller.TryStart(T.MuroThunderbolt) is null) return Settle(self, target, tick, _readyAt);
        // The start plays out; then only the loop plays until the hold ends, and the stop follows as a stand from its state.
        self.Controller.Hold(self.Controller.Animation.FrameCount + ThunderboltHold, T.MuroThunderbolt);
        Begin(self, Move.Thunderbolt, tick, self.Controller.Animation.FrameCount + ThunderboltHold + ThunderboltRest);
        Thunderbolts++;
        Activity = "thunderbolt";
        return Stand(self, target);
    }

    /// <summary>The fireball when it is ready and the line to the target is clear; null: not now.</summary>
    public CombatIntent? Fireball(CombatWorld world, Fighter self, Fighter target, int tick)
    {
        if (!Ready(world, self, target, tick, T.NinjaFireball, _readyAt)) return Settle(self, target, tick, _readyAt);
        if (self.Controller.TryStart(T.NinjaFireball) is null) return Settle(self, target, tick, _readyAt);
        Begin(self, Move.Fireball, tick, FireballRest);
        Fireballs++;
        Activity = "fireball";
        return Stand(self, target);
    }

    /// <summary>The teleport when it is ready and has somewhere to land; null: not now.</summary>
    public CombatIntent? Teleport(CombatWorld world, Fighter self, Fighter target, int tick)
    {
        if (!Ready(world, self, target, tick, T.TeleportIn, _teleportAt))
        {
            TeleportWhy = $"not ready: clock {tick >= _teleportAt} floor {self.Controller.OnFloor} bearing {self.BearingTo(target):F2} line {LineOfSight.Clear(world.Level, self, target)}";
            return Settle(self, target, tick, _teleportAt);
        }
        if (Landing(self, target) is null || Standing(self, T.TeleportOut) is null)
        {
            TeleportWhy = "nowhere to land";
            return null;   // no use standing for it
        }
        self.Controller.PlayScripted(Standing(self, T.TeleportIn)!, TeleportFrames + 1, -1);
        Begin(self, Move.TeleportIn, tick, 0);
        _teleportAt = tick + TeleportRest;
        Teleports++;
        Activity = "teleport";
        return Stand(self, target);
    }

    /// <summary>
    /// R-BarabasHeal (ai.md §4.6): the power-up when it is due: hurt, not defeated, with a Powerup animation in his set (Barabas
    /// alone has one [D]), nothing having struck him for <see cref="HealQuietTicks"/>; he stops what he can stop and plays it. Null: not now.
    /// </summary>
    public CombatIntent? Powerup(Fighter self, Fighter target, int tick)
    {
        var c = self.Controller;
        if (tick < _healAt || self.Health >= self.MaxHealth || self.DefeatedFired || tick - self.LastStruck < HealQuietTicks
            || Standing(self, T.Powerup) is null || !c.OnFloor || Reactions.StanceOf(c) != Stance.Standing
            || c.HoldTicks > 0 || !c.CanInterrupt || c.Animation.Attacks.Count > 0 || self.Weapon is { TriggerBusy: true })
            return null;
        if (c.State == AnimationState.Standing && c.TryStart(T.Powerup) is not null)
        {
            c.Hold(HealHoldTicks + c.Animation.FrameCount + 1, T.Powerup);
            Begin(self, Move.Powerup, tick, 0);
            Powerups++;
            Activity = "powerup";
            return Stand(self, target);
        }
        return Settle(self, target, tick, _healAt);
    }

    private void Begin(Fighter self, Move move, int tick, int rest)
    {
        _move = move;
        _moveAt = tick;
        if (rest > 0) _readyAt = tick + rest;
        _waitingSince = -1;
        _transitions = self.Controller.Transitions;
    }

    /// <summary>Ready by its clock, on the floor with the animation in its set, its target in clear view.</summary>
    private bool Ready(CombatWorld world, Fighter self, Fighter target, int tick, T type, int readyAt) =>
        tick >= readyAt && self.Controller.OnFloor && Standing(self, type) is not null && self.BearingTo(target) <= Weapon.MaxAimTurn
        && LineOfSight.Clear(world.Level, self, target);

    /// <summary>
    /// Ready but moving or mid-animation, it stops and turns for a moment before the cast (not while the clock still runs
    /// or the way is blocked: then the melee body takes the tick and brings it closer).
    /// </summary>
    private CombatIntent? Settle(Fighter self, Fighter target, int tick, int readyAt)
    {
        if (tick < readyAt || !self.Controller.OnFloor)
        {
            _waitingSince = -1;
            return null;
        }
        if (_waitingSince < 0) _waitingSince = tick;
        if (tick - _waitingSince >= MaxStandTicks) return null;
        Activity = "turn";
        return Stand(self, target);
    }

    private static CombatIntent Stand(Fighter self, Fighter target)
    {
        var to = target.Ground - self.Ground;
        return new CombatIntent(new MovementIntent(Vector2.Zero, Face: to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : null), Target: target);
    }

    private static MoveAnimation? Standing(Fighter self, T type)
    {
        var candidates = self.Moves.Candidates(AnimationState.Standing, type, AnimationVarient.Combat);
        return candidates.Count > 0 ? candidates[0].Animation : null;
    }

    /// <summary>
    /// Ours (the data has no landing rule): <see cref="TeleportDistance"/> from the target, tried behind her, then to
    /// either side in a random order, then in front: a spot with a floor near her height where the body fits and from
    /// where the line to her is clear. Null: nowhere.
    /// </summary>
    private Vector3? Landing(Fighter self, Fighter target)
    {
        var level = self.World.Level;
        var back = -target.Forward;
        var side = new Vector2(-back.Y, back.X);
        if (random.Next(2) == 0) side = -side;
        foreach (var direction in new[] { back, side, -side, -back })
        {
            var spot = target.Position + new Vector3(direction.X, 0, direction.Y) * TeleportDistance;
            if (level.FindFloor(spot, TeleportStep, TeleportStep) is not { } y) continue;
            spot.Y = y;
            var pelvis = spot + (LineOfSight.Pelvis(self) - self.Position);
            if (level.Fits(spot, self.Controller.Shape) && level.Cast(pelvis, LineOfSight.Pelvis(target)) is null) return spot;
        }
        return null;
    }

    public void Hash(StateHasher h)
    {
        h.Add((int)_move);
        h.Add(_readyAt);
        h.Add(_teleportAt);
        h.Add(_healAt);
        h.Add(_moveAt);
        h.Add(_waitingSince);
        h.Add(Thunderbolts);
        h.Add(Fireballs);
        h.Add(Teleports);
        h.Add(Powerups);
    }
}
