using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Simulation;

/// <summary>What a fighter is made of: its animations, combat numbers and controller settings.</summary>
public sealed class FighterSetup
{
    public required string Name { get; init; }
    public required MovementSet Moves { get; init; }
    public CombatStats Stats { get; init; } = CombatStats.Konoko;
    public ControllerSettings Settings { get; init; } = new();

    /// <summary>Weapon hand, damage factors, AI weapon skills and body materials (R-Grip, particles.md §6.1).</summary>
    public ShooterStats Shooter { get; init; } = ShooterStats.Default;

    /// <summary>The aiming screens that bend the pose toward the aim (weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings, Shooter = c.Shooter, Screens = c.Screens,
        Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale),
    };
}

/// <summary>
/// One character in a <see cref="CombatWorld"/> (spec §3.1): a movement controller plus health, team, brain and the
/// combat state the world's rules keep. Positions are feet positions in Oni units.
/// </summary>
public sealed class Fighter
{
    internal Fighter(CombatWorld world, int id, FighterSetup setup, CharacterController controller, IBrain brain, int team, int health)
    {
        World = world;
        Id = id;
        Setup = setup;
        Controller = controller;
        Brain = brain;
        Team = team;
        Health = MaxHealth = health;
        Attacks = new AttackControl(this);
    }

    public CombatWorld World { get; }

    /// <summary>Unique within its world, in spawn order.</summary>
    public int Id { get; }
    public FighterSetup Setup { get; }
    public string Name => Setup.Name;
    public CombatStats Stats => Setup.Stats;
    public CharacterController Controller { get; }
    public MovementSet Moves => Controller.Moves;
    public IHitShape Shape => Setup.Shape;
    public IBrain Brain { get; set; }

    /// <summary>Fighters of the same team never attack each other on purpose (brains use it; hits ignore it).</summary>
    public int Team { get; }

    public int Health { get; internal set; }
    public int MaxHealth { get; }
    public bool Alive => Health > 0;

    /// <summary>Punch and kick presses, combos and pauses.</summary>
    public AttackControl Attacks { get; }

    /// <summary>The last hit this fighter dealt or took, for the overlay and the hit flash.</summary>
    public HitEvent? LastHit { get; internal set; }

    /// <summary>The intent of the last tick, and the target it named (living, not itself).</summary>
    public CombatIntent Intent { get; private set; }
    public Fighter? Target { get; private set; }

    public Vector3 Position => Controller.Position;
    public float Facing => Controller.Facing;
    public Vector2 Ground => new(Position.X, Position.Z);
    public Vector2 Forward => new(MathF.Sin(Facing), MathF.Cos(Facing));

    /// <summary>
    /// R-FallenOnce: she has taken her one hit while lying down. Further hits count as blocked (no damage, reaction or
    /// knockback) until she is on her feet again; a new knockdown then allows one more.
    /// </summary>
    public bool DownHitTaken { get; private set; }

    /// <summary>Combat mode lasts until this tick (fight-mode timer, combat.md §4.2); a target keeps it on.</summary>
    public bool InCombat => World.Tick < _combatUntil || Target is not null;

    /// <summary>
    /// Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death), nor does a thrown
    /// victim until its animation ends (spec §3.1).
    /// </summary>
    public bool Collides => Alive && !Controller.Animation.Has(AnimationFlags.ThrowTarget);

    /// <summary>Who threw this fighter, while its thrown animation plays.</summary>
    public Fighter? ThrownBy => Controller.Animation.Has(AnimationFlags.ThrowTarget) ? _thrownBy : null;

    /// <summary>
    /// The bone spheres of this tick's pose (R-HitTest), posed once after the characters moved and pushed apart, for the
    /// particles' character sweeps (R-PartCollide).
    /// </summary>
    internal ReadOnlySpan<Sphere> HitSpheres()
    {
        if (!_spheresPosed)
        {
            Shape.Spheres(Controller, _spheres);
            _spheresPosed = true;
        }
        return _spheres;
    }

    /// <summary>The characters have moved this tick: the bone spheres are posed anew when next asked for.</summary>
    internal void Moved() => _spheresPosed = false;

    /// <summary>The horizontal direction from this fighter to <paramref name="other"/> (not normalised).</summary>
    public Vector2 Toward(Fighter other) => other.Ground - Ground;

    /// <summary>Angle (radians, 0..π) between this fighter's facing and the direction to <paramref name="other"/>.</summary>
    public float BearingTo(Fighter other)
    {
        var to = Toward(other);
        if (to.LengthSquared() < 1e-8f) return 0;
        return MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(to), Forward), -1, 1));
    }

    private MovementIntent _move;
    private readonly Sphere[] _spheres = new Sphere[Bones.Count];
    private bool _spheresPosed;
    private int _combatUntil;
    private int _staggerUntil = -1;
    private readonly List<(Vector2 Direction, float Distance, int Tick)> _knocks = new();
    private Fighter? _thrownBy;
    private Vector2 _slide;
    private int _slideTicks, _selfDamageTransitions = -1, _selfDamageFrame = -1;

    /// <summary>First phase of a tick: take the intent (facing the target when it has one) and serve attack input.</summary>
    internal void Prepare(CombatIntent intent)
    {
        if (!Alive) intent = CombatIntent.None;
        // R-Stagger: when the stagger time is up she returns to standing, cutting a longer stagger animation.
        if (World.Tick == _staggerUntil && Controller.Animation.Type is T.Stagger or T.StaggerBehind)
            Controller.TryStart(T.Stand, S.Standing, force: true);
        if (DownHitTaken && Reactions.StanceOf(Controller) != Stance.Fallen) DownHitTaken = false;
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        _move = intent.Move;
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
        Controller.InCombat = InCombat;
        Attacks.Update(intent, _move);
        if (intent.Guard && Alive && !Controller.Animation.IsAttack)
        {
            // Hold the block up: start it where the state has one, then keep its loop going for another tick.
            if (CharacterController.Group(Controller.State) != CharacterController.StateGroup.Blocking) Controller.TryStart(T.Block);
            if (CharacterController.Group(Controller.State) == CharacterController.StateGroup.Blocking && Controller.HoldTicks <= 1)
                Controller.Hold(1, T.Block);
        }
    }

    /// <summary>Second phase: the controller moves the fighter through the level.</summary>
    internal void Move()
    {
        Controller.Step(_move, World.Level);
        if (_slideTicks > 0)
        {
            _slideTicks--;
            Controller.Push(_slide, World.Level);   // R-ThrowPlace: the victim slides to its spot over the blend
        }
        // R-Knockback: K units along the push, over 8 ticks with linearly falling speed (K·(15 − 2i)/64 on tick i).
        for (int i = _knocks.Count - 1; i >= 0; i--)
        {
            var (direction, distance, start) = _knocks[i];
            int k = World.Tick - start;
            Controller.Push(direction * (distance * (15 - 2 * k) / 64f), World.Level);
            if (k >= 7) _knocks.RemoveAt(i);
        }
    }

    /// <summary>
    /// Thrown (R-ThrowPlace): the target animation (from the thrower's collection) starts at once, facing the thrower's
    /// facing plus the throw's angle, and the victim slides to its start spot over the blend.
    /// </summary>
    internal void BeThrown(Fighter thrower, MoveChoice target, float facing, Vector3 spot)
    {
        Attacks.Break();
        Controller.Hold(0);
        Controller.LandAs = null;
        _knocks.Clear();
        _staggerUntil = -1;
        int blend = MovementSet.BlendLength(target, Controller.Animation);
        Controller.Play(target.Animation, blend);
        Controller.SetFacing(facing);
        _thrownBy = thrower;
        _slideTicks = Math.Max(1, blend);
        _slide = new Vector2(spot.X - Position.X, spot.Z - Position.Z) / _slideTicks;
        EnterCombat();
    }

    /// <summary>
    /// Throw damage is in the victim's own animation (combat.md §8): each self-damage entry hurts once, on its frame.
    /// Returns the damage dealt this tick (0 when none).
    /// </summary>
    internal int ApplySelfDamage()
    {
        var a = Controller.Animation;
        int frame = Controller.PoseFrame;
        if (a.SelfDamage.Count == 0 || !Alive) return 0;
        if (Controller.Transitions == _selfDamageTransitions && frame == _selfDamageFrame) return 0;
        _selfDamageTransitions = Controller.Transitions;
        _selfDamageFrame = frame;
        int total = 0;
        foreach (var entry in a.SelfDamage)
            if (entry.Frame == frame) total += entry.Damage;
        total = Math.Min(total, Health);
        if (total == 0) return 0;
        Health -= total;
        EnterCombat();
        if (!Alive)
        {
            Attacks.Break();
            Controller.Hold(int.MaxValue);   // R-Death: the throw goes on and she stays down
        }
        return total;
    }

    /// <summary>Takes or deals damage: combat mode for the class's fight-mode time.</summary>
    internal void EnterCombat() => _combatUntil = World.Tick + Stats.FightModeTicks;

    /// <summary>Starts a knockback of <paramref name="distance"/> units away from <paramref name="from"/> on the next 8 ticks.</summary>
    internal void Knock(Fighter from, float distance)
    {
        var away = from.Toward(this);
        if (distance <= 0 || away.LengthSquared() < 1e-8f) return;
        _knocks.Add((Vector2.Normalize(away), distance, World.Tick + 1));
    }

    /// <summary>
    /// An unblocked hit (combat.md §4.2, R-React): damage and knockback, then the reaction for the stance it found her in;
    /// at zero health she dies (R-Death). Returns the damage dealt and the reaction animation's type, if one started.
    /// </summary>
    internal (int Damage, T? Reaction) TakeHit(Fighter attacker, TramAttack part)
    {
        var stance = Reactions.StanceOf(Controller);
        bool behind = Reactions.FromBehind(this, attacker);
        int damage = Math.Min(part.Damage, Health);
        Health -= damage;
        EnterCombat();
        attacker.EnterCombat();
        if (stance == Stance.Thrown) return (damage, null);   // R-ThrowHit: the throw goes on
        Knock(attacker, part.Knockback);
        Attacks.Break();
        var type = Stats.KnockdownResistant ? Reactions.Light(part.HitType) : part.HitType;
        if (!Alive) return (damage, Die(type, behind, stance));
        bool knockdown = Reactions.IsKnockdown(type);
        switch (stance)
        {
            case Stance.Airborne:
                // R-AirHit / R-AirKD: no reaction in the air; a knockdown turns the landing into one.
                if (knockdown) Controller.LandAs = (behind ? Reactions.Behind(type) : type, S.Standing);
                return (damage, null);
            case Stance.Fallen:
                DownHitTaken = true;
                return (damage, React(T.HitFallen, false, FallenState(), part.HitLength));
            case Stance.Crouching when !knockdown:
                return (damage, React(T.HitCrouch, false, S.Crouch, part.HitLength));
        }
        if (knockdown) return (damage, React(type, behind, S.Standing, null));
        if (part.HitLength > Reactions.StaggerHitLength) return (damage, Stagger(behind, Math.Max(Reactions.MinimumStagger, (int)part.HitLength)));
        return (damage, React(type, behind, S.Standing, part.HitLength));
    }

    /// <summary>
    /// A blocked hit (R-Block, R-Half, R-BlockPush): no damage unless the part deals half damage when blocked, half the
    /// knockback, then the block from the current state held for the part's stun length, or a stagger for its stagger
    /// length when it has one. Half damage can still kill (then she dies as from a hit).
    /// </summary>
    internal (int Damage, T? Reaction) BlockHit(Fighter attacker, TramAttack part)
    {
        int damage = (part.Flags & AttackFlags.HalfDamage) != 0 ? Math.Min(part.Damage / 2, Health) : 0;
        Health -= damage;
        EnterCombat();
        attacker.EnterCombat();
        Knock(attacker, part.Knockback / 2);
        Attacks.Break();
        if (!Alive) return (damage, Die(part.HitType, false, Reactions.StanceOf(Controller)));
        if (part.StaggerLength > 0) return (damage, Stagger(false, part.StaggerLength));
        var block = React(T.Block, false, Controller.State, null);
        if (block is not null) Controller.Hold(Math.Max(1, (int)part.StunLength), T.Block);
        return (damage, block);
    }

    /// <summary>R-ForceReaction: the reaction replaces the current animation through any atomic range; hit stun ends after <paramref name="stun"/> ticks.</summary>
    private T? React(T type, bool behind, S from, int? stun)
    {
        foreach (var candidate in Reactions.Candidates(type, behind))
        {
            if (Controller.TryStart(candidate, from, force: true) is not { } started) continue;
            Controller.Hold(0);
            _staggerUntil = -1;
            if (stun is { } ticks) Controller.ReleaseAtomicAt(ticks);
            return started.Animation.Type;
        }
        return null;
    }

    /// <summary>R-Stagger: the stagger animation, with no input for <paramref name="ticks"/> ticks.</summary>
    private T? Stagger(bool behind, int ticks)
    {
        var started = React(T.Stagger, behind, S.Standing, null);
        if (started is null) return null;
        Controller.Hold(ticks);
        _staggerUntil = World.Tick + ticks;
        return started;
    }

    /// <summary>
    /// R-Death: no melee death animation exists. Standing or crouching, the knockdown of the hit's zone plays; lying
    /// down, the fallen hit; in the air, the dead landing. She then stays down for good.
    /// </summary>
    private T? Die(T type, bool behind, Stance stance)
    {
        Attacks.Break();
        T? reaction = stance switch
        {
            Stance.Airborne => null,
            Stance.Fallen => React(T.HitFallen, false, FallenState(), null),
            Stance.Thrown => null,
            _ => React(Reactions.Heavy(type), behind, S.Standing, null),
        };
        if (stance == Stance.Airborne) Controller.LandAs = (T.LandDead, null);
        Controller.Hold(int.MaxValue);
        _knocks.Clear();
        return reaction;
    }

    /// <summary>The fallen state she lies in (or is getting up from).</summary>
    private S FallenState() =>
        Controller.Animation.FromState is S.FallenBack or S.FallenFront ? Controller.Animation.FromState : Controller.State;

    public override string ToString() => $"{Name}#{Id}";
}
