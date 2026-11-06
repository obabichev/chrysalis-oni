using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>The gun body's settings: the difficulty column whose weapon-inaccuracy factor scales its aim (ai.md §4.5).</summary>
public sealed record GunSettings(DifficultyFactors Difficulty)
{
    public static readonly GunSettings Normal = new(DifficultyFactors.Normal);
}

/// <summary>When the gun body uses a weapon's second firing mode (Barabas's cannon, ai.md §4.6): only ever from that mode's minimum distance out.</summary>
public enum GunSecondary { Never, Alternate, Always }

/// <summary>
/// One AI's gun body (weapons.md §7 R-AIWeapon, moved unchanged from the sparring brain in 5b-4; ai.md §4.1): with a
/// drawn weapon it keeps the weapon's shooting band (closes in beyond its maximum, sprinting 60 units further out; backs
/// away inside half its minimum, or fights hand to hand there when one of its standing attacks reaches), aims at the
/// opponent's chest where it will be when the shot arrives, misses by its class's skill (BestAimingAngle + a shot-group
/// error that shrinks by ShotGroupDecay per pull, plus the fire spread's width), pulls in bursts of 1–3 for automatic
/// weapons with a short shot delay and waits Min–MaxShotDelay between pulls, reloads when empty with a spare, and leaves
/// the opponent to the melee body for a switcher weapon's fight timer. Unarmed next to a gun it picks it up. Its draws
/// come from the generator its owner gives it (a sparring brain's own, so the 4b numbers stay).
/// </summary>
public sealed partial class GunAi
{
    /// <summary>Automatic weapons whose shot delay is at most this (w1, w2, w4) fire bursts of 1 to <see cref="MaxBurst"/> shots per pull.</summary>
    public const int BurstShotDelay = 15;

    public const int MaxBurst = 3;

    /// <summary>
    /// Ours (ruling "tooClose uses contact distance"): beyond body contact (the two capsule radii, 7 units for 3.5 + 3.5), how
    /// near still counts as too close to shoot: a landed jab leaves them at most 0.7 farther by the next check (measured).
    /// </summary>
    public const float ContactMargin = 1;

    /// <summary>A FiringCharge stops this far from its target, drawn per charge (ruling "Behaviours of the bands").</summary>
    public const float ChargeMin = 20, ChargeMax = 80;

    /// <summary>The first moves of the sparring plans: their reach is what "one of its standing attacks reaches" means.</summary>
    private static readonly T[] FirstMoves = { T.Punch, T.Kick, T.PunchForward, T.KickForward, T.KickLow };

    private static readonly Dictionary<MovementSet, float> Reach = new();

    private readonly Random _random;
    private int _nextPull, _burstShots, _burstFired, _switchUntil;
    private bool _firing, _reloadPressed, _pickUpPressed, _secondaryNext;
    private int _pullMode;
    private float _error;
    private Fighter? _groupTarget;

    public GunAi(GunSettings settings, Random random)
    {
        Settings = settings;
        _random = random;
    }

    public GunSettings Settings { get; }

    /// <summary>What it is doing, for the overlay: <c>aim</c>, <c>fire</c>, <c>reload</c>, <c>keep distance</c>, <c>close in</c>, <c>get gun</c>.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>The line-of-fire gate (null: none, 4b's sparring behaviour): asked with the pull's aim point before every pull and held shot.</summary>
    public Func<CombatWorld, Fighter, Fighter, Vector3, bool>? LineOfFire { get; set; }

    /// <summary>The world <see cref="LineOfFire"/> asks (set by the owner with the gate).</summary>
    public CombatWorld? World { get; set; }

    /// <summary>The next pull is the startled wild shot (ai.md §4.1; set by the owner, cleared by that pull).</summary>
    public bool WildShotDue { get; set; }

    /// <summary>Whether its pulls use the weapon's second firing mode (set by the owner; a weapon without one never does).</summary>
    public GunSecondary Secondary { get; set; }

    /// <summary>Pulls of the second firing mode so far.</summary>
    public int SecondaryPulls { get; private set; }

    /// <summary>Trigger pulls so far; ticks a pull waited on the line of fire.</summary>
    public int Pulls { get; private set; }
    public int Blocked { get; private set; }

    /// <summary>The tick its line of fire last held a pull (−1: never).</summary>
    public int BlockedAt { get; private set; } = -1;

    /// <summary>
    /// The wild shot (ai.md §4.1, weapons.md §6.2): <paramref name="aim"/> moved across the line of fire, left or right by
    /// one draw, by min(StartleMissAngle × distance, StartleMissDistance) units (distance: the shooter's ground distance to it).
    /// </summary>
    public static Vector3 WildPoint(Fighter self, Vector3 aim, OnccTargeting targeting, Random random)
    {
        var from = self.Grip().Translation;
        var line = aim - from;
        float range = line.Length();
        if (range < 1e-4f) return aim;
        var side = Vector3.Cross(Vector3.UnitY, line / range);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitX;
        // "× distance": the ground distance from the shooter to the aim point (not from its hand).
        float distance = Vector2.Distance(self.Ground, new Vector2(aim.X, aim.Z));
        float miss = MathF.Min(targeting.StartleMissAngle * distance, targeting.StartleMissDistance);
        return aim + side * (random.Next(2) == 0 ? -miss : miss);
    }

    /// <summary>A switcher weapon's fight timer runs: the opponent is the melee body's.</summary>
    public bool Switching(int tick) => tick < _switchUntil;

    /// <summary>Where the current charge stops (units from the target).</summary>
    public float ChargeStop { get; internal set; } = ChargeMax;

    /// <summary>The target of the current shot group (−1: none).</summary>
    public int GroupTargetId => _groupTarget?.Id ?? -1;

    /// <summary>A new charge (ruling "Behaviours of the bands"): its stop drawn uniformly from [20, 80], at least half the weapon's MinShootingDistance.</summary>
    public float BeginCharge(Fighter self)
    {
        float near = self.Weapon is { } w ? w.Class.Data.FiringModes[0].MinShootingDistance / 2 : 0;
        ChargeStop = MathF.Max(ChargeMin + (float)_random.NextDouble() * (ChargeMax - ChargeMin), near);
        return ChargeStop;
    }

    /// <summary>Stare (and None): it faces the target, weapon aimed at its predicted chest, and never pulls.</summary>
    public CombatIntent Stare(Fighter self, Fighter target)
    {
        EndGroup();
        Activity = "stare";
        var point = self.Weapon is { } w ? Predicted(self, target, w) : LineOfSight.Pelvis(target);
        return new CombatIntent(MovementIntent.None, Target: target, AimPoint: point);
    }

    /// <summary>
    /// Whether one of the standing attacks of <paramref name="self"/>'s class reaches <paramref name="distance"/>: the
    /// largest max reach of Punch, Kick, PunchForward, KickForward and KickLow from standing (combat varient) +
    /// <see cref="SparringBrain.TargetRadius"/>, as the sparring plans judged it.
    /// </summary>
    public static bool InAttackReach(Fighter self, float distance)
    {
        float reach;
        lock (Reach)
        {
            if (!Reach.TryGetValue(self.Moves, out reach))
            {
                reach = 0;
                foreach (var type in FirstMoves)
                {
                    var c = self.Moves.Candidates(S.Standing, type, AnimationVarient.Combat);
                    if (c.Count > 0) reach = MathF.Max(reach, c[0].Animation.MaxReach + SparringBrain.TargetRadius);
                }
                Reach[self.Moves] = reach;
            }
        }
        return reach > 0 && distance <= reach;
    }

    /// <summary>How far ahead a straight step of the gun body must be walkable (units).</summary>
    public const float StepProbe = 10;

    /// <summary>The gun body's own steps (keeping or closing its distance) go straight: not off a ledge or into a wall.</summary>
    public static CombatIntent OnGround(Fighter self, CombatIntent intent, IMeleeGround ground)
    {
        if (!intent.Move.Moving) return intent;
        var step = intent.Move.Direction * StepProbe;
        return ground.Walkable(self, self.Position, self.Position + new Vector3(step.X, 0, step.Y)) ? intent : intent with { Move = MovementIntent.None };
    }

    /// <summary>
    /// Too close to shoot, when the melee switch is asked (ruling "tooClose uses contact distance"): inside the weapon's
    /// minimum distance (the original's whole rule [L]), or at body contact. Our 3.5-unit capsules keep bodies 7 apart, so
    /// with the literal rule an AI with a 6-unit minimum could never be punched into melee.
    /// </summary>
    public static bool TooClose(Fighter self, Fighter target, float distance)
    {
        float near = self.Weapon is { } w ? w.Class.Data.FiringModes[0].MinShootingDistance / 2 : 0;
        return distance < MathF.Max(near, self.Controller.Shape.Radius + target.Controller.Shape.Radius + ContactMargin);
    }

    /// <summary>
    /// R-AIWeapon with a drawn weapon (firing mode 0, the class's skill for it). Null: fight hand to hand this tick
    /// (the switcher's fight timer runs, the weapon is empty without a spare, or the opponent is inside the minimum
    /// distance within one of its attacks' reach).
    /// </summary>
    public CombatIntent? Hold(Fighter self, Fighter target, int tick) => Gun(self, target, tick, keepDistance: true);

    /// <summary>
    /// <see cref="Hold"/> without the distance keeping (FiringCharge's running fire: its body moves it): aims, pulls,
    /// reloads; null where <see cref="Hold"/> would fight hand to hand for the switcher or an empty gun.
    /// </summary>
    public CombatIntent? Fire(Fighter self, Fighter target, int tick) => Gun(self, target, tick, keepDistance: false);

    private CombatIntent? Gun(Fighter self, Fighter target, int tick, bool keepDistance)
    {
        float distance = Vector2.Distance(self.Ground, target.Ground);
        var weapon = self.Weapon!;
        var data = weapon.Class.Data;
        if (!_firing && weapon.Phase == WeaponPhase.Ready) _pullMode = ModeFor(data, distance);   // a beam still warming up keeps its aim
        var mode = data.FiringModes[_pullMode];
        var skill = self.Setup.Shooter.SkillFor(mode);
        self.Inaccuracy = skill.ShootingInaccuracyMultiplier;
        // Stun/KnockdownSwitcher: on a stunned or knocked-down opponent it fights hand to hand for the fight timer.
        if (tick >= _switchUntil && mode.FightTimer > 0 && Switches(data.Flags, target)) _switchUntil = tick + (int)mode.FightTimer;
        if (tick < _switchUntil) return null;
        var aim = new CombatIntent(MovementIntent.None, Target: target, AimPoint: Predicted(self, target, weapon, _pullMode));
        if (self.Reloading)
        {
            Activity = "reload";
            EndGroup();
            return aim;
        }
        if (weapon.Empty)
        {
            if (!weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells))) return null;
            Activity = "reload";
            EndGroup();
            _reloadPressed = !_reloadPressed;   // a press, then a release, until the reload begins
            return aim with { Reload = _reloadPressed };
        }
        float near = mode.MinShootingDistance / 2;
        float far = mode.MaxShootingDistance > 0 ? mode.MaxShootingDistance : float.PositiveInfinity;
        if (!keepDistance) return Pull(self, target, weapon, skill, mode, aim, tick);
        if (distance < near)
        {
            if (InAttackReach(self, distance)) return null;
            Activity = "keep distance";
            EndGroup();
            return aim with { Move = new MovementIntent(SparringBrain.Toward(self, MoveDirection.Back)) };
        }
        if (distance > far)
        {
            Activity = "close in";
            EndGroup();
            return aim with { Move = new MovementIntent(SparringBrain.Toward(self, MoveDirection.Forward), Sprint: distance > far + 60) };
        }
        return Pull(self, target, weapon, skill, mode, aim, tick);
    }

    /// <summary>The firing mode of the next pull: the second one by <see cref="Secondary"/>, from its minimum distance out.</summary>
    private int ModeFor(OnwcRecord data, float distance) =>
        Secondary != GunSecondary.Never && (data.Flags & WeaponFlags.SecondaryFire) != 0 && data.FiringModes.Count > 1
        && distance >= data.FiringModes[1].MinShootingDistance && (Secondary == GunSecondary.Always || _secondaryNext) ? 1 : 0;

    /// <summary>
    /// In the band: a pull starts when the wait is over, the weapon is ready and she faces the opponent; an automatic
    /// weapon with a short shot delay holds the trigger for a burst of 1–3 shots, any other is pressed for one tick.
    /// After each pull the group error shrinks by ShotGroupDecay and the next pull waits MinShotDelay…MaxShotDelay ticks.
    /// </summary>
    private CombatIntent Pull(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, OnwcFiringMode mode, CombatIntent aim, int tick)
    {
        var data = weapon.Class.Data;
        if (target != _groupTarget)
        {
            // A new shot group: the error starts at ShotGroupError, a fraction of the mode's MaxInaccuracyAngle.
            _groupTarget = target;
            _error = skill.ShotGroupError * mode.MaxInaccuracyAngle * MathF.PI / 180;
            _firing = false;
        }
        bool automatic = (data.Flags & WeaponFlags.Automatic) != 0;
        if (_firing)
        {
            _burstFired += self.LastFire.Shots;
            if (automatic && _burstFired < _burstShots && !weapon.Empty) return Trigger(self, target, weapon, skill, mode, aim, tick, first: false);
            EndPull(skill, tick);
            Activity = "aim";
            return aim;
        }
        Activity = "aim";
        if (tick < _nextPull || weapon.Phase != WeaponPhase.Ready || self.BearingTo(target) > Weapon.MaxAimTurn) return aim;
        int delay = data.Slots.Where(s => s.IsShot && s.TriggeredBy != 1).Select(s => (int)s.ShotDelay).DefaultIfEmpty(0).Min();
        _burstShots = automatic && delay <= BurstShotDelay ? 1 + _random.Next(MaxBurst) : 1;
        _burstFired = 0;
        _firing = true;
        return Trigger(self, target, weapon, skill, mode, aim, tick, first: true);
    }

    /// <summary>The trigger is released: the group error shrinks by ShotGroupDecay and the next pull waits MinShotDelay…MaxShotDelay ticks.</summary>
    private void EndPull(OnccWeaponSkill skill, int tick)
    {
        _firing = false;
        _error *= 1 - Math.Clamp(skill.ShotGroupDecay, 0, 1);
        int wait = skill.MinShotDelay + _random.Next(Math.Max(1, skill.MaxShotDelay - skill.MinShotDelay + 1));
        _nextPull = tick + Math.Max(1, wait);
    }

    /// <summary>
    /// A pull's (or held shot's) intent: the aim point (wild once when due), or a release when the line of fire is not
    /// clear. Both the error-free line (<paramref name="aim"/>'s point, the predicted chest) and the drawn one must be
    /// clear: asked only about each tick's new draw, the gate would pass as soon as one draw missed the friend. A held
    /// burst blocked ends its pull, with the wait; a new pull blocked just waits for a clear line.
    /// </summary>
    private CombatIntent Trigger(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, OnwcFiringMode mode, CombatIntent aim, int tick, bool first)
    {
        if (LineOfFire is { } lineGate && World is { } lineWorld && !lineGate(lineWorld, self, target, aim.AimPoint!.Value))
            return Blocks(skill, aim, tick, first);
        var point = AimPoint(self, target, weapon, skill, _error, _random, Settings.Difficulty.WeaponInaccuracy, _pullMode);
        if (first && WildShotDue && !mode.NoWildShots) point = WildPoint(self, point, self.Setup.Shooter.Targeting, _random);
        if (LineOfFire is { } gate && World is { } world && !gate(world, self, target, point)) return Blocks(skill, aim, tick, first);
        if (first)
        {
            Pulls++;
            if (_pullMode == 1) SecondaryPulls++;
            _secondaryNext = _pullMode == 0;   // Alternate: beam, then a shell
            WildShotDue = false;
        }
        Activity = "fire";
        return aim with { Fire = _pullMode == 0, AltFire = _pullMode == 1, AimPoint = point };
    }

    private CombatIntent Blocks(OnccWeaponSkill skill, CombatIntent aim, int tick, bool first)
    {
        Blocked++;
        BlockedAt = tick;
        if (first) _firing = false;
        else EndPull(skill, tick);
        Activity = "aim";
        return aim;
    }

    /// <summary>The shot group ends (another activity, a reload, a new opponent): the next pull starts a new one.</summary>
    public void EndGroup()
    {
        _groupTarget = null;
        _firing = false;
    }

    /// <summary>StunSwitcher on a stunned opponent, KnockdownSwitcher on one lying down.</summary>
    private static bool Switches(WeaponFlags flags, Fighter target)
    {
        var c = target.Controller;
        bool stunned = c.Animation.Type == T.Stun || c.State == S.Stunned;
        return (flags & WeaponFlags.StunSwitcher) != 0 && stunned
               || (flags & WeaponFlags.KnockdownSwitcher) != 0 && Reactions.StanceOf(c) == Stance.Fallen;
    }

    /// <summary>
    /// Unarmed next to a weapon lying in reach (its own dropped gun or another), and it is the nearest item: it picks it
    /// up (a press, then a release; never during a NoAIPickup animation such as the run slides). It does not walk to guns.
    /// Null: nothing to pick up.
    /// </summary>
    public CombatIntent? PickUpInReach(CombatWorld world, Fighter self)
    {
        if (self.PickingUp)
        {
            Activity = "get gun";
            return CombatIntent.None;
        }
        if (self.Weapon is not null || self.Controller.Animation.Has(AnimationFlags.NoAIPickup)
            || Pickups.Nearest(world, self) is not { Weapon: not null })
        {
            _pickUpPressed = false;
            return null;
        }
        Activity = "get gun";
        _pickUpPressed = !_pickUpPressed;
        return new CombatIntent(MovementIntent.None, PickUp: _pickUpPressed);
    }

    /// <summary>
    /// The no-gun chain's press at the gun it ran to (R-Pickup: a press, then a release; with an empty gun in hand the
    /// pickup swaps it, which <see cref="PickUpInReach"/> never does): that item, not the nearest (<see cref="Fighter.WantedPickUp"/>), standing still while the pickup plays.
    /// </summary>
    public CombatIntent PressPickUp(Fighter self, WorldItem item)
    {
        Activity = "get gun";
        if (self.PickingUp) return CombatIntent.None;
        self.WantedPickUp = item;
        _pickUpPressed = !_pickUpPressed;
        return new CombatIntent(MovementIntent.None, PickUp: _pickUpPressed);
    }

    /// <summary>
    /// Where the AI aims before its error: the opponent's chest where it will be when the shot arrives (its last
    /// horizontal velocity × the flight time at the mode's ProjectileSpeed, else PredictionSpeed, u/s; × the class's
    /// PredictAmount), raised by the drop of a ProjectileGravity shot (½ · g · gravity · t², g = the particles' gravity).
    /// <paramref name="look"/>: asked from outside the tick (the fight sweep's watch): the target's spheres are not posed for it (Task 12).
    /// </summary>
    public static Vector3 Predicted(Fighter self, Fighter target, Weapon weapon, int firingMode = 0, bool look = false)
    {
        var mode = weapon.Class.Data.FiringModes[firingMode];
        var from = self.Grip().Translation;
        Span<Sphere> scratch = stackalloc Sphere[Bones.Count];
        var chest = (look ? target.LookSpheres(scratch) : target.HitSpheres())[(int)Bone.Chest].Center;
        float speed = (mode.ProjectileSpeed > 0 ? mode.ProjectileSpeed : mode.PredictionSpeed) / 60f;
        float ticks = speed > 0 ? Vector3.Distance(from, chest) / speed : 0;
        var v = target.Controller.Velocity * self.Setup.Shooter.Targeting.PredictAmount;
        var point = chest + new Vector3(v.X, 0, v.Y) * ticks;
        if (mode.ProjectileGravity > 0) point.Y += 0.5f * self.World.Settings.ParticleGravity * mode.ProjectileGravity * ticks * ticks;
        return point;
    }

    /// <summary>
    /// R-AIWeapon's aim point for one pull (public for the tests): the predicted chest (<see cref="Predicted"/>) (the
    /// skill's RecoilCompensation scales the recoil itself, R-Recoil), then missed by an angle of BestAimingAngle + <paramref name="error"/>
    /// (radians; a uniform point of that cone's disc across the line of fire) and by the mode's fire-spread width
    /// (uniform sideways, units). <paramref name="random"/> is the owner's generator (R-Draw).
    /// </summary>
    public static Vector3 AimPoint(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, float error, Random random,
        float inaccuracy = 1, int firingMode = 0)
    {
        var mode = weapon.Class.Data.FiringModes[firingMode];
        var from = self.Grip().Translation;
        var point = Predicted(self, target, weapon, firingMode);
        var line = point - from;
        float range = line.Length();
        if (range < 1e-4f) return point;
        var forward = line / range;
        var side = Vector3.Cross(Vector3.UnitY, forward);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitX;
        var up = Vector3.Cross(forward, side);
        float miss = range * MathF.Tan(Math.Clamp((skill.BestAimingAngle + error) * inaccuracy, 0, 1.5f));
        float r = miss * MathF.Sqrt((float)random.NextDouble()), a = 2 * MathF.PI * (float)random.NextDouble();
        point += side * (r * MathF.Cos(a)) + up * (r * MathF.Sin(a));
        point += side * (((float)random.NextDouble() - 0.5f) * mode.SpreadWidth);
        return point;
    }

    public void Hash(StateHasher h)
    {
        h.Add(_nextPull);
        h.Add(_burstShots);
        h.Add(_burstFired);
        h.Add(_switchUntil);
        h.Add((_firing ? 1 : 0) | (_reloadPressed ? 2 : 0) | (_pickUpPressed ? 4 : 0));
        h.Add(_error);
        h.Add(_groupTarget?.Id ?? -1);
        h.Add(Pulls);
        h.Add(Blocked);
        h.Add(BlockedAt);
        h.Add(WildShotDue ? 1 : 0);
        h.Add(ChargeStop);
        h.Add(_pullMode | (_secondaryNext ? 2 : 0) | ((int)Secondary << 2));
        h.Add(SecondaryPulls);
    }
}
