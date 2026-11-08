using System.Numerics;
using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What every melee AI of a level shares: the difficulty's factors (ai.md §4.5; Normal = 1).</summary>
public sealed record MeleeSettings(DifficultyFactors Difficulty)
{
    public static readonly MeleeSettings Normal = new(DifficultyFactors.Normal);
}

/// <summary>How the AI met its opponent's last attack (ai.md §4.2 "Defence"): not seen, dodged, or a block taken up.</summary>
public enum MeleeReaction { None, Unnoticed, Dodged, Blocked }

/// <summary>
/// One AI's hand-to-hand body (ai.md §4.2 "Carrying out a technique", R-MeleeAI): whenever it is free (no attack of its
/// own playing, on the floor) it picks an action of its compiled kit by weight (<see cref="MeleeChooser"/>, among the
/// techniques whose local moves have walkable ground) and carries out its moves one after another through the same
/// inputs a player has: closing in by walking or running until the first damaging move reaches, attack presses (combo
/// steps inside the combo window, direction attacks with the direction held, low ones with crouch, running ones while
/// running, jump attacks in the air), throws on the named side, evades, and the maneuvers (pause, random stop, advance,
/// retreat, circle, taunt, crouch, jump). It faces its target throughout (side and back moves face away by their angle so
/// the target lies on the move's side). With nothing viable it walks towards the target, as the original did [L]; a
/// failed move aborts its technique (shunned for 60 ticks). Its defence (ai.md §4.2 "Defence"): once per attack its
/// opponent starts it rolls to notice it, and if so to dodge it; a noticed attack that would reach it is dodged with the
/// best evade that does not take it nearer, else met with a block stance held to the attack's last active frame; every
/// part that R-Block would block is then rolled again by its block chance (<see cref="BlockRoll"/>, the fighter's
/// block filter). Knocked down (ai.md §4.2 "Down and up") it drops its technique, lies dazed for its class's time (a
/// hit ends the daze at once) and gets up with the best weighted technique that starts lying down, else forwards.
/// Attack tokens (ai.md §4.2 "Tokens and spacing", <see cref="Tokens"/>): it joins its target's fight; before each
/// choice it asks for a token; with one it chooses among its actions (giving the token up when the action needs none),
/// without one among its spacing techniques (<see cref="MeleeChooser.SpacingWeight"/>), and it gets up with a
/// technique only holding one. Deterministic: its choices and rolls draw from the given generator.
/// </summary>
public sealed partial class MeleeAi
{
    /// <summary>A positioning move that has not brought the attack into reach within this many ticks gives up (the original's 120 [L]).</summary>
    public const int PositionTicks = 120;

    /// <summary>An attack press, jump or run-up that has not started its move within this many ticks gives up.</summary>
    public const int PressTicks = 90;

    /// <summary>Every local step is checked this far ahead (units; the original's 15 [L]).</summary>
    public const float LocalMoveDistance = 15;

    /// <summary>Closing in runs while more than this much run-in is left (units), and walks within it so a standing attack can follow.</summary>
    public const float RunBeyond = 20;

    /// <summary>An advance never comes nearer than this; with nothing to do the AI walks in no nearer either (units, the original's 8 [L]).</summary>
    public const float MinRange = 8;

    /// <summary>A retreat never goes farther than this (units; the original's 80 − 5 [L]).</summary>
    public const float MaxRetreat = 75;

    /// <summary>From this many attackers on, the block chance is the profile's group value (the original's 4 [L]).</summary>
    public const int GroupAttackers = 4;

    private readonly Random _random;
    private Fighter? _self, _target;
    private int _tick, _moveStart, _pressTick = -1, _pressTransitions = -1, _maneuverEnd = -1;
    private bool _crouch;
    // The defence: the opponent's attack last rolled for (its Transitions) and the outcome; the attack being blocked.
    private int _considered = -1, _blocking = -1;
    private bool _noticed, _dodge, _reacted, _blockLow;

    public MeleeAi(MeleeKit? kit, MeleeSettings settings, Random random)
    {
        Kit = kit;
        Settings = settings;
        _random = random;
    }

    /// <summary>The compiled profile; null for an AI without one (it faces its target and keeps its ground).</summary>
    public MeleeKit? Kit { get; }

    public MeleeSettings Settings { get; }

    /// <summary>Repeat delays, penalties and aborts of its techniques.</summary>
    public MeleeMemory Memory { get; } = new();

    /// <summary>Where local moves may go; null: anywhere.</summary>
    public IMeleeGround? Ground { get; set; }

    /// <summary>The attack tokens of its fights (the world's <see cref="CombatWorld.MeleeTokens"/>); null: it always holds one.</summary>
    public MeleeTokens? Tokens { get; set; }

    /// <summary>Called when a Taunt maneuver starts (its owner says the class's taunt line by its chance; Task 8).</summary>
    public Action? Taunted { get; set; }

    /// <summary>The technique being carried out, if any.</summary>
    public CompiledTechnique? Current { get; private set; }

    /// <summary>Whom it fights hand to hand now (null: no fight since it left one, <see cref="Leave"/>).</summary>
    public Fighter? Target => _target;

    /// <summary>
    /// Whether <paramref name="f"/> is attacking now: an attack or a throw of its own plays (Task 11; what the checks count).
    /// </summary>
    public static bool Attacking(Fighter f) =>
        f.Controller.Animation.IsAttack || f.Controller.Animation.Has(AnimationFlags.ThrowSource);

    /// <summary>The current move's index in <see cref="Current"/>.</summary>
    public int MoveIndex { get; private set; }

    /// <summary>
    /// What it is doing, for the overlay: <c>"&lt;technique&gt; #&lt;move&gt;"</c> (1-based) while it presses or waits for a
    /// move, <c>"close in"</c>, the maneuvers (<c>"pause"</c>, <c>"advance"</c>, <c>"retreat"</c>, <c>"circle left"</c>,
    /// <c>"circle right"</c>, <c>"taunt"</c>, <c>"crouch"</c>, <c>"jump"</c>), <c>"recover"</c> (its last attack still
    /// plays), <c>"approach"</c> (nothing viable, walking in), <c>"no technique"</c>.
    /// </summary>
    public string Activity { get; private set; } = "no technique";

    /// <summary>It holds a block stance against its opponent's attack (until the attack's last active frame).</summary>
    public bool Blocking => _blocking >= 0;

    /// <summary>How it met the opponent's last attack.</summary>
    public MeleeReaction LastReaction { get; private set; }

    /// <summary>The opponent's attacks it rolled for (noticed or not; Task 11), for the checks.</summary>
    public int Rolled { get; private set; }

    /// <summary>Noticed attacks whose dodge roll came up, whether or not an evade could then be taken (Task 11).</summary>
    public int DodgeRolls { get; private set; }

    /// <summary>Attacks noticed, dodged and blocked (reactions taken; the block roll is not counted), for the checks.</summary>
    public int Noticed { get; private set; }

    public int Dodges { get; private set; }

    public int Blocks { get; private set; }

    /// <summary>Passive (set by its owner): it stands facing its target, takes up no technique or guard and never blocks by roll.</summary>
    public bool Passive { get; set; }

    /// <summary>Never blocks by roll (set by its owner while it panics or is a non-combatant) [L].</summary>
    public bool NeverBlock { get; set; }

    /// <summary>The tick its daze ends once it lies on the floor after a knockdown; −1 while it is not dazed.</summary>
    public int DazedUntil { get; private set; } = -1;

    /// <summary>
    /// How long a knockdown dazes it (ticks; drawn from [min, max), min alone when max ≤ min): its class's dazed range.
    /// The MELE profile's dazed frames are read but, as in the original, never used [L] (measured in Task 6).
    /// </summary>
    public static (int Min, int Max) DazedRange(CombatStats stats) => (stats.DazedMin, stats.DazedMax);

    /// <summary>The chance (percent) to notice an attack: Notice × the difficulty's factor, at most 100.</summary>
    public static float NoticeChance(MeleeProfile p, DifficultyFactors d) => Math.Min(p.Notice * d.MeleeNotice, 100);

    /// <summary>
    /// The chance (percent) to dodge a noticed attack whose largest part does <paramref name="damage"/>: Dodge Base + Extra
    /// × min(damage / threshold, 1), × the difficulty's factor, at most 100.
    /// </summary>
    public static float DodgeChance(MeleeProfile p, int damage, DifficultyFactors d)
    {
        float extra = p.DodgeDamageThreshold <= 0 || damage >= p.DodgeDamageThreshold
            ? p.DodgeExtra
            : p.DodgeExtra * damage / (float)p.DodgeDamageThreshold;
        return Math.Min((p.DodgeBase + extra) * d.DodgeChance, 100);
    }

    /// <summary>
    /// The block chance (percent) against <paramref name="attackers"/> attackers: BlockSkill Single alone, moving linearly to
    /// Group at <see cref="GroupAttackers"/> and beyond, × the difficulty's factor, at most 100.
    /// </summary>
    public static float BlockChance(MeleeProfile p, int attackers, DifficultyFactors d)
    {
        int n = Math.Clamp(attackers, 1, GroupAttackers);
        float chance = p.BlockSingle + (p.BlockGroup - p.BlockSingle) * (n - 1) / (float)(GroupAttackers - 1);
        return Math.Min(chance * d.BlockChance, 100);
    }

    /// <summary>
    /// The block roll (the fighter's <see cref="Fighter.BlockFilter"/>): asked only when R-Block would block a landing part
    /// of <paramref name="attacker"/>'s; one draw against <see cref="BlockChance"/> for the attackers of the fight this AI
    /// is in (its own target's attackers, itself included; 1 outside a fight) [L]. False without a profile, while passive
    /// or never blocking [L].
    /// </summary>
    public bool BlockRoll(Fighter self, Fighter attacker)
    {
        if (Kit is null || Passive || NeverBlock) return false;
        int attackers = Tokens?.TargetOf(self) is { } fight ? Tokens.Attackers(fight) : 1;
        return _random.NextDouble() * 100 < BlockChance(Kit.Profile, attackers, Settings.Difficulty);
    }

    /// <summary>
    /// This tick's input against <paramref name="target"/> (called once per tick by the AI's brain). A new target ends the
    /// technique in progress as an abort; the AI joins the target's fight (<see cref="Tokens"/>).
    /// </summary>
    public CombatIntent Think(CombatWorld world, Fighter self, Fighter target)
    {
        _tick = world.Tick;
        _self = self;
        if (!ReferenceEquals(target, _target))
        {
            Abort();
            _target = target;
        }
        Tokens?.Join(self, target);
        var stance = Reactions.StanceOf(self.Controller);
        if (stance == Stance.Thrown && !self.Controller.Animation.Has(AnimationFlags.ThrowSource))
        {
            End();
            Tokens?.Release(self);
            _blocking = -1;
            DazedUntil = -1;
            Activity = "down";
            return Stand(target);
        }
        if (stance == Stance.Fallen) return Down(world, self, target);
        DazedUntil = -1;
        if (Kit is null)
        {
            Activity = "no technique";
            return Stand(target);
        }
        if (Passive)
        {
            End();
            Tokens?.Release(self);
            _blocking = -1;
            Activity = "passive";
            return Stand(target);
        }
        if (Defend(self, target) is { } guard) return guard;
        // Every finished move hands on to the next in the same tick; a technique has at most this many.
        for (int step = 0; step < 32; step++)
        {
            if (Current is null)
            {
                if (Busy(self))
                {
                    Activity = "recover";
                    return Stand(target);
                }
                if (!Begin(self, target)) return Idle(self, target);
            }
            if (Carry(self, target) is { } intent) return intent;
        }
        return Stand(target);
    }

    /// <summary>
    /// Ends the technique in progress (an attack already playing finishes on its own), releases the held crouch and
    /// shuns the technique for <see cref="MeleeChooser.AbortShunTicks"/>.
    /// </summary>
    public void Abort()
    {
        if (Current is { } t) Memory.Aborted(t, _tick);
        End();
    }

    /// <summary>
    /// It stops fighting hand to hand (out of melee, its target gone, passive by its owner): the technique in progress
    /// is aborted (<see cref="Abort"/>), the block stance dropped, and it leaves its fight, returning its token.
    /// </summary>
    public void Leave()
    {
        Abort();
        _blocking = -1;
        _target = null;
        if (_self is not null) Tokens?.Leave(_self);
    }

    public void Hash(StateHasher h)
    {
        h.Add(Current?.Index ?? -1);
        h.Add(MoveIndex);
        h.Add(_target?.Id ?? 0);
        h.Add(_moveStart);
        h.Add(_pressTick);
        h.Add(_pressTransitions);
        h.Add(_maneuverEnd);
        h.Add(_crouch ? 1 : 0);
        h.Add(_considered);
        h.Add(_blocking);
        h.Add((_noticed ? 1 : 0) | (_dodge ? 2 : 0) | (_reacted ? 4 : 0) | (_blockLow ? 8 : 0));
        h.Add((int)LastReaction);
        h.Add(Rolled);
        h.Add(DodgeRolls);
        h.Add(Noticed);
        h.Add(Dodges);
        h.Add(Blocks);
        h.Add((Passive ? 1 : 0) | (NeverBlock ? 2 : 0));
        h.Add(DazedUntil);
        Memory.Hash(h);
    }

    /// <summary>
    /// Picks the next technique; false when nothing is viable. It asks for a token first: holding one it picks an
    /// action (one that needs no token gives the token up to anyone waiting), else a spacing technique weighed by
    /// <see cref="MeleeChooser.SpacingWeight"/> against the other attackers of its fight (unless spacing weights are off) [L].
    /// </summary>
    private bool Begin(Fighter self, Fighter target)
    {
        var kit = Kit!;
        bool token = Tokens?.Request(self, _tick) ?? true;
        var s = MeleeSituation.Of(self, target, token, _tick);
        if (token)
        {
            var viable = kit.Actions.Where(t => GroundAllows(t, self, target)).ToList();
            if (MeleeChooser.Pick(viable, s, kit.Profile, Memory, null, _random) is not { } picked) return false;
            if (!picked.Has(TechniqueTraits.NeedsToken)) Tokens?.Release(self);
            Start(picked);
            return true;
        }
        var tokens = Tokens!;
        var others = tokens.Weights ? Others(self, target, tokens) : new List<(float, float, bool)>();
        var spacing = kit.Spacing.Where(t => GroundAllows(t, self, target)).ToList();
        if (MeleeChooser.Pick(spacing, s, kit.Profile, Memory, null, _random,
                t => tokens.Weights ? MeleeChooser.SpacingWeight(t, s, others) : 1) is not { } space) return false;
        Start(space);
        return true;
    }

    /// <summary>
    /// The other attackers of its fight as the spacing weights see them: their distance to the target, their angle
    /// round the target from this AI (degrees, + towards where CircleRight takes it: the world angle of their line to
    /// the target less this AI's), whether they hold a token.
    /// </summary>
    private static List<(float Distance, float Angle, bool Holder)> Others(Fighter self, Fighter target, MeleeTokens tokens)
    {
        var to = target.Ground - self.Ground;
        float mine = MathF.Atan2(to.X, to.Y);
        var others = new List<(float, float, bool)>();
        foreach (var other in tokens.Members(target))
        {
            if (other == self) continue;
            var line = target.Ground - other.Ground;
            float angle = MeleeSituation.Wrap((MathF.Atan2(line.X, line.Y) - mine) * 180 / MathF.PI);
            others.Add((line.Length(), angle, tokens.Holds(other)));
        }
        return others;
    }

    /// <summary>
    /// On the floor (ai.md §4.2 "Down and up" [L]). A knockdown drops the technique in progress (a get-up technique carries
    /// on). Once it lies still it is dazed for <see cref="DazedRange"/>; any hit or shot while dazed ends the daze at once
    /// (so it is not hit again and again lying there). Then it gets up with the best weighted technique that starts lying
    /// down (its get-up kicks and get-ups), else forwards; without a profile, or passive, the R-Getup way.
    /// </summary>
    private CombatIntent Down(CombatWorld world, Fighter self, Fighter target)
    {
        var c = self.Controller;
        _blocking = -1;
        if (DazedUntil >= 0 && (world.Hits.Any(h => h.Victim == self) || world.Shots.Any(h => h.Victim == self)))
            DazedUntil = Math.Min(DazedUntil, _tick);
        if (Current is { } t && t.Has(TechniqueTraits.FromFallen)) return GettingUp(self, target, t);
        End();
        Tokens?.Release(self);   // knocked down: its token goes to anyone waiting [L]
        bool lying = CharacterController.Group(c.State) == G.Fallen && c.Animation.FromState == c.State && c.Animation.Type == T.Stand;
        if (!lying)
        {
            // Knocked down and falling, hit on the floor, or its get-up playing (from lying, into a standing state).
            if (CharacterController.Group(c.State) == G.Fallen || !Activity.StartsWith("getting up", StringComparison.Ordinal)) Activity = "down";
            return Stand(target);
        }
        if (DazedUntil < 0)
        {
            var (min, max) = DazedRange(self.Stats);
            DazedUntil = _tick + (max > min ? min + _random.Next(max - min) : min);
        }
        if (_tick < DazedUntil)
        {
            Activity = "dazed";
            return Stand(target);
        }
        Activity = "getting up";
        if (Kit is null || Passive) return Getup(self);
        // Only a token holder chooses among its actions [L]; without one, or with nothing viable, it gets up forwards.
        bool token = Tokens?.Request(self, _tick) ?? true;
        var s = MeleeSituation.Of(self, target, token, _tick);
        if (!token || MeleeChooser.Pick(Kit.Actions, s, Kit.Profile, Memory, null, _random) is not { } getup)
            return new CombatIntent(new MovementIntent(self.Forward));   // forwards, the original's fallback [L]
        if (!getup.Has(TechniqueTraits.NeedsToken)) Tokens?.Release(self);
        Start(getup);
        return GettingUp(self, target, getup);
    }

    /// <summary>Carries out a get-up technique; once its move has started, it lets the get-up play.</summary>
    private CombatIntent GettingUp(Fighter self, Fighter target, CompiledTechnique t)
    {
        Activity = $"getting up {t.Name}";
        for (int step = 0; step < 4 && Current is not null; step++)
            if (Carry(self, target) is { } intent)
            {
                Activity = $"getting up {t.Name}";
                return intent;
            }
        Activity = $"getting up {t.Name}";
        return Stand(target);
    }

    /// <summary>
    /// R-Getup (combat.md §4.2) for an AI without a profile (or passive): the first get-up its class has from where it lies,
    /// in <see cref="SparringBrain.GetupOrder"/>, by the direction or button relative to its own facing.
    /// </summary>
    private static CombatIntent Getup(Fighter self)
    {
        var c = self.Controller;
        var forward = self.Forward;
        foreach (var type in SparringBrain.GetupOrder)
        {
            if (c.Moves.Candidates(c.State, type, c.Varient).Count == 0) continue;
            return type switch
            {
                T.Run => new CombatIntent(new MovementIntent(forward)),
                T.StandingTurnLeft => new CombatIntent(new MovementIntent(Rotate(forward, 90))),
                T.StandingTurnRight => new CombatIntent(new MovementIntent(Rotate(forward, -90))),
                T.RunBackwards => new CombatIntent(new MovementIntent(-forward)),
                T.Kick => new CombatIntent(MovementIntent.None, Kick: !self.Intent.Kick),
                T.GetupKickBack => new CombatIntent(new MovementIntent(-forward), Kick: !self.Intent.Kick),
                _ => new CombatIntent(MovementIntent.None, Punch: !self.Intent.Punch),
            };
        }
        return CombatIntent.None;
    }

    /// <summary>The technique starts now: its repeat delay and penalty are recorded after every penalty fades.</summary>
    private void Start(CompiledTechnique t)
    {
        Memory.Decay();
        Memory.Used(t, _tick);
        Current = t;
        MoveIndex = 0;
        StartMove();
    }

    /// <summary>
    /// The defence (ai.md §4.2 "Defence" [L]). A block stance taken up is held while the attack it meets plays up to its
    /// last active frame. Otherwise, when its opponent plays an attack (not a throw) and the AI can react — none of its
    /// own attacks or throws playing, on the floor, between moves or in one that allows it (an attack not yet pressed, a
    /// position, a maneuver) — the attack is rolled for once: noticed by <see cref="NoticeChance"/>, then dodged by
    /// <see cref="DodgeChance"/> for its largest part. A noticed attack that would reach (its ring towards the AI + the
    /// target radius, a part still to come) draws one reaction: a dodge starts the best weighted reaction technique whose
    /// evade does not take it nearer and has ground (none: it blocks); a block drops the technique in progress and holds
    /// the guard — crouched against a Low attack (or when already crouched and the attack is not High). Returns the
    /// block's input; null to carry on (a dodge is carried out as the current technique).
    /// </summary>
    private CombatIntent? Defend(Fighter self, Fighter target)
    {
        var tc = target.Controller;
        var attack = tc.Animation;
        if (_blocking >= 0)
        {
            if (tc.Transitions == _blocking && attack.IsAttack && tc.PoseFrame <= attack.Attacks.Max(p => p.End)) return Guard(self, target);
            _blocking = -1;
        }
        if (!attack.IsAttack || attack.Has(AnimationFlags.ThrowSource) || !CanReact(self)) return null;
        var profile = Kit!.Profile;
        if (tc.Transitions != _considered)
        {
            _considered = tc.Transitions;
            _reacted = false;
            _noticed = _random.NextDouble() * 100 < NoticeChance(profile, Settings.Difficulty);
            _dodge = _noticed && _random.NextDouble() * 100 < DodgeChance(profile, attack.Attacks.Max(p => (int)p.Damage), Settings.Difficulty);
            Rolled++;
            if (_dodge) DodgeRolls++;
            if (_noticed) Noticed++;
            else LastReaction = MeleeReaction.Unnoticed;
        }
        if (!_noticed || _reacted || !Reaches(target, self, attack, tc.PoseFrame)) return null;
        _reacted = true;
        if (_dodge && Evasion(self, target) is { } evade)
        {
            Start(evade);
            Dodges++;
            LastReaction = MeleeReaction.Dodged;
            return null;
        }
        End();
        _blocking = tc.Transitions;
        _blockLow = !attack.Attacks.Any(p => (p.Flags & AttackFlags.High) != 0)
                    && (attack.Attacks.Any(p => (p.Flags & AttackFlags.Low) != 0) || Reactions.StanceOf(self.Controller) == Stance.Crouching);
        Blocks++;
        LastReaction = MeleeReaction.Blocked;
        return Guard(self, target);
    }

    /// <summary>The block stance: the guard held standing, or crouch held (the guard once crouched) against a low attack.</summary>
    private CombatIntent Guard(Fighter self, Fighter target)
    {
        Activity = "block";
        bool crouched = Reactions.StanceOf(self.Controller) == Stance.Crouching;
        return new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: _blockLow), Target: target, Guard: !_blockLow || crouched);
    }

    /// <summary>Whether it may react now: its own attack or throw is not playing, it stands on the floor, and its current move allows it [L].</summary>
    private bool CanReact(Fighter self)
    {
        var c = self.Controller;
        if (c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowSource) || !c.OnFloor) return false;
        if (Current is null) return true;
        return Current.Moves[MoveIndex].Source.Kind switch
        {
            MeleeMoveKind.Attack => _pressTransitions < 0,
            MeleeMoveKind.Throw or MeleeMoveKind.Evade => false,
            _ => true,
        };
    }

    /// <summary>
    /// Our reach test for an opponent's attack (ruling "The connect test", the defence's side): a part still to come and
    /// the victim within the attack ring's reach towards it (the max reach when the ring is empty) + the target radius.
    /// </summary>
    internal static bool Reaches(Fighter attacker, Fighter victim, MoveAnimation attack, int frame)
    {
        if (!attack.Attacks.Any(p => p.End >= frame)) return false;
        var to = victim.Ground - attacker.Ground;
        float degrees = (MathF.Atan2(to.X, to.Y) - attacker.Facing) * 180 / MathF.PI;
        degrees = (degrees % 360 + 360) % 360;
        return to.Length() <= MeleeKit.RingReach(attack, degrees) + SparringBrain.TargetRadius;
    }

    /// <summary>
    /// The reaction technique to dodge with: weighted as usual × how little its evade takes it nearer × its ground.
    /// Reactions ask for no token [L]; one that would deal damage (none in the profiles of levels 1–4) needs the token
    /// the AI already holds.
    /// </summary>
    private CompiledTechnique? Evasion(Fighter self, Fighter target)
    {
        var kit = Kit!;
        var s = MeleeSituation.Of(self, target, hasToken: Tokens?.Holds(self) ?? true, _tick);
        return MeleeChooser.Pick(kit.Reactions, s, kit.Profile, Memory, null, _random,
            t => GroundAllows(t, self, target) ? WayOut(t, self, target) : 0);
    }

    /// <summary>
    /// How far an evade keeps clear of the target [L]: its root motion (the AI facing the target) split along the
    /// target's facing (+: away from a target facing the AI) and across it; 1 + 2 × along / |across|, between 0 and 1
    /// (straight along: 1 away, 0 towards). 1 for techniques without an evade.
    /// </summary>
    private static float WayOut(CompiledTechnique t, Fighter self, Fighter target)
    {
        var travel = Vector2.Zero;
        foreach (var m in t.Moves)
            if (m.Source.Kind == MeleeMoveKind.Evade && m.Animation is { } a)
                travel = a.Velocities.Aggregate(travel, (sum, v) => sum + v);
        if (travel == Vector2.Zero) return 1;
        var forward = Direction(self, target);
        var world = Rotate(forward, 90) * travel.X + forward * travel.Y;
        var facing = target.Forward;
        float along = Vector2.Dot(world, facing), across = MathF.Abs(facing.X * world.Y - facing.Y * world.X);
        if (across < 1e-3f) return along >= 0 ? 1 : 0;
        return Math.Clamp(1 + 2 * along / across, 0, 1);
    }

    /// <summary>
    /// Nothing viable: its token goes to anyone waiting [L], and it walks towards the target while it is farther than
    /// <see cref="MinRange"/> and the ground allows, else stands.
    /// </summary>
    private CombatIntent Idle(Fighter self, Fighter target)
    {
        Tokens?.Release(self);
        var to = target.Ground - self.Ground;
        float distance = to.Length();
        if (distance > MinRange && Clear(self, to / distance, Math.Min(distance - MinRange, LocalMoveDistance)))
        {
            Activity = "approach";
            return Move(target, to / distance, walk: distance <= RunBeyond + MinRange, face: to);
        }
        Activity = "no technique";
        return Stand(target);
    }

    /// <summary>Runs the current move; null when it finished (or the technique ended) this tick.</summary>
    private CombatIntent? Carry(Fighter self, Fighter target)
    {
        var t = Current!;
        var move = t.Moves[MoveIndex];
        return move.Source.Kind switch
        {
            MeleeMoveKind.Position => Position(self, target, t, move),
            MeleeMoveKind.Attack or MeleeMoveKind.Throw => Press(self, target, t, move),
            MeleeMoveKind.Evade => Evade(self, target, t, move),
            _ when CompiledTechnique.IsWave(move) => Wave(self, target, t, move),
            _ => Maneuver(self, target, t, move),
        };
    }

    /// <summary>
    /// A position move: Crouch / StartToCrouch hold crouch until crouched, Stand releases it until standing, JumpUp /
    /// JumpForward press jump until airborne; Close* walk (or run while more than <see cref="RunBeyond"/> is left) and
    /// Run* run towards the target, facing so it lies on the move's side, until the next damaging move would reach
    /// (RunJump* then jump). Gives up after <see cref="PositionTicks"/> or when the way is not walkable.
    /// </summary>
    private CombatIntent? Position(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        MeleeMoveTable.IsPosition(move.Source.Type, out var side, out bool run, out bool crouch, out bool jump);
        var c = self.Controller;
        var to = Direction(self, target);
        if (crouch || move.Source.Name == "Stand")
        {
            _crouch = crouch;
            bool crouched = CharacterController.Group(c.State) == G.Crouched;
            if (crouched == crouch) return Next();
            if (_tick - _moveStart > PressTicks) return Fail();
            Activity = $"{t.Name} #{MoveIndex + 1}";
            return Stand(target);
        }
        bool airborne = !c.OnFloor;
        if (jump && (!run || airborne))
        {
            if (airborne) return Next();
            if (_tick - _moveStart > PressTicks) return Fail();
            Activity = "jump";
            var forward = side == MoveDirection.None ? Vector2.Zero : to;
            if (side != MoveDirection.None && _tick == _moveStart && !Clear(self, to, JumpLanding)) return Fail();   // ground to land on
            return Move(target, forward, face: Face(to, side), jump: (_tick - _moveStart) % 2 == 0);
        }
        if (t.FirstDamagingMove <= MoveIndex) return Next();   // nothing to close in for
        float gap = Gap(self, target, t);
        bool running = Running(c);
        if (gap <= 0 && (!run || running))
        {
            if (!jump) return Next();
            if (!Clear(self, to, JumpLanding)) return Fail();   // ground to land on
            return Move(target, to, face: Face(to, side), jump: true);   // RunJump*: the jump, then the airborne case above
        }
        if (_tick - _moveStart > PositionTicks) return Fail();
        if (!Clear(self, to, Math.Clamp(gap, 1, LocalMoveDistance))) return Fail();
        Activity = "close in";
        return Move(target, to, walk: !run && gap <= RunBeyond, face: Face(to, side));
    }

    /// <summary>
    /// An attack or throw: when ready (standing still for a standing attack, running for a running one, airborne for
    /// a jump attack, on the named side of the target for a throw) it presses the button once with the move's direction
    /// and crouch, then waits until the move's animation starts. Combo steps are pressed as soon as the previous step
    /// started (inside the combo window); others wait in the input buffer until the previous attack ends (R-Buffer).
    /// A standing, crouched or get-up attack is pressed only when the press launches the move (<see cref="Ready"/>): it
    /// stands up or turns first [L]; a jump attack only in the air once it can start, and never after landing.
    /// A press that starts something else, is dropped, or waits more than <see cref="PressTicks"/> aborts the technique.
    /// </summary>
    private CombatIntent? Press(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var input = move.Input!.Value;
        var c = self.Controller;
        var to = Direction(self, target);
        var face = Face(to, input.Direction);
        var direction = input.Direction == MoveDirection.None ? Vector2.Zero : to;
        Activity = $"{t.Name} #{MoveIndex + 1}";
        if (_pressTransitions >= 0)
        {
            if (c.Transitions != _pressTransitions && Launched(c.Animation, move, input)) return Next();
            if (self.Attacks.Pending is null || _tick - _pressTick > PressTicks) return Fail();   // dropped, or something else began
            return Move(target, input.Run ? to : Vector2.Zero, face: face);
        }
        if (_tick - _moveStart > PressTicks) return Fail();
        bool inFront = target.BearingTo(self) * 180 / MathF.PI <= Throws.FrontDegrees;
        if (move.Source.Kind == MeleeMoveKind.Throw && move.Source.Name.Contains("_Behind", StringComparison.Ordinal) == inFront)
            return Fail();   // on the wrong side for this throw
        if (input.Jump && c.OnFloor)
        {
            // Back on the floor after the technique's jump: too late for the jump attack, which is given up unswung [L].
            if (MoveIndex > 0 && JumpPosition(t.Moves[MoveIndex - 1])) return Fail();
            return Move(target, direction, face: face, jump: (_tick - _moveStart) % 2 == 0);
        }
        // In the air: pressed only once the jump attack can start from where the jump has got to.
        if (input.Jump && c.Moves.Candidates(c.State, input.Type, c.Varient).Count == 0) return Move(target, direction, face: face);
        if (input.Run && !Running(c)) return Move(target, to, face: face);
        // A standing attack stops a run first (pressed running it would be the running attack); a throw stops walking too
        // (R-Throw throws standing or from the first run step).
        bool stop = move.Source.Kind == MeleeMoveKind.Throw && !input.Run ? c.State is not (AnimationState.Standing or AnimationState.RunStart)
            : !input.Run && !input.Jump && Running(c);
        if (stop) return Move(target, Vector2.Zero, face: face);
        if ((move.Source.Kind == MeleeMoveKind.Attack || CompiledTechnique.IsWave(move)) && !Ready(self, input, face))
        {
            // Not yet where the press makes this move: it stands up (or settles) and turns, then presses [L].
            if (!input.Crouch && input.From != AnimationState.Crouch) _crouch = false;
            return Move(target, Vector2.Zero, face: face);
        }
        // A press is a change: a button still held from the last press is let go for a tick first.
        if (input.Kick ? self.Intent.Kick : self.Intent.Punch) return Move(target, input.Run ? to : Vector2.Zero, face: face);
        _pressTick = _tick;
        _pressTransitions = c.Transitions;
        var intent = Move(target, input.Run ? to : direction, face: face, crouch: input.Crouch);
        return intent with { Punch = !input.Kick, Kick = input.Kick };
    }

    /// <summary>
    /// An evade: from where it starts (standing still for the rolls and jumps, running for the running ones) one press of
    /// crouch or jump with the evade's direction (relative to the target), then it waits for the evade to start; a press
    /// that does not take within <see cref="PressTicks"/> aborts the technique.
    /// </summary>
    private CombatIntent? Evade(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var input = move.Input!.Value;
        var c = self.Controller;
        if (_pressTransitions >= 0 && c.Transitions != _pressTransitions && c.Animation.Type == input.Type) return Next();
        if (_tick - _moveStart > PressTicks) return Fail();
        Activity = $"{t.Name} #{MoveIndex + 1}";
        var to = Direction(self, target);
        if (input.Run ? !Running(c) : CharacterController.Group(c.State) != CharacterController.Group(input.From))
            return Move(target, input.Run ? to : Vector2.Zero, face: to);   // run up, or stop first
        if (input.Crouch && self.Intent.Move.Crouch || input.Jump && self.Intent.Move.Jump)
            return Move(target, input.Run ? to : Vector2.Zero, face: to);   // a press is a change: let go for a tick
        _pressTransitions = c.Transitions;
        return Move(target, Rotate(to, MeleeKit.DirectionDegrees(input.Direction)), face: to, crouch: input.Crouch, jump: input.Jump);
    }

    /// <summary>
    /// A maneuver. RandomStop aborts the technique by its chance. The others last their duration (seconds × 60 ticks),
    /// counted from when no attack of the AI's plays and it is on the floor: Pause stands, Taunt presses the taunt,
    /// Crouch and Jump hold their key; Advance runs in until nearer than max(min range − threshold, 8), Retreat backs off
    /// until farther than min(max range + threshold, 75), a circle sidesteps around the target until (actions only)
    /// it leaves the circle's angle band. A moving maneuver whose way is not walkable aborts the technique.
    /// </summary>
    private CombatIntent? Maneuver(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var m = move.Source;
        string name = m.Name;
        if (name == "RandomStop") return _random.NextDouble() * 100 < m.P0 ? Fail() : Next();
        if (move.Input is { From: AnimationState.FallenBack } getUp) return GetUp(self, target, t, getUp);
        var c = self.Controller;
        if (_maneuverEnd < 0)
        {
            if (c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowSource) || !c.OnFloor)
            {
                Activity = "recover";
                return Stand(target);
            }
            _maneuverEnd = _tick + (int)MathF.Round(m.P0 * 60);
            if (name == "Taunt") Taunted?.Invoke();
        }
        if (_tick >= _maneuverEnd) return Next();
        var to = Direction(self, target);
        float distance = Vector2.Distance(self.Ground, target.Ground);
        Activity = name switch
        {
            "CircleLeft" => "circle left",
            "CircleRight" => "circle right",
            "RandomStop" => "random stop",
            _ => name.ToLowerInvariant(),
        };
        switch (name)
        {
            case "Taunt":
                return Stand(target) with { Taunt = true };
            case "Crouch":
                return Move(target, Vector2.Zero, face: to, crouch: true);
            case "Jump":
                return Move(target, Vector2.Zero, face: to, jump: true);
            case "Advance":
                if (distance < Math.Max(m.P1 - m.P2, MinRange)) return Next();
                return Clear(self, to, LocalMoveDistance) ? Move(target, to, face: to) : Fail();
            case "Retreat":
                if (distance > Math.Min(m.P1 + m.P2, MaxRetreat)) return Next();
                return Clear(self, -to, LocalMoveDistance) ? Move(target, -to, face: to) : Fail();
            case "CircleLeft" or "CircleRight":
                bool left = name == "CircleLeft";
                if (t.List == MeleeList.Action && MeleeChooser.Maneuvers(t, MeleeSituation.Of(self, target, true, _tick)) <= 0) return Next();
                return Circles(self, target, left) ? Move(target, Rotate(to, left ? 90 : -90), face: to) : Fail();
            default:   // Pause; the get-ups standing
                return Stand(target);
        }
    }

    /// <summary>The BarabasWave maneuver: within its max range the heavy kick is pressed like any attack; beyond it the technique ends unswung.</summary>
    private CombatIntent? Wave(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        if (_pressTransitions < 0 && Vector2.Distance(self.Ground, target.Ground) > move.Source.P0 + SparringBrain.TargetRadius) return Fail();
        return Press(self, target, t, move);
    }

    /// <summary>
    /// A get-up maneuver (GetUpForward, GetUpBackward, GetUpRollLeft/Right): its direction relative to its own facing
    /// while it lies, until that get-up starts.
    /// </summary>
    private CombatIntent? GetUp(Fighter self, Fighter target, CompiledTechnique t, MeleeInput input)
    {
        var c = self.Controller;
        if (_pressTransitions >= 0 && c.Transitions != _pressTransitions && c.Animation.Type == input.Type) return Next();
        if (_tick - _moveStart > PressTicks) return Fail();
        if (_pressTransitions < 0) _pressTransitions = c.Transitions;
        Activity = $"{t.Name} #{MoveIndex + 1}";
        return Move(target, Rotate(self.Forward, MeleeKit.DirectionDegrees(input.Direction)));
    }

    /// <summary>The move is done: the next one starts (this tick), or the technique ends after its last.</summary>
    private CombatIntent? Next()
    {
        MoveIndex++;
        if (MoveIndex >= Current!.Moves.Count) End();
        else StartMove();
        return null;
    }

    /// <summary>The move failed: the technique is aborted.</summary>
    private CombatIntent? Fail()
    {
        Abort();
        return null;
    }

    private void StartMove()
    {
        _moveStart = _tick;
        _pressTick = -1;
        _pressTransitions = -1;
        _maneuverEnd = -1;
    }

    private void End()
    {
        Current = null;
        MoveIndex = 0;
        _crouch = false;
        StartMove();
    }

    /// <summary>Its own attack or throw still plays (or waits in the input buffer), or it is in the air.</summary>
    private static bool Busy(Fighter self)
    {
        var c = self.Controller;
        return c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowSource) || !c.OnFloor
               || self.Attacks.LastAttack is not null || self.Attacks.Pending is not null;
    }

    /// <summary>Whether a move is a position move that jumps (JumpUp, JumpForward, RunJump*).</summary>
    private static bool JumpPosition(CompiledMove m) =>
        m.Source.Kind == MeleeMoveKind.Position && MeleeMoveTable.IsPosition(m.Source.Type, out _, out _, out _, out bool jump) && jump;

    /// <summary>A direction attack starts only this close to the facing that puts the target on its side (degrees; the original's 15 [L]).</summary>
    public const float StartAttackDegrees = 15;

    /// <summary>
    /// Whether pressing a standing or crouched attack now launches the intended move (final review I1): the AI stands
    /// (or walks) for a standing attack, crouches fully for a crouched one, is in the crouch start for a rising one,
    /// lies on the floor for a get-up attack; a
    /// side or back attack waits until the AI faces within <see cref="StartAttackDegrees"/> of <paramref name="face"/>;
    /// and R-AttackInput turns the press into the move's type. Not asked while an attack of its own plays (the press is
    /// buffered, R-Buffer) or for combo steps and running and jump attacks, which have their own conditions.
    /// </summary>
    private static bool Ready(Fighter self, MeleeInput input, Vector2 face)
    {
        var c = self.Controller;
        if (input.Combo || input.Run || input.Jump || c.Animation.IsAttack || self.Attacks.LastAttack is not null) return true;
        bool state = input.From switch
        {
            AnimationState.Crouch => c.State == AnimationState.Crouch,
            AnimationState.CrouchStart => c.State == AnimationState.CrouchStart,
            AnimationState.Standing => CharacterController.Group(c.State) is G.Standing or G.Walking || (input.Crouch && c.State == AnimationState.Crouch),
            var from => CharacterController.Group(c.State) == CharacterController.Group(from),   // the get-up attacks lying down
        };
        if (!state) return false;
        if (input.Direction is MoveDirection.Back or MoveDirection.Left or MoveDirection.Right)
        {
            float off = MathF.Abs(MathF.IEEERemainder(c.Facing - MathF.Atan2(face.X, face.Y), 2 * MathF.PI)) * 180 / MathF.PI;
            if (off > StartAttackDegrees) return false;
        }
        return AttackInput.Basic(c.State, new AttackPress(input.Kick, input.Direction, input.Crouch, 0)) == input.Type;
    }

    private static bool Running(CharacterController c) =>
        CharacterController.Group(c.State) is G.Running or G.RunningBack or G.Sidestepping;

    /// <summary>The move started what it pressed for: the attack's type, or for a throw a throw of the named side's type.</summary>
    private static bool Launched(MoveAnimation a, CompiledMove move, MeleeInput input) =>
        a.Type == input.Type && (move.Source.Kind != MeleeMoveKind.Throw || a.Has(AnimationFlags.ThrowSource));

    /// <summary>How much run-in the technique's first damaging move still needs (≤ 0: in reach), as the connect test judges it.</summary>
    private static float Gap(Fighter self, Fighter target, CompiledTechnique t)
    {
        var s = MeleeSituation.Of(self, target, true, 0);
        return s.Distance - s.ClosingSpeed * t.FirstActiveFrame - t.IdealRange;
    }

    /// <summary>
    /// Whether every local move of <paramref name="t"/> has ground now: closing in towards the target (up to
    /// <see cref="LocalMoveDistance"/>), advancing, retreating, circling (along the arc), and evades (to where their root
    /// motion ends).
    /// </summary>
    private bool GroundAllows(CompiledTechnique t, Fighter self, Fighter target)
    {
        if (Ground is null) return true;
        var to = Direction(self, target);
        foreach (var move in t.Moves)
        {
            var m = move.Source;
            bool ok = m.Kind switch
            {
                MeleeMoveKind.Position when MeleeMoveTable.IsPosition(m.Type, out _, out _, out bool crouch, out bool jump) && !crouch && !jump
                                             && m.Name != "Stand" && t.FirstDamagingMove > 0 =>
                    Clear(self, to, Math.Clamp(Gap(self, target, t), 1, LocalMoveDistance)),
                MeleeMoveKind.Maneuver => m.Name switch
                {
                    "Advance" => Clear(self, to, LocalMoveDistance),
                    "Retreat" => Clear(self, -to, LocalMoveDistance),
                    "CircleLeft" => Circles(self, target, true),
                    "CircleRight" => Circles(self, target, false),
                    _ => true,
                },
                MeleeMoveKind.Evade when move.Animation is { } a => Clear(self, Rotate(to, MeleeKit.DirectionDegrees(move.Input!.Value.Direction)),
                    MathF.Max(a.Velocities.Aggregate(Vector2.Zero, (sum, v) => sum + v).Length(), 1)),
                _ => true,
            };
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>How far ahead a jump technique wants ground to land on (units; ours: a run jump covers about this).</summary>
    public const float JumpLanding = 30;

    /// <summary>The ground allows a straight step of <paramref name="length"/> along the world direction <paramref name="direction"/>.</summary>
    private bool Clear(Fighter self, Vector2 direction, float length)
    {
        if (Ground is null) return true;
        var to = self.Position + new Vector3(direction.X, 0, direction.Y) * length;
        return Ground.Walkable(self, self.Position, to);
    }

    /// <summary>
    /// The ground allows circling <see cref="LocalMoveDistance"/> around the target at the present distance, as
    /// <see cref="MeleeGround.CircleSteps"/> straight steps along the arc. Circling left (the AI's own left, facing the
    /// target) turns the target-to-AI offset clockwise.
    /// </summary>
    private bool Circles(Fighter self, Fighter target, bool left)
    {
        if (Ground is null) return true;
        var offset = self.Ground - target.Ground;
        float radius = offset.Length();
        if (radius < 1e-3f) return true;
        float step = LocalMoveDistance / radius / MeleeGround.CircleSteps * 180 / MathF.PI * (left ? -1 : 1);
        var from = self.Position;
        for (int i = 1; i <= MeleeGround.CircleSteps; i++)
        {
            var point = target.Ground + Rotate(offset, step * i);
            var to = new Vector3(point.X, from.Y, point.Y);
            if (!Ground.Walkable(self, from, to)) return false;
            from = to;
        }
        return true;
    }

    /// <summary>The unit world direction to the target (its facing when they stand on one spot).</summary>
    private static Vector2 Direction(Fighter self, Fighter target)
    {
        var to = target.Ground - self.Ground;
        return to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : self.Forward;
    }

    /// <summary>
    /// The facing that puts the target on <paramref name="side"/>: towards it for forward (and none), away for back,
    /// a quarter turn for left and right.
    /// </summary>
    private static Vector2 Face(Vector2 toTarget, MoveDirection side) => Rotate(toTarget, -MeleeKit.DirectionDegrees(side));

    /// <summary>Turns a world direction by <paramref name="degrees"/> towards the left (our facing angles: (sin a, cos a), + to the left).</summary>
    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * MathF.PI / 180, c = MathF.Cos(r), s = MathF.Sin(r);
        return new Vector2(v.X * c + v.Y * s, v.Y * c - v.X * s);
    }

    /// <summary>Standing still facing the target (crouched while a crouching position holds).</summary>
    private CombatIntent Stand(Fighter target) => Move(target, Vector2.Zero);

    /// <summary>Moving along the world <paramref name="direction"/> facing <paramref name="face"/> (else the target); crouch also while a crouching position holds.</summary>
    private CombatIntent Move(Fighter target, Vector2 direction, bool walk = false, Vector2? face = null, bool crouch = false,
        bool jump = false) =>
        new(new MovementIntent(direction, Walk: walk, Crouch: crouch || _crouch, Jump: jump, Face: face), Target: target);
}
