using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>Sparring-partner tuning (spec §3.2: passive mode and aggression).</summary>
public sealed record SparringSettings
{
    /// <summary>Passive: faces its opponent in its combat stance (so it blocks) and never attacks or moves.</summary>
    public bool Passive { get; init; }

    /// <summary>0 = cautious (long pauses between attacks, blocks often), 1 = relentless.</summary>
    public float Aggression { get; init; } = 0.5f;

    /// <summary>Opponents farther than this (units) are ignored.</summary>
    public float SightRange { get; init; } = 300f;

    public int Seed { get; init; } = 1;

    /// <summary>
    /// The partner's weapon class (who arms it reads this: Play): null = the weapon its class is placed with (else
    /// unarmed), <see cref="SparringRoster.NoWeapon"/> = unarmed, else a weapon class name.
    /// </summary>
    public string? Weapon { get; init; }
}

/// <summary>
/// A simple, readable rule-based fighter (spec §3.1 "SparringBrain", §7 item 1): it locks on to the nearest hostile
/// character (R-Teams; or the one a script forced, <see cref="Forced"/>), walks up until one of its attacks reaches (the
/// attack ring and maximum reach of the data), attacks with a single move or a combo of its class, sometimes stands its
/// ground in its combat stance when the opponent attacks (so the passive block works), and after a knockdown lies dazed
/// for the class's random time before getting up the first way it can (R-Getup). Armed with a drawn weapon it shoots
/// (R-AIWeapon, docs/formats/weapons.md §6.2): it keeps the weapon's shooting band, aims with lead and its class's skill
/// error, pulls the trigger in bursts with the skill's delays, reloads, and fights hand to hand up close, without ammo,
/// or for the switcher weapons' fight timer; unarmed it picks up a gun it stands next to. Deterministic: its choices
/// come from a seeded random generator; its armed part is a <see cref="GunAi"/> on the same generator (5b-4).
/// </summary>
public sealed partial class SparringBrain : IBrain
{
    /// <summary>A body this wide is added to an attack's reach when judging whether it can hit (units).</summary>
    public const float TargetRadius = 3f;

    /// <summary>R-Getup's order (combat.md §4.2): comguys, who lack the first ones, always get up kicking.</summary>
    public static readonly IReadOnlyList<T> GetupOrder =
        new[] { T.Run, T.StandingTurnLeft, T.StandingTurnRight, T.RunBackwards, T.Kick, T.GetupKickBack, T.Punch };

    /// <summary>Automatic weapons whose shot delay is at most this (w1, w2, w4) fire bursts of 1 to <see cref="MaxBurst"/> shots per pull.</summary>
    public const int BurstShotDelay = GunAi.BurstShotDelay;

    public const int MaxBurst = GunAi.MaxBurst;

    private readonly Random _random;
    private readonly Queue<(int Tick, bool Kick, MoveDirection Direction, bool Crouch)> _presses = new();
    private int _nextAttack, _guardUntil, _getUpAt = -1, _stepUntil, _judged = -1;
    private MoveDirection _step;
    private readonly GunAi _gun;

    public SparringBrain(SparringSettings? settings = null)
    {
        Settings = settings ?? new SparringSettings();
        _random = new SimRandom(Settings.Seed);
        _gun = new GunAi(GunSettings.Normal, _random);
    }

    public SparringSettings Settings { get; set; }

    /// <summary>What it is doing, for the overlay.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>
    /// Which hostile characters it may pick (R-StandIn: <c>ai2_makeignoreplayer</c> leaves the player out); null: every
    /// hostile one.
    /// </summary>
    public Func<Fighter, bool>? Candidate { get; set; }

    /// <summary>The opponent a script forced (<c>ai2_attack</c>): fought while it lives, whatever its team and distance.</summary>
    public Fighter? Forced { get; set; }

    /// <summary>
    /// Whom it fights now: <see cref="Forced"/> while it lives, else the nearest living hostile character (R-Teams)
    /// within <see cref="SparringSettings.SightRange"/> that <see cref="Candidate"/> admits; null when there is none.
    /// </summary>
    public Fighter? Opponent(CombatWorld world, Fighter self) =>
        Forced is { Alive: true } forced && forced != self ? forced : world.Fighters
            .Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team)
                        && Vector2.Distance(self.Ground, f.Ground) <= Settings.SightRange
                        && Candidate?.Invoke(f) != false)   // last: the scripted brain's candidate test casts a ray
            .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        var intent = Decide(world, self);
        if (self.Armed && _gun.Switching(world.Tick)) Activity = "melee (switcher)";
        return intent;
    }

    /// <summary>
    /// R-AIWeapon alone (5b-3: a scripted AI's shooting until 5b-4's gun AI): with a drawn weapon, what
    /// <see cref="Think"/> would do while it shoots, reloads, keeps or closes its distance, or waits without an opponent;
    /// null where <see cref="Think"/> would fight hand to hand (the switcher's fight timer, empty without a spare, the
    /// opponent inside the minimum distance within an attack's reach), lies on the floor or has no drawn weapon.
    /// </summary>
    public CombatIntent? ThinkArmed(CombatWorld world, Fighter self)
    {
        if (!self.Armed || Reactions.StanceOf(self.Controller) == Stance.Fallen) return null;
        var target = Opponent(world, self);
        if (target is null)
        {
            Activity = "idle";
            _gun.EndGroup();
            return CombatIntent.None;
        }
        if (Settings.Passive)
        {
            Activity = "guarding (passive)";
            return Stand(target);
        }
        var shot = _gun.Hold(self, target, world.Tick);
        if (shot is not null) Activity = _gun.Activity;
        return shot;
    }

    private CombatIntent Decide(CombatWorld world, Fighter self)
    {
        int tick = world.Tick;
        var target = Opponent(world, self);
        if (Reactions.StanceOf(self.Controller) == Stance.Fallen)
        {
            _gun.EndGroup();
            return GetUp(world, self, target);
        }
        _getUpAt = -1;
        if (!Settings.Passive && _gun.PickUpInReach(world, self) is { } pickUp)
        {
            Activity = _gun.Activity;
            return pickUp;
        }
        if (target is null)
        {
            Activity = "idle";
            _gun.EndGroup();
            return CombatIntent.None;
        }
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (Settings.Passive)
        {
            Activity = "guarding (passive)";
            return Stand(target);
        }
        if (_presses.Count > 0)
        {
            if (tick < _presses.Peek().Tick) return Stand(target);
            var (_, kick, direction, crouch) = _presses.Dequeue();
            return new CombatIntent(new MovementIntent(Toward(self, direction), Crouch: crouch), !kick, kick, target);
        }
        if (self.Armed && _gun.Hold(self, target, tick) is { } shot)
        {
            Activity = _gun.Activity;
            return shot;
        }
        _gun.EndGroup();
        if (tick < _guardUntil) return Guard(target);
        // Each of the opponent's attacks gets one decision: guard against it, or carry on.
        if (Threatened(self, target, distance) && _judged != target.Controller.Transitions)
        {
            _judged = target.Controller.Transitions;
            if (_random.NextDouble() < BlockChance)
            {
                Activity = "guarding";
                _guardUntil = tick + target.Controller.Animation.FrameCount - target.Controller.Frame;
                return Guard(target);
            }
        }
        bool running = CharacterController.Group(self.Controller.State) == CharacterController.StateGroup.Running;
        if (running && tick >= _nextAttack && Reach(self, T.RunPunch, self.Controller.State) is { } runReach && distance <= runReach
            && _random.NextDouble() < RunningAttackChance)
        {
            Activity = "running attack";
            _nextAttack = tick + Cooldown();
            bool kick = _random.Next(2) == 0;
            return new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward)), Punch: !kick, Kick: kick, Target: target);
        }
        if (tick >= _nextAttack && Choose(self, distance) is { } plan)
        {
            Activity = plan.Name;
            int at = tick;
            foreach (var press in plan.Presses) _presses.Enqueue((at + press.Delay, press.Kick, press.Direction, press.Crouch));
            _nextAttack = tick + plan.Length + Cooldown();
            return Decide(world, self);
        }
        float close = Options(self).Where(o => o.Reach > 0).Select(o => o.Reach).DefaultIfEmpty(0).Min();
        if (distance > Math.Max(close, 9))
        {
            Activity = "approaching";
            return new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward), Sprint: distance > 60), Target: target);
        }
        // Between attacks it keeps moving (circling, stepping in and out), so it blocks only when it chooses to guard.
        if (tick >= _stepUntil)
        {
            _step = (MoveDirection)_random.Next(5);   // None, Forward, Back, Left, Right
            if (_step == MoveDirection.Forward && distance < 12) _step = MoveDirection.Back;
            _stepUntil = tick + 10 + _random.Next(20);
        }
        Activity = _step == MoveDirection.None ? "waiting" : $"stepping {_step.ToString().ToLowerInvariant()}";
        return new CombatIntent(new MovementIntent(Toward(self, _step)), Target: target);
    }

    /// <summary>R-AIWeapon's aim point for one pull (public for the tests): forwards to <see cref="GunAi.AimPoint"/>.</summary>
    public static Vector3 AimPoint(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, float error, Random random) =>
        GunAi.AimPoint(self, target, weapon, skill, error, random);

    private float BlockChance => 0.25f + 0.5f * (1 - Math.Clamp(Settings.Aggression, 0, 1));

    /// <summary>Per tick, while running in reach: the chance of a running attack instead of stopping to fight.</summary>
    private const double RunningAttackChance = 0.05;

    private int Cooldown()
    {
        float a = Math.Clamp(Settings.Aggression, 0, 1);
        int min = (int)(15 + 60 * (1 - a)), spread = (int)(15 + 45 * (1 - a));
        return min + _random.Next(spread);
    }

    private static CombatIntent Stand(Fighter target) => new(MovementIntent.None, Target: target);

    private static CombatIntent Guard(Fighter target) => new(MovementIntent.None, Target: target, Guard: true);

    /// <summary>The opponent's attack is playing, could reach, and its last active frame is still to come.</summary>
    private static bool Threatened(Fighter self, Fighter target, float distance)
    {
        var a = target.Controller.Animation;
        return a.IsAttack && distance <= a.MaxReach + TargetRadius + 2 && a.Attacks.Any(p => target.Controller.PoseFrame < p.End);
    }

    /// <summary>A world direction for a facing-relative one.</summary>
    internal static Vector2 Toward(Fighter self, MoveDirection direction)
    {
        float angle = self.Facing + direction switch
        {
            MoveDirection.Left => MathF.PI / 2,
            MoveDirection.Right => -MathF.PI / 2,
            MoveDirection.Back => MathF.PI,
            _ => 0,
        };
        return direction == MoveDirection.None ? Vector2.Zero : new Vector2(MathF.Sin(angle), MathF.Cos(angle));
    }

    /// <summary>R-Getup: lie dazed for the class's random time, then get up the first way the class can.</summary>
    private CombatIntent GetUp(CombatWorld world, Fighter self, Fighter? target)
    {
        var c = self.Controller;
        bool lying = CharacterController.Group(c.State) == CharacterController.StateGroup.Fallen && c.Animation.FromState == c.State
                     && c.Animation.Type is T.Stand;
        if (!lying || !self.Alive)
        {
            Activity = "down";
            return CombatIntent.None;
        }
        if (_getUpAt < 0) _getUpAt = world.Tick + self.Stats.DazedMin + _random.Next(Math.Max(1, self.Stats.DazedMax - self.Stats.DazedMin + 1));
        Activity = "dazed";
        if (world.Tick < _getUpAt) return CombatIntent.None;
        Activity = "getting up";
        foreach (var type in GetupOrder)
        {
            if (c.Moves.Candidates(c.State, type, c.Varient).Count == 0) continue;
            return type switch
            {
                T.Run => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward))),
                T.StandingTurnLeft => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Left))),
                T.StandingTurnRight => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Right))),
                T.RunBackwards => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Back))),
                T.Kick => new CombatIntent(MovementIntent.None, Kick: true),
                T.GetupKickBack => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Back)), Kick: true),
                _ => new CombatIntent(MovementIntent.None, Punch: true),
            };
        }
        return CombatIntent.None;
    }

    /// <summary>A planned attack: presses (delay from the start, button, direction, crouch), its reach and length.</summary>
    private sealed record Plan(string Name, (int Delay, bool Kick, MoveDirection Direction, bool Crouch)[] Presses, float Reach, int Length);

    private readonly Dictionary<MovementSet, List<Plan>> _options = new();

    /// <summary>The attacks and combos this class has from standing, with their reach and length.</summary>
    private List<Plan> Options(Fighter self)
    {
        if (_options.TryGetValue(self.Moves, out var known)) return known;
        var plans = new List<Plan>();
        void Chain(string name, (T Type, bool Kick, MoveDirection Direction, bool Crouch)[] steps)
        {
            var presses = new List<(int, bool, MoveDirection, bool)>();
            int at = 0;
            float reach = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                var candidates = self.Moves.Candidates(S.Standing, steps[i].Type, AnimationVarient.Combat);
                if (candidates.Count == 0) return;
                var a = candidates[0].Animation;
                if (i == 0) reach = a.MaxReach + TargetRadius;
                presses.Add((Math.Max(0, at + (i == 0 ? 0 : -6)), steps[i].Kick, steps[i].Direction, steps[i].Crouch));
                at += a.FrameCount;
            }
            plans.Add(new Plan(name, presses.ToArray(), reach, at));
        }
        var none = MoveDirection.None;
        Chain("punch", new[] { (T.Punch, false, none, false) });
        Chain("kick", new[] { (T.Kick, true, none, false) });
        Chain("punch combo", new[] { (T.Punch, false, none, false), (T.Punch2, false, none, false), (T.Punch3, false, none, false) });
        Chain("punch-punch-kick", new[] { (T.Punch, false, none, false), (T.Punch2, false, none, false), (T.PPK, true, none, false) });
        Chain("kick combo", new[] { (T.Kick, true, none, false), (T.Kick2, true, none, false), (T.Kick3, true, none, false) });
        Chain("forward punch", new[] { (T.PunchForward, false, MoveDirection.Forward, false) });
        Chain("forward kick", new[] { (T.KickForward, true, MoveDirection.Forward, false) });
        Chain("sweep", new[] { (T.KickLow, true, none, true) });
        return _options[self.Moves] = plans;
    }

    private Plan? Choose(Fighter self, float distance)
    {
        var reachable = Options(self).Where(p => p.Reach > 0 && distance <= p.Reach).ToList();
        return reachable.Count == 0 ? null : reachable[_random.Next(reachable.Count)];
    }

    private static float? Reach(Fighter self, T type, AnimationState state)
    {
        var candidates = self.Moves.Candidates(state, type, self.Controller.Varient);
        return candidates.Count == 0 ? null : candidates[0].Animation.MaxReach + TargetRadius;
    }
}
