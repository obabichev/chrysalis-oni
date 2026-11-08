using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>A projectile or firing spread that would hit the AI (ai.md §4.3).</summary>
public readonly record struct FireThreat(Fighter Shooter, Vector3 From, Vector3 Direction, bool Projectile, int Key);

/// <summary>
/// Dodging fire (ai.md §4.3, R-Dodge; ruling "Dodging fire"): a hostile projectile (a particle class with an
/// AIDodgeRadius) whose straight path over the next <see cref="LookaheadTicks"/> passes within its dodge radius +
/// <see cref="BodyRadius"/> of the AI's pelvis, or a hostile weapon firing with the AI inside its spread (along the
/// barrel within SpreadLength, across within SpreadWidth/2 + along × SpreadSkew + <see cref="BodyRadius"/>), is a
/// threat, shots at most <see cref="SpreadMemoryTicks"/> apart being one threat; once a threat has lasted the class's DodgeReactFrames × DodgeTimeScale it dodges once for it: RunAwayDodge
/// rolls (crouch + side) or, without the roll, runs sideways for <see cref="RunTicks"/>, away from the line first, never
/// onto ground <see cref="IMeleeGround"/> refuses; ShootDodge with a usable gun turns on the shooter for
/// <see cref="ShootBackTicks"/> (<see cref="ShootBackAt"/>), else dodges as RunAwayDodge. Hand to hand only with
/// EnableMeleeFireDodge. DodgeWeightScale is read but not applied (no evidence how).
/// </summary>
public sealed partial class FireDodge(OnccAi ai, Random random)
{
    public const int LookaheadTicks = 30, RunTicks = 30, RollPressTicks = 10, ShootBackTicks = 90;
    public const float BodyRadius = 3, RollProbe = 15;

    /// <summary>A roll travels about this far sideways (measured, real classes: 29–30 units): without that much ground it runs instead.</summary>
    public const float RollTravel = 30;

    /// <summary>Ours: shots of one shooter at most this far apart (ticks) are one spread threat.</summary>
    public const int SpreadMemoryTicks = 30;

    private readonly HashSet<int> _alerted = new();
    private int _threatKey = int.MinValue, _threatSince = -1, _threatLast = -1, _dodgedKey = int.MinValue, _until = -1, _side;
    private bool _roll, _shootBack;
    private Fighter? _shooter;
    private Vector2 _direction;

    public int Dodges { get; private set; }
    public string Activity { get; private set; } = "";
    public int ReactTicks => Math.Max(0, (int)MathF.Round(ai.DodgeReactFrames * ai.DodgeTimeScale));

    /// <summary>Starts a shoot-back at <paramref name="shooter"/> (a ShootDodge reaction; for the tests directly).</summary>
    internal void StartShootBack(Fighter shooter, int tick) =>
        (_shooter, _until, _roll, _direction, _shootBack) = (shooter, tick + ShootBackTicks, false, Vector2.Zero, true);

    public Fighter? ShootBackAt(int tick) => _shootBack && tick < _until ? _shooter : null;

    public static FireThreat? Threat(CombatWorld world, Fighter self, Func<Fighter, bool> hostile)
    {
        var body = LineOfSight.Pelvis(self);
        FireThreat? best = null;
        float bestDistance = float.MaxValue;
        foreach (var p in world.Particles.WithAiRadius)
        {
            // The shooter, not the damage owner (w11's shots have none); a particle at rest has no line to step out of.
            if (!p.Alive || p.Class.Data.AIDodgeRadius <= 0 || (p.Shooter ?? p.Owner) is not { } owner || owner == self || !hostile(owner)
                || new Vector2(p.Velocity.X, p.Velocity.Z).LengthSquared() < 1e-6f) continue;
            var to = p.Position + p.Velocity * LookaheadTicks;
            if (Closest(p.Position, to, body) > p.Class.Data.AIDodgeRadius + BodyRadius) continue;
            float d = Vector3.Distance(p.Position, body);
            if (d < bestDistance) (best, bestDistance) = (new FireThreat(owner, p.Position, Vector3.Normalize(p.Velocity), true, p.Id), d);
        }
        if (best is not null) return best;
        foreach (var f in world.Fighters)
        {
            // The weapon first: most fighters are not firing, and this runs for every AI every tick.
            if (f == self || !f.Alive || f.Weapon is not { } w || w.Phase is not (WeaponPhase.Firing or WeaponPhase.Warmup or WeaponPhase.Cooldown)
                || !hostile(f) || f.Barrel() is not { } barrel) continue;
            var mode = w.Class.Data.FiringModes[0];
            var rel = body - barrel.Origin;
            float along = Vector3.Dot(rel, barrel.Direction);
            if (along < 0 || along > mode.SpreadLength) continue;
            float across = (rel - barrel.Direction * along).Length();
            if (across > mode.SpreadWidth / 2 + along * mode.SpreadSkew + BodyRadius) continue;
            if (along < bestDistance) (best, bestDistance) = (new FireThreat(f, barrel.Origin, barrel.Direction, false, -1 - f.Id), along);
        }
        return best;
    }

    public CombatIntent? Think(CombatWorld world, Fighter self, Func<Fighter, bool> hostile, bool handToHand, bool usableGun,
        IMeleeGround ground, int tick)
    {
        bool runAway = (ai.Flags & OnccAiFlags.RunAwayDodge) != 0, shootDodge = (ai.Flags & OnccAiFlags.ShootDodge) != 0;
        if (!runAway && !shootDodge || handToHand && (ai.Flags & OnccAiFlags.EnableMeleeFireDodge) == 0) return null;
        if (tick < _until && _direction != Vector2.Zero) return Carry(self, tick);
        if (Threat(world, self, hostile) is not { } threat)
        {
            // Between a shooter's shots the spread is still the same threat (a projectile's end is the threat's).
            if (_threatKey is < 0 and not int.MinValue && tick - _threatLast <= SpreadMemoryTicks) return null;
            _threatKey = _dodgedKey = int.MinValue;
            _threatSince = -1;
            return null;
        }
        _threatLast = tick;
        if (threat.Key != _threatKey) (_threatKey, _threatSince) = (threat.Key, tick);
        if (tick - _threatSince < ReactTicks || _dodgedKey == threat.Key) return null;
        _dodgedKey = threat.Key;
        _shooter = threat.Shooter;
        if (shootDodge && usableGun)
        {
            Dodges++;
            (_until, _roll, _direction, _shootBack) = (tick + ShootBackTicks, false, Vector2.Zero, true);
            Activity = "shoot back";
            return null;
        }
        // Away from the line first: the side of the AI off the threat's line, then the other.
        var line = new Vector2(threat.Direction.X, threat.Direction.Z);
        var off = new Vector2(self.Position.X - threat.From.X, self.Position.Z - threat.From.Z);
        float cross = line.X * off.Y - line.Y * off.X;
        int first = cross > 0 ? 1 : cross < 0 ? -1 : random.Next(2) * 2 - 1;
        if (line.LengthSquared() < 1e-6f) return null;   // straight up or down: no side to it
        // As far as it would really go: already at a run it covers its speed × the run on top.
        float probe = MathF.Max(RollProbe, self.Controller.Velocity.Length() * RunTicks);
        foreach (int side in new[] { first, -first })
        {
            var dir = Vector2.Normalize(new Vector2(-line.Y, line.X) * side);
            var to = self.Position + new Vector3(dir.X, 0, dir.Y) * probe;
            if (!ground.Walkable(self, self.Position, to)) continue;
            bool canRoll = self.Moves.Candidates(self.Controller.State, side > 0 ? T.CrouchLeft : T.CrouchRight, self.Controller.Varient).Count > 0
                           && ground.Walkable(self, self.Position, self.Position + new Vector3(dir.X, 0, dir.Y) * RollTravel);
            Dodges++;
            (_until, _roll, _direction, _side, _shootBack) = (tick + (canRoll ? RollPressTicks : RunTicks), canRoll, dir, side, false);
            Activity = $"dodge {(side > 0 ? "left" : "right")}";
            return Carry(self, tick);
        }
        return null;
    }

    private CombatIntent Carry(Fighter self, int tick)
    {
        if (_roll && self.Controller.Animation.Type is T.CrouchLeft or T.CrouchRight) _until = tick;   // the roll started: let it play
        return new CombatIntent(new MovementIntent(_direction, Crouch: _roll), Target: _shooter);
    }

    /// <summary>A revive, or a new order (<c>ai2_dopath</c>, <c>ai2_followme</c>): no dodge or shoot-back in progress, and it may dodge the same shooter again.</summary>
    public void Reset()
    {
        _threatKey = _dodgedKey = int.MinValue;
        _threatSince = _threatLast = _until = -1;
        _shootBack = _roll = false;
        _shooter = null;
        _direction = Vector2.Zero;
    }

    public IReadOnlyList<Particle> NewAlerts(CombatWorld world, Fighter self, Func<Fighter, bool> perceives)
    {
        var body = LineOfSight.Pelvis(self);
        List<Particle>? found = null;
        foreach (var p in world.Particles.WithAiRadius)
        {
            if (!p.Alive || p.Class.Data.AIAlertRadius <= 0 || (p.Shooter ?? p.Owner) is not { } owner || owner == self || !perceives(owner)) continue;
            if (Vector3.Distance(p.Position, body) <= p.Class.Data.AIAlertRadius && _alerted.Add(p.Id)) (found ??= new List<Particle>()).Add(p);
        }
        if (_alerted.Count > 256) _alerted.IntersectWith(world.Particles.WithAiRadius.Where(p => p.Alive).Select(p => p.Id));
        return found ?? (IReadOnlyList<Particle>)Array.Empty<Particle>();
    }

    private static float Closest(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a;
        float t = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector3.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector3.Distance(a + ab * t, p);
    }

    public void Hash(StateHasher h)
    {
        h.Add(_threatKey);
        h.Add(_threatSince);
        h.Add(_threatLast);
        h.Add(_dodgedKey);
        h.Add(_until);
        h.Add(_side | (_roll ? 4 : 0) | (_shootBack ? 8 : 0));
        h.Add(_direction.X);
        h.Add(_direction.Y);
        h.Add(_shooter?.Id ?? -1);
        h.Add(Dodges);
        foreach (int id in _alerted.Order()) h.Add(id);
    }
}
