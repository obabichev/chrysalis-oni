using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Simulation;

/// <summary>
/// What a fighter is made of: its animations, combat numbers and controller settings. A record, so a changed copy
/// (<c>setup with { … }</c>) keeps every other field.
/// </summary>
public sealed record FighterSetup
{
    public required string Name { get; init; }
    public required MovementSet Moves { get; init; }
    public CombatStats Stats { get; init; } = CombatStats.Konoko;
    public ControllerSettings Settings { get; init; } = new();

    /// <summary>Weapon hand, damage factors, AI weapon skills and body materials (R-Grip, particles.md §6.1).</summary>
    public ShooterStats Shooter { get; init; } = ShooterStats.Default;

    /// <summary>The aiming screens that bend the pose toward the aim (weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The class's AI block (ai.md §1.2): what its AI sees, hears and remembers.</summary>
    public OnccAi Ai { get; init; } = OnccAi.Default;

    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    /// <summary>The class's melee impacts and animation particles (R-MeleeImpact, R-AnimParticles).</summary>
    public CharacterEffects Effects { get; init; } = CharacterEffects.None;

    /// <summary>The class's death particle and body delete delay (R-DeathParticle).</summary>
    public OnccDeath Death { get; init; } = OnccDeath.None;

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings, Shooter = c.Shooter, Screens = c.Screens,
        Ai = c.Ai, Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale), Effects = c.Effects,
        Death = c.Death,
    };
}

/// <summary>
/// One character in a <see cref="CombatWorld"/> (spec §3.1): a movement controller plus health, team, brain and the
/// combat state the world's rules keep. Positions are feet positions in Oni units.
/// </summary>
public sealed partial class Fighter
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

    /// <summary>
    /// A brain that thinks instead of <see cref="Brain"/> while set: a film's recorded input (R-FILM-INPUT). The
    /// fighter's own brain is left as it is, suspended.
    /// </summary>
    public IBrain? Driver { get; set; }

    /// <summary>
    /// Oni's team number (R-Teams, <see cref="Teams"/>): melee lands only on non-friends, brains fight hostiles. Scripts
    /// change it (<c>chr_changeteam</c>).
    /// </summary>
    public int Team { get; set; }

    /// <summary>
    /// The per-hit block roll (combat.md §5 "The AI's block roll"; the original's block function [L]): asked with the
    /// attacker only when R-Block would block a landing part; false turns the block into a hit. Null (the player,
    /// sparring partners): the stance alone decides.
    /// </summary>
    public Func<Fighter, bool>? BlockFilter { get; set; }

    /// <summary><c>chr_invincible</c>: hits, knockback and reactions as usual, but no damage and no hurt event (R-Hurt).</summary>
    public bool Invincible { get; set; }

    /// <summary>
    /// Ours (the user's decision, modern; level-completion.md §4): asked of every blow and shot before her shields; true: it
    /// takes no health and wears no shield. The level world sets it on Konoko for while she has no control. Falls and
    /// scripted damage are not asked: a script may still mean to hurt her. Reactions and knockback go on.
    /// </summary>
    public Func<bool>? Spared { get; set; }

    /// <summary><c>chr_unkillable</c>, or the placement's flag unless R-NoEndlessFight frees it: lethal damage leaves 1 health and raises Defeated (once per character).</summary>
    public bool Unkillable { get; set; }

    /// <summary>
    /// <c>chr_unstoppable</c> (assumed from the name and its uses: cutscene actors, the roof's super ninjas): hits and shots
    /// still hurt and can kill, but cause no knockback, no hit reaction (flinch, stagger, stun, knockdown, blow-up) and
    /// break no attack or reload; she cannot be thrown.
    /// </summary>
    public bool Unstoppable { get; set; }

    /// <summary>
    /// <c>chr_weapon_immune</c>: shots from a weapon (a particle with a shooter, <see cref="ShotDamage.FromWeapon"/>) do
    /// nothing to her; melee, environment particles and scripts still hurt.
    /// </summary>
    public bool WeaponImmune { get; set; }

    /// <summary>
    /// <c>chr_boss_shield</c> (R-BossShield): she takes (1 − the class's BossShieldProtectAmount) of every hit and shot,
    /// except during an animation flagged DisableShield.
    /// </summary>
    public bool BossShield { get; set; }

    /// <summary><c>chr_super</c> (R-Daodan): a Daodan amount the scripts set, whatever her health and class.</summary>
    public float ScriptedSuper { get; set; }

    /// <summary>The boss shield protects her right now (R-BossShield).</summary>
    public bool BossShieldUp => BossShield && !Controller.Animation.Has(AnimationFlags.DisableShield);

    /// <summary>
    /// R-Daodan: how far into Daodan mode she is, 0 to 1: <see cref="ScriptedSuper"/>, or for a class with Daodan powers
    /// the over-health (health / maximum − 1). The super particles read it (R-SuperParticle).
    /// </summary>
    public float SuperAmount => !Alive ? 0 : MathF.Max(Math.Clamp(ScriptedSuper, 0, 1),
        Stats.Daodan ? Math.Clamp(Health / (float)Math.Max(1, MaxHealth) - 1, 0, 1) : 0);

    /// <summary>
    /// R-Daodan: what her melee damage is multiplied by: 1 outside Daodan mode, in it from <see cref="OverhealthMinDamage"/>
    /// up to <see cref="OverhealthMaxDamage"/> at full amount (ONGS).
    /// </summary>
    public float MeleeDamageScale => SuperAmount is var amount && amount <= 0 ? 1 : OverhealthMinDamage + (OverhealthMaxDamage - OverhealthMinDamage) * amount;

    /// <summary>The world tick a force or boss shield last took something, for the shield's flash (R-Shield, R-BossShield).</summary>
    public int ShieldHitAt { get; private set; } = int.MinValue;

    /// <summary>
    /// R-Cloak: ticks since the phase cloak last showed her (taking it, or touching anyone: a blow given or taken, a shot, a
    /// bump); 0 without a cloak.
    /// </summary>
    public int CloakedFor { get; private set; }

    /// <summary>R-Cloak (ai.md §2.1): AIs do not see her, she has been invisible for <see cref="CloakHideTicks"/> ticks.</summary>
    public bool Unseen => Alive && Inventory.Cloaks > 0 && CloakedFor >= CloakHideTicks;

    /// <summary>
    /// <c>chr_death_lock</c> (R-Death): she still dies (die event, weapon drop, death animation) but her body never leaves
    /// the world (it never enters the corpse ring); <see cref="SetHealth"/> above 0 brings her back.
    /// </summary>
    public bool DeathLocked { get; set; }

    /// <summary><c>chr_shadow name 0</c>: the character casts no blob shadow. Only the view reads it: not part of the state hash.</summary>
    public bool ShadowOff { get; set; }

    /// <summary><c>chr_nocollision</c>: no collision with other characters, nor with the level (R-NoCollision, <see cref="CharacterController.PassThrough"/>).</summary>
    public bool NoCollision { get; set; }

    /// <summary>R-Hurt: her first damage while not invincible has raised Hurt (never reset, not even by a revive).</summary>
    public bool HurtFired { get; private set; }

    /// <summary>R-Hurt: lethal damage while unkillable has raised Defeated (once per character).</summary>
    public bool DefeatedFired { get; private set; }

    /// <summary>The tick of the last blow, block or shot that reached her, whatever it did (R-BarabasHeal's quiet clock).</summary>
    public int LastStruck { get; internal set; } = -1_000_000;

    public int Health { get; internal set; }
    public int MaxHealth { get; }
    public bool Alive => Health > 0;

    /// <summary>Punch and kick presses, combos and pauses.</summary>
    public AttackControl Attacks { get; }

    /// <summary>The last hit this fighter dealt or took, for the overlay and the hit flash.</summary>
    public HitEvent? LastHit { get; internal set; }

    /// <summary>The last shot this fighter took or whose damage owner it was, for the overlay and the hit flash.</summary>
    public ShotEvent? LastShot { get; internal set; }

    /// <summary>The tick of the last gunshot health flash on this fighter (R-HealthFlash).</summary>
    internal int? LastShotFlashTick { get; set; }

    /// <summary>R-KDSum: MinorKnockdown shots' knockback, summed and decaying every tick.</summary>
    public float KnockdownSum { get; private set; }

    /// <summary>The weapon she carries (one at a time, drawn or holstered), null when unarmed.</summary>
    public Weapon? Weapon { get; private set; }

    /// <summary>She carries a weapon but it is put away: unarmed animations and melee (R-Holster).</summary>
    public bool Holstered { get; private set; }

    /// <summary>A weapon is drawn: the armed varient, the trigger fires it.</summary>
    public bool Armed => Weapon is not null && !Holstered;

    /// <summary>The fist bone her weapon sits in (R-Grip; the other hand's for ninjabot); meaningful while she has one.</summary>
    public int HandBone => _handBone;

    /// <summary>Spare clips and cells, hypos, shields and cloaks (R-Inventory).</summary>
    public Inventory Inventory { get; } = new();

    /// <summary>
    /// Health a used hypo still has to give (R-Hypo): one point, then a pause of <see cref="HypoTicks"/> ticks, below the
    /// maximum; one point every tick above it, up to <see cref="MaxOverhealth"/> × the maximum. Damage takes
    /// <see cref="HurtHypoScale"/> × itself from it; death clears it.
    /// </summary>
    public int PendingHypo { get; private set; }

    /// <summary>
    /// A script holds the weapon in its holster (<c>chr_forceholster c 1</c>): it cannot be drawn until released; the
    /// player's own draw key releases it (R-PlayerDraw).
    /// </summary>
    public bool HolsterForced { get; private set; }

    /// <summary>
    /// R-WaitPickup (ours): the type of the last pickup she started (or the one a slide or roll took the place of) and
    /// the tick; <c>chr_wait_animtype</c> counts a pistol or rifle pickup for <see cref="PickupWaitGraceTicks"/> ticks after.
    /// </summary>
    public AnimationType? LastPickupType { get; private set; }

    /// <inheritdoc cref="LastPickupType"/>
    public int LastPickupTick { get; private set; } = -1;

    /// <summary>
    /// R-WaitPickup: how long a pickup still counts for a <c>chr_wait_animtype</c> that starts after it (3 s). Level 1's
    /// pistol lesson spawns the pistol, then waits about a second before it starts waiting for the pickup: a player
    /// quick enough to take it in that second would otherwise leave the lesson waiting for ever (the weapon dial hidden,
    /// the range shut).
    /// </summary>
    public const int PickupWaitGraceTicks = 180;

    /// <summary>R-Hypo: the pause after each point of hypo healing below the maximum (ONCC 0x064 HypoRegenerationRate: 6 in every class of both sets [D]).</summary>
    public const int HypoTicks = 6;

    /// <summary>R-Hypo: damage taken removes this many times itself from the hypo still to heal [L].</summary>
    public const float HurtHypoScale = 2.5f;

    /// <summary>R-Hypo: one hypo gives this fraction of the maximum health (ONGS NormalHypoStrength [D]).</summary>
    public const float HypoStrength = 0.25f;

    /// <summary>R-Hypo: above the maximum a hypo gives this fraction instead (ONGS OverhealthHypoStrength [D]).</summary>
    public const float OverhealthHypoStrength = 1f;

    /// <summary>R-Hypo: health never rises above this × the maximum (ONGS MaxOverhealthFactor [D]).</summary>
    public const float MaxOverhealth = 2f;

    /// <summary>R-Daodan: melee damage × this at the start of Daodan mode and at its full amount (ONGS 0x14, 0x18 [D]; the use is assumed, hud.md §1.1).</summary>
    public const float OverhealthMinDamage = 1.5f, OverhealthMaxDamage = 2.3f;

    /// <summary>R-Cloak: an AI stops seeing a character invisible for this many ticks (ai.md §2.1 [L]).</summary>
    public const int CloakHideTicks = 90;

    /// <summary>R-Hypo: health above the maximum falls by one point every this many ticks once the hypo has run out [L].</summary>
    public const int OverhealthDecayTicks = 10;

    /// <summary>The point the weapon aims at (the intent's, R-AimPoint), null when none.</summary>
    public Vector3? AimPoint { get; private set; }

    /// <summary>
    /// R-AimPoint: the player's shots leave along the barrel as her pose holds it (<see cref="Barrel"/>), not toward the
    /// aim point; an AI's turn toward its aim point (R-AiAimTurn). The player is the fighter a <see cref="PlayerBrain"/>
    /// drives (the level's, or a film's).
    /// </summary>
    public bool ShootsAlongBarrel => (Driver ?? Brain) is PlayerBrain;

    /// <summary>
    /// R-Recoil: how far the last shooting phase's shots raise the player's aim for good (radians of pitch; her weapon
    /// has RecoilAffectsAiming); the host turns the camera up by it, as if the mouse had moved. 0 otherwise.
    /// </summary>
    public float AimKick { get; private set; }

    /// <summary>The drawn weapon's barrel ray now (R-AimPoint: where the player's shot would leave and go); null when none is drawn.</summary>
    public AimRay? Barrel() => Armed && Weapon is { } weapon ? weapon.Barrel(Grip()) : null;

    /// <summary>The aim relative to her facing from the weapon hand, for the aiming screens; null when not aiming a drawn weapon.</summary>
    public AimAngles? Aim { get; private set; }

    /// <summary>A reload has begun and not reached the reload overlay's action frame (R-ReloadCancel can still stop it).</summary>
    public bool Reloading => Weapon?.Phase is WeaponPhase.ReloadPause or WeaponPhase.Reloading;

    /// <summary>
    /// A trigger pulled now reaches the weapon: it is drawn, no pickup, holster or draw plays, she can use it (R-FireGate)
    /// and it is not in a reload phase (the pauses before and after included). R-SemiAuto buffers a press while not.
    /// </summary>
    public bool CanPullTrigger => TriggerConnected(CanUseWeapon())
        && Weapon!.Phase is not (WeaponPhase.ReloadPause or WeaponPhase.Reloading or WeaponPhase.AfterReload);

    /// <summary>
    /// R-ManualReload: what an empty magazine does when she pulls the trigger. Every fighter starts with
    /// <see cref="Simulation.ReloadRule.Ai"/>; the level's player gets <see cref="Simulation.ReloadRule.Manual"/>, or
    /// <see cref="Simulation.ReloadRule.Original"/> with the AutoReload setting (<see cref="LevelWorldOptions.AutoReload"/>).
    /// </summary>
    public ReloadRule ReloadRule { get; set; } = ReloadRule.Ai;

    /// <summary>
    /// R-PressWindow: how long a punch or kick press made while she is busy is kept. Every fighter starts with
    /// <see cref="Simulation.MeleeBuffer.Ai"/>; the level's player gets <see cref="Simulation.MeleeBuffer.Modern"/>, or
    /// <see cref="Simulation.MeleeBuffer.Original"/> with the OriginalMeleeBuffer setting (<see cref="LevelWorldOptions.OriginalMeleeBuffer"/>).
    /// </summary>
    public MeleeBuffer MeleeBuffer { get; set; } = MeleeBuffer.Ai;

    /// <summary>What her weapon did on the last tick (shots, a dry pull).</summary>
    public WeaponTick LastFire { get; private set; }

    /// <summary>
    /// The multiplier of her shots' Inaccurate emitter cones: 1 for the player; a sparring brain sets its class's
    /// ShootingInaccuracyMultiplier for the weapon (R-AIWeapon).
    /// </summary>
    public float Inaccuracy { get; internal set; } = 1;

    /// <summary>A pickup animation plays; the item is taken at its action frame (R-Pickup).</summary>
    public bool PickingUp => _pickup is not null;

    /// <summary>The item the next pickup press means, if in reach, instead of the nearest (an AI's run for a gun; used once).</summary>
    public WorldItem? WantedPickUp { get; set; }

    /// <summary>While her disarm throw plays: the victim whose weapon she takes at the throw's action frame (R-Disarm).</summary>
    public Fighter? Disarming { get; private set; }

    /// <summary>The weapon line of the overlay: <c>w1_tap 7/10 +2 clips</c>, then <c>reloading</c> or <c>holstered</c>; <c>unarmed</c>.</summary>
    public string WeaponState
    {
        get
        {
            if (Weapon is not { } w) return "unarmed";
            bool cells = w.Class.UsesCells;
            int spares = Inventory.Spares(cells);
            string state = $"{w.Class.Name} {w.Magazine}/{w.Class.Data.MaxShots} +{spares} {(cells ? "cells" : "clips")}";
            return Holstered ? state + " holstered" : Reloading ? state + " reloading" : state;
        }
    }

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
    /// victim until its animation ends (spec §3.1), nor one a script made non-colliding (<see cref="NoCollision"/>).
    /// </summary>
    public bool Collides => Alive && !NoCollision && !Controller.Driven && !Controller.Animation.Has(AnimationFlags.ThrowTarget);

    /// <summary>Who threw this fighter, while its thrown animation plays.</summary>
    public Fighter? ThrownBy => Controller.Animation.Has(AnimationFlags.ThrowTarget) ? _thrownBy : null;

    /// <summary>
    /// The bone spheres of this tick's pose (R-HitTest), posed once after the characters moved and pushed apart, for the
    /// particles' character sweeps (R-PartCollide). A reaction started later in the tick (a hit, a shot) does not re-pose
    /// them: they keep this tick's pose until the next tick's <see cref="Moved"/> (deterministic either way).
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
    private int _poisonedAt = int.MinValue, _poisonIn;
    private int _stunAfterStagger;
    private readonly List<(Vector2 Direction, float Distance, int Tick)> _knocks = new();
    private Fighter? _thrownBy;
    private Vector2 _slide;
    private int _slideTicks, _selfDamageTransitions = -1, _selfDamageFrame = -1;
    private int _handBone;
    private AnimationVarient _weaponVarient;
    private MoveAnimation? _reloadOverlay;
    private bool _reloadStarted, _reloadHeld, _pickUpHeld, _holsterHeld, _dropHeld, _hypoHeld, _heldEmpty, _tauntHeld;
    private int _healthAtShoot;
    private int _hypoTimer;
    private WorldItem? _pickup;
    private MoveAnimation? _pickupAnimation, _holsterAnimation;
    private int _actionTransitions;
    private bool _drawing;
    private MoveAnimation? _disarmAnimation;
    private int _disarmTransitions, _dropTransitions = -1;

    /// <summary>First phase of a tick: take the intent (facing the target when it has one) and serve attack input.</summary>
    internal void Prepare(CombatIntent intent)
    {
        if (!Alive || Controller.ScriptLocked) intent = CombatIntent.None;   // R-Animate: a locked scripted animation overrides the brain
        if (!Alive) StayDown();
        KnockdownSum *= World.Settings.KnockdownSumDecay;
        // R-Stagger: when the stagger (or stun) time is up she returns to standing, cutting a longer animation; a
        // MajorStun's stagger goes on into its stun (particles.md §6.2).
        if (World.Tick == _staggerUntil && Controller.Animation.Type is T.Stagger or T.StaggerBehind or T.Stun)
        {
            int stun = _stunAfterStagger;
            _stunAfterStagger = 0;
            if (stun <= 0 || Stun(stun) is null) Controller.TryStart(T.Stand, S.Standing, force: true);
        }
        if (DownHitTaken && Reactions.StanceOf(Controller) != Stance.Fallen) DownHitTaken = false;
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        _move = intent.Move;
        // R-Heavy (spec §7.1): with a Heavy weapon drawn (w11_ba1) she walks; no run, sprint or jump.
        if (Armed && (Weapon!.Class.Data.Flags & WeaponFlags.Heavy) != 0) _move = _move with { Walk = true, Sprint = false, Jump = false };
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
        Controller.InCombat = InCombat || !Alive;   // the dead landing and the front-down hits are Combat varient animations
        AimPoint = intent.AimPoint;
        if (intent.Reload && !_reloadHeld) TryReload();   // R-Reload
        if (intent.Drop && !_dropHeld) Drop();   // R-Drop
        if (intent.Holster && !_holsterHeld) StartHolster();   // R-Holster
        if (intent.PickUp && !_pickUpHeld) StartPickUp();   // R-Pickup
        if (intent.Hypo && !_hypoHeld && Alive)   // R-Hypo; R-ItemSounds
            World.RecordItem(new ItemEvent(this, UseHypo() ? ItemEventKind.HypoUsed
                : Inventory.Hypos <= 0 ? ItemEventKind.Refused : ItemEventKind.HealthFull));
        if (Alive)
        {
            StepHypo();
            StepCloak();
        }
        _hypoHeld = intent.Hypo;
        _reloadHeld = intent.Reload;
        _dropHeld = intent.Drop;
        _holsterHeld = intent.Holster;
        _pickUpHeld = intent.PickUp;
        Attacks.Update(intent, _move);
        if (intent.Taunt && !_tauntHeld && Alive && !Controller.Animation.IsAttack) Controller.TryStart(T.Taunt);
        _tauntHeld = intent.Taunt;
        if (intent.Guard && Alive && !Controller.Animation.IsAttack)
        {
            // Hold the block up: start it where the state has one, then keep its loop going for another tick.
            if (CharacterController.Group(Controller.State) != CharacterController.StateGroup.Blocking) Controller.TryStart(T.Block);
            if (CharacterController.Group(Controller.State) == CharacterController.StateGroup.Blocking && Controller.HoldTicks <= 1)
                Controller.Hold(1, T.Block);
        }
    }

    /// <summary>
    /// Second phase: the controller moves the fighter through the level. A resting body (<see cref="Resting"/>) is not
    /// moved, until something disturbs it.
    /// </summary>
    internal void Move()
    {
        if (Resting)
        {
            if (!Disturbed()) return;
            _stillTicks = 0;
        }
        Controller.PassThrough = NoCollision;
        Controller.Step(_move, World.Level);
        if (Controller.JustLanded && World.Settings.FallDamage) TakeFall(Controller.LastFallHeight);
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
        CountStill();
    }

    /// <summary>
    /// R-BodyRest (the original's death stages, scripted-characters.md §10): a dead body that has lain still on the floor
    /// for this many ticks stops its physics (the original then turns it into a static corpse).
    /// </summary>
    public const int RestTicks = 120;

    /// <summary>
    /// R-BodyRest: a dead body lying still on the floor for <see cref="RestTicks"/> ticks is no longer moved (its controller
    /// does not step: no collision tests, no animation frames), until it is disturbed: a knockback or slide, a throw, a
    /// script that moves, turns, animates, drives or revives it, it leaves the floor, or a piece of the level near it
    /// switches (<see cref="Wake"/>: a door, a broken pane, <c>env_show</c>).
    /// </summary>
    public bool Resting => _stillTicks >= RestTicks;

    /// <summary>R-BodyRest: the body counts its still ticks again (the level under or around it changed).</summary>
    internal void Wake() => _stillTicks = 0;

    private int _stillTicks;
    private Vector3 _restPosition;
    private float _restFacing;
    private MoveAnimation? _restAnimation;
    private int _restFrame;

    /// <summary>R-BodyRest: after a move, a dead body on the floor that did not move or turn counts a still tick.</summary>
    private void CountStill()
    {
        var c = Controller;
        bool still = !Alive && c.OnFloor && !c.Driven && !c.ScriptLocked && !c.LandingPending && _knocks.Count == 0 && _slideTicks == 0
                     && ThrownBy is null && c.Position == c.PreviousPosition && c.Facing == c.PreviousFacing
                     && CharacterController.Group(c.State) == CharacterController.StateGroup.Fallen;
        _stillTicks = still ? _stillTicks + 1 : 0;
        if (_stillTicks != RestTicks) return;
        (_restPosition, _restFacing, _restAnimation, _restFrame) = (c.Position, c.Facing, c.Animation, c.Frame);
    }

    /// <summary>R-BodyRest: something changed a resting body since it came to rest.</summary>
    private bool Disturbed()
    {
        var c = Controller;
        return Alive || !c.OnFloor || c.Driven || c.ScriptLocked || c.LandingPending || _knocks.Count > 0 || _slideTicks > 0 || ThrownBy is not null
               || c.PassThrough != NoCollision || c.Position != _restPosition || c.Facing != _restFacing || c.Animation != _restAnimation || c.Frame != _restFrame;
    }

    /// <summary>
    /// Arms her with <paramref name="weapon"/>, drawn or holstered (a weapon she held before is detached first): its slot
    /// particles join the world, owned by her, live when drawn. The weapon sits in the fist of her weapon hand (R-Grip),
    /// or of the other hand when her class has armed stands only for that one (ninjabot).
    /// </summary>
    public void Arm(Weapon weapon, bool drawn = true)
    {
        if (Weapon is { } held && held != weapon) ReleaseWeapon();
        Weapon = weapon;
        Holstered = !drawn;
        var varient = WeaponVarients.For(weapon.Class.IsRifle, Setup.Shooter.LeftHanded);
        _handBone = Setup.Shooter.WeaponHandBone;
        if (!HasArmedStand(varient) && HasArmedStand(WeaponVarients.Mirror(varient)))
        {
            varient = WeaponVarients.Mirror(varient);
            _handBone = (int)(_handBone == (int)Bone.LeftFist ? Bone.RightFist : Bone.LeftFist);
        }
        _weaponVarient = varient;
        weapon.Attach(World.Particles, this);
        weapon.SetLive(drawn);
        Controller.WeaponVarient = drawn ? varient : AnimationVarient.None;
    }

    /// <summary>Takes the weapon out of her hands (dropped, stolen, she left): any reload is cancelled, its slot particles go.</summary>
    internal Weapon? ReleaseWeapon()
    {
        if (Weapon is not { } weapon) return null;
        InterruptReload();
        weapon.Detach();
        Weapon = null;
        Holstered = false;
        _holsterAnimation = null;
        Aim = null;
        Controller.WeaponVarient = AnimationVarient.None;
        return weapon;
    }

    /// <summary>
    /// The weapon's world transform this tick (R-Grip): the weapon-hand fist of the pose without the transition blend,
    /// bent by the aiming screen toward <see cref="Aim"/> (<see cref="CharacterPoser.Frame"/>).
    /// </summary>
    public Matrix4x4 Grip() => Shape.BoneTransform(Controller, CharacterPoser.Frame(Controller, Setup.Screens, Aim), _handBone);

    /// <summary>
    /// The world's shooting phase (R-WorldOrder), after everyone moved: a DropWeapon animation started since the last
    /// check or death drops the weapon (R-Drop), the action frames are served (pickups, holster and draw, disarms), then
    /// the aim toward the intent's point, the weapon's tick at the grip (the triggers count only while it is drawn and
    /// she is on her feet), a recoil overlay per shot, an empty pull or a trigger held on an empty magazine reloading or
    /// clicking as her <see cref="ReloadRule"/> says (R-ManualReload), and the reload's overlay: started when the pause before it is over, the magazine full
    /// at its action frame (one spare spent); a jump before that cancels it (R-ReloadCancel).
    /// </summary>
    internal void Shoot()
    {
        bool hurt = Health < _healthAtShoot;
        _healthAtShoot = Health;
        DropOnStart();
        if (!Alive) DropOnDeath();
        ServeActionFrames();
        if (Weapon is not { } weapon)
        {
            Aim = null;
            LastFire = default;
            AimKick = 0;
            return;
        }
        if (Reloading && !Controller.OnFloor) InterruptReload();
        bool usable = CanUseWeapon();
        if (!usable) weapon.Interrupt();   // R-FireGate: a stun or hit cuts a burst or a warm-up at once
        if (hurt && weapon.BeamOn) weapon.Interrupt();   // R-HeldBeam: any hit, even a shot's flinch R-FireGate lets through
        bool able = TriggerConnected(usable);
        Aim = Armed && AimPoint is { } point ? AnglesTo(point) : null;
        var input = able ? new WeaponInput(Intent.Fire, Intent.AltFire) : default;
        bool player = ShootsAlongBarrel;
        weapon.RecoilRaisesAim = player && (weapon.Class.Data.Flags & WeaponFlags.RecoilAffectsAiming) != 0;
        weapon.RecoilScale = player || weapon.Class.Data.FiringModes.Count == 0 ? 1
            : 1 - Math.Clamp(Setup.Shooter.SkillFor(weapon.Class.Data.FiringModes[0]).RecoilCompensation, 0, 1);   // R-Recoil: AI
        weapon.HoldSustains = player && SustainedBeam.Applies(weapon.Class);
        LastFire = weapon.Step(input, Grip(), Armed && !player ? AimPoint : null, Inaccuracy);
        AimKick = weapon.RecoilRaisesAim ? weapon.RecoilKick : 0;
        if (LastFire.Shots > 0)
        {
            // R-Recoil: restarts each shot. R-HeldBeam: not for her beam, which leaves along the barrel (R-AimPoint) and would climb with it.
            if (!(weapon.HoldSustains && LastFire.Mode == 0)) Controller.StartOverlay(weapon.Class.Data.RecoilAnimation, OverlaySlot.Weapon);
            EnterCombat();
        }
        if (able) OnEmptyMagazine(weapon);
        if (!weapon.ReloadPauseOver) return;
        var track = Controller.Overlay(OverlaySlot.Weapon);
        if (!_reloadStarted)
        {
            _reloadStarted = true;
            _reloadOverlay = Controller.StartOverlay(weapon.Class.Data.ReloadAnimation, OverlaySlot.Weapon);
            if (_reloadOverlay is null) CompleteReload(weapon);   // a class without the overlay reloads at once
        }
        else if (track.ActionNow && track.Animation == _reloadOverlay) CompleteReload(weapon);
        else if (track.Animation != _reloadOverlay) InterruptReload();   // the overlay was replaced or cut
    }

    /// <summary>
    /// R-ManualReload: a dry pull (a press on an empty magazine) or the trigger held into an empty one starts a reload
    /// or clicks (the weapon's empty sound) as <see cref="ReloadRule"/> says.
    /// </summary>
    private void OnEmptyMagazine(Weapon weapon)
    {
        bool held = Intent.Fire && weapon.Empty && !LastFire.Dry;
        bool ranDry = held && !_heldEmpty;
        _heldEmpty = held;
        if (Reloads.Starts(ReloadRule, LastFire.Dry, held)) TryReload();
        bool spare = weapon.CanReload(Inventory.Spares(weapon.Class.UsesCells)) || Reloading;
        if (Reloads.Clicks(ReloadRule, LastFire.Dry, ranDry, spare) && weapon.Class.Data.EmptyWeaponSound is { Length: > 0 } click)
            World.Sounds?.Cue(SoundCue.Impulse(click, Grip().Translation));
    }

    /// <summary>Begins a reload when the weapon is drawn, not full, she has a spare of its kind and stands (R-Reload).</summary>
    private void TryReload()
    {
        if (!Armed || Weapon is not { } weapon || !Controller.OnFloor || _holsterAnimation is not null || _pickup is not null) return;
        if (!CanUseWeapon(reload: true)) return;
        if (!weapon.CanReload(Inventory.Spares(weapon.Class.UsesCells)) || !weapon.BeginReload()) return;
        _reloadStarted = false;
        _reloadOverlay = null;
    }

    /// <summary>The triggers count: a drawn weapon, no pickup, holster or draw playing, and <paramref name="usable"/> (R-FireGate).</summary>
    private bool TriggerConnected(bool usable) => Armed && _pickup is null && _holsterAnimation is null && usable;

    /// <summary>
    /// R-FireGate: she can pull the trigger only when alive, not thrown or lying down, not stunned, staggered or held by a
    /// reaction (a block's hold does not count) and not in a hit, knockdown or blow-up reaction (a hit reaction until its
    /// hit stun ends); a melee attack does not stop the trigger (as in Oni: the shot leaves wherever the move swings the
    /// barrel, R-AimPoint), but starting a reload (<paramref name="reload"/>) waits for it to end. The Normal shot's hit
    /// overlay does not stop her.
    /// </summary>
    private bool CanUseWeapon(bool reload = false)
    {
        var c = Controller;
        if (!Alive || Reactions.StanceOf(c) is Stance.Thrown or Stance.Fallen) return false;
        if (c.HoldTicks > 0 && !Reactions.IsBlock(c.Animation)) return false;
        return !(reload && c.Animation.IsAttack) && !Reactions.Disables(c);
    }

    private void CompleteReload(Weapon weapon)
    {
        if (Inventory.TrySpend(weapon.Class.UsesCells)) weapon.CompleteReload();
        else weapon.CancelReload();
        _reloadOverlay = null;
    }

    /// <summary>R-ReloadCancel: a reload before its action frame stops (hit, thrown, jump, holster); the clip is kept.</summary>
    internal void InterruptReload()
    {
        if (Weapon is not { } weapon || !Reloading) return;
        weapon.CancelReload();
        var track = Controller.Overlay(OverlaySlot.Weapon);
        if (_reloadOverlay is not null && track.Animation == _reloadOverlay) track.Stop();
        _reloadOverlay = null;
    }

    /// <summary>The direction to <paramref name="point"/> from the weapon hand of the unbent pose, relative to her facing.</summary>
    private AimAngles AnglesTo(Vector3 point)
    {
        var from = Shape.BoneTransform(Controller, CharacterPoser.Frame(Controller), _handBone).Translation;
        var d = point - from;
        var forward = new Vector3(MathF.Sin(Facing), 0, MathF.Cos(Facing));
        var left = new Vector3(MathF.Cos(Facing), 0, -MathF.Sin(Facing));
        return new AimAngles(MathF.Atan2(Vector3.Dot(d, left), Vector3.Dot(d, forward)),
            MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z)));
    }

    /// <summary>
    /// R-Drop: the weapon leaves her hand where the hand is and falls (a holstered one from her hand too); null when she
    /// has none.
    /// </summary>
    internal WorldItem? Drop()
    {
        if (Weapon is null) return null;
        var at = Grip().Translation;
        var weapon = ReleaseWeapon()!;
        var item = World.AddItem(weapon, at);
        item.Facing = Facing;
        return item;
    }

    /// <summary>
    /// R-Drop: an animation with the DropWeapon flag (knockdowns, blow-ups, plain throw targets) drops a drawn weapon as
    /// it starts (checked whenever her animation changed); a holstered one stays with her.
    /// </summary>
    private void DropOnStart()
    {
        if (Controller.Transitions == _dropTransitions) return;
        _dropTransitions = Controller.Transitions;
        if (Armed && Controller.Animation.Has(AnimationFlags.DropWeapon)) Drop();
    }

    /// <summary>
    /// R-Drop: the dead drop what they carry, drawn or holstered; a victim being disarmed keeps it for the thrower's
    /// action frame (it drops when the throw ends without the theft).
    /// </summary>
    private void DropOnDeath()
    {
        if (Weapon is not null && !(ThrownBy is { } thief && thief.Disarming == this)) Drop();
    }

    /// <summary>R-Disarm: her throw takes <paramref name="victim"/>'s weapon at its action frame (null: a plain throw).</summary>
    internal void StartDisarm(Fighter? victim)
    {
        Disarming = victim;
        _disarmAnimation = victim is null ? null : Controller.Animation;
        _disarmTransitions = Controller.Transitions;
    }

    /// <summary>
    /// R-Disarm at the action frame: the victim's drawn weapon moves to her hand, drawn, keeping its magazine (a weapon
    /// she carried holstered drops at her hand); nothing when the victim no longer holds it drawn or has left.
    /// </summary>
    private void Steal(Fighter victim)
    {
        if (victim.Weapon is not { } weapon || victim.Holstered || !World.Fighters.Contains(victim)) return;
        victim.ReleaseWeapon();
        if (Weapon is not null) Drop();
        Arm(weapon);
    }

    /// <summary>
    /// R-Pickup on the pickup key with an item in reach: during a CanPickup animation (slides, rolls) it is taken at
    /// once; otherwise a weapon swaps (the held one is dropped at the hand) and the unarmed PickupPistol/PickupRifle
    /// (the Mid one for a high item) plays, a power-up plays PickupObject (with her weapon's varient; over the carry
    /// limit nothing happens); the item is taken at the animation's action frame.
    /// </summary>
    private void StartPickUp()
    {
        var wanted = WantedPickUp;
        WantedPickUp = null;
        if (!Alive || _pickup is not null || !Controller.OnFloor) return;
        if ((wanted is not null && Pickups.InReach(this, wanted) ? wanted : Pickups.Nearest(World, this)) is not { } item) return;
        bool mid = Pickups.IsMid(this, item);
        T type = item.Weapon is { } w
            ? (w.Class.IsRifle ? (mid ? T.PickupRifleMid : T.PickupRifle) : (mid ? T.PickupPistolMid : T.PickupPistol))
            : mid ? T.PickupObjectMid : T.PickupObject;
        if (Controller.Animation.Has(AnimationFlags.CanPickup))
        {
            bool there = !item.Gone;
            Take(item);
            if (there && item.Gone) (LastPickupType, LastPickupTick) = (type, World.Tick);   // R-WaitPickup: the pickup this took the place of
            return;
        }
        if (item.PowerUp is { } kind && !CanCarry(kind))
        {
            World.RecordItem(new ItemEvent(this, ItemEventKind.Refused, kind));   // R-ItemSounds
            return;
        }
        if (!Controller.CanInterrupt || Reactions.StanceOf(Controller) is not (Stance.Standing or Stance.Crouching)) return;
        if (Controller.Moves.Candidates(Controller.State, type, Controller.Varient).Count == 0) return;
        if (item.Weapon is not null) Drop();   // a swap: the held weapon goes first
        if (Controller.TryStart(type) is not { } started) return;
        _pickup = item;
        _pickupAnimation = started.Animation;
        (LastPickupType, LastPickupTick) = (started.Animation.Type, World.Tick);
        _actionTransitions = Controller.Transitions;
        Attacks.Break();
    }

    private bool CanCarry(PowerUpKind kind) => Inventory.CanCarry(kind);

    /// <summary>
    /// R-Hypo (the Tab key) [L]: with a hypo left and health plus what is still pending not above the maximum, the hypo
    /// sets a new target: below the maximum + <see cref="HypoStrength"/> × maximum (the part that would pass the
    /// maximum is rescaled by <see cref="OverhealthHypoStrength"/>), from the maximum on + <see cref="OverhealthHypoStrength"/>
    /// × maximum, never above <see cref="MaxOverhealth"/> × maximum; <see cref="PendingHypo"/> is what remains to heal.
    /// False when nothing happened.
    /// </summary>
    public bool UseHypo()
    {
        int target = Health + PendingHypo;
        if (!Alive || Inventory.Hypos <= 0 || target > MaxHealth) return false;
        if (target >= MaxHealth) target += (int)MathF.Round(MaxHealth * OverhealthHypoStrength);
        else
        {
            int amount = (int)MathF.Round(MaxHealth * HypoStrength);
            if (target + amount > MaxHealth)
            {
                float remaining = 1f - (MaxHealth - target) / (float)amount;
                target = MaxHealth + (int)MathF.Round(remaining * MaxHealth * OverhealthHypoStrength);
            }
            else target += amount;
        }
        target = Math.Min(target, (int)(MaxHealth * MaxOverhealth));
        _hypoTimer = 0;
        PendingHypo = Math.Max(0, target - Health);
        Inventory.Hypos--;
        return true;
    }

    /// <summary>R-Cloak: the cloak's ticks run from the moment it was taken, and the time she has stayed unnoticed.</summary>
    private void StepCloak()
    {
        if (Inventory.Cloaks <= 0)
        {
            CloakedFor = 0;
            return;
        }
        Inventory.Cloaks--;
        CloakedFor++;
    }

    /// <summary>R-Cloak: touching anyone shows a cloaked character for a moment (the item's page).</summary>
    internal void TouchCloak() => CloakedFor = 0;

    /// <summary>
    /// R-Shield (the user's ruling, hud.md §8): the force shield stops weapons only; blows and throws pass it, leave it as it
    /// was and do not look like hits on it. Flip this one value for a shield that also absorbs them (the rule before).
    /// </summary>
    public const bool ForceShieldStopsMelee = false;

    private static bool ForceShieldTakes(bool weapon) => weapon || ForceShieldStopsMelee;

    /// <summary>
    /// R-BossShield, R-Shield: what is left of a blow's or shot's (<paramref name="weapon"/>) <paramref name="damage"/> after
    /// her shields. The boss shield takes its share of both (a blow always leaves at least 1), then the force shield absorbs
    /// what it can of a shot, point for point, and wears off; what passes goes to her health. Reactions and knockback are
    /// not reduced. Falls and scripted damage go straight to the health.
    /// </summary>
    private int Shielded(int damage, bool weapon)
    {
        if (damage <= 0 || Invincible || !Alive) return damage;
        if (Spared?.Invoke() == true) return 0;
        if (BossShieldUp)
        {
            damage = Math.Max(1, (int)MathF.Round(damage * (1 - Setup.Shooter.BossShieldProtect)));
            ShieldHitAt = World.Tick;
        }
        if (!ForceShieldTakes(weapon)) return damage;
        int absorbed = Math.Min(damage, Inventory.Shields);
        if (absorbed <= 0) return damage;
        Inventory.Shields -= absorbed;
        ShieldHitAt = World.Tick;
        return damage - absorbed;
    }

    /// <summary>
    /// R-Shield, R-BossShield: the material a shot or (<paramref name="weapon"/> false) a blow or throw meets at a body part of
    /// <paramref name="material"/>: her shield's if that shield takes it (a super shield class's boss shield: Super_Shield), else the part's.
    /// </summary>
    public string ImpactMaterial(string material, bool weapon = true) =>
        BossShieldUp ? Stats.SuperShield ? ImpactData.SuperShieldMaterial : ImpactData.ShieldMaterial
        : ForceShieldTakes(weapon) && (Inventory.Shields > 0 || ShieldHitAt == World.Tick) ? ImpactData.ShieldMaterial
        : material;

    /// <summary>R-BarabasHeal: one point of health, never above the maximum; a defeated or dead character takes none.</summary>
    internal void HealPoint()
    {
        if (Alive && !DefeatedFired && Health < MaxHealth) Health++;
    }

    /// <summary>One tick of hypo healing, and the slow fall of health above the maximum once nothing is pending (R-Hypo).</summary>
    private void StepHypo()
    {
        if (_hypoTimer > 0)
        {
            _hypoTimer--;
            return;
        }
        int boosted = (int)MathF.Round(MaxHealth * MaxOverhealth);
        if (PendingHypo > 0)
        {
            if (Health >= boosted)
            {
                Health = boosted;
                PendingHypo = 0;
                _hypoTimer = OverhealthDecayTicks;
                return;
            }
            PendingHypo--;
            Health++;
            if (Health < MaxHealth) _hypoTimer = HypoTicks;
        }
        else if (Health > MaxHealth)
        {
            Health--;
            _hypoTimer = OverhealthDecayTicks;
        }
    }

    /// <summary>
    /// <c>chr_forceholster</c>: on, a drawn weapon goes into the holster at once (a cinematic holster, no animation) and
    /// stays there; off releases it and, with <paramref name="draw"/>, draws it again at once.
    /// </summary>
    public void ForceHolster(bool on, bool draw = false)
    {
        HolsterForced = on;
        if (Weapon is null) return;
        if (on && !Holstered)
        {
            InterruptReload();
            _holsterAnimation = null;
            _drawing = false;
            ToggleHolster();
        }
        else if (!on && draw && Holstered)
        {
            _holsterAnimation = null;
            _drawing = true;
            ToggleHolster();
        }
    }

    /// <summary>Takes an item that is still there: a weapon into her hand (drawn), a power-up into the inventory.</summary>
    /// <summary><c>ai2_barabbas_retrievegun</c>: a weapon lying anywhere comes to her hands, as if she had picked it up.</summary>
    public void RetrieveWeapon(WorldItem item) => Take(item);

    private void Take(WorldItem item)
    {
        if (item.Gone) return;   // someone else got it first (fighters are served in id order)
        if (item.Weapon is { } weapon)
        {
            if (Weapon is not null) Drop();
            World.RemoveItem(item);
            Arm(weapon);
        }
        else if (item.PowerUp is { } kind)
        {
            bool taken = Inventory.TryAdd(kind);
            if (taken) World.RemoveItem(item);
            World.RecordItem(new ItemEvent(this, taken ? ItemEventKind.Received : ItemEventKind.Refused, kind));   // R-ItemSounds
        }
    }

    /// <summary>
    /// R-Holster on the holster key: a drawn weapon is put away (not NoHolster; a reload is cancelled), a holstered one
    /// drawn, by the class's Holster or DrawPistol/DrawRifle overlay, else its full-body animation (the striker family,
    /// when the current animation may be replaced), else at once; the weapon moves at the animation's action frame.
    /// </summary>
    private void StartHolster()
    {
        if (!Alive || Weapon is not { } weapon || _holsterAnimation is not null || _pickup is not null) return;
        _drawing = Holstered;
        if (_drawing && HolsterForced)
        {
            // R-PlayerDraw (ours): a script's force holster binds the player only until she draws herself. The manplant,
            // lab, state and power scripts force the player's holster and never let go (manplant at its start, before
            // she has a weapon): every weapon she picked up would stay in the holster once put away.
            if (Brain is not PlayerBrain || Driver is not null) return;
            HolsterForced = false;
        }
        if (!_drawing && (weapon.Class.Data.Flags & WeaponFlags.NoHolster) != 0) return;
        if (!_drawing) InterruptReload();
        var type = _drawing ? (weapon.Class.IsRifle ? T.DrawRifle : T.DrawPistol) : T.Holster;
        var animation = Controller.StartOverlay(type, OverlaySlot.Weapon) ?? Controller.TryStart(type)?.Animation;
        if (animation is null)
        {
            // A class with neither animation holsters or draws at once; one that has them but cannot start them now does nothing.
            if (!Moves.Overlays.Any(o => o.Type == type) && !Moves.Animations.Any(a => a.Type == type)) ToggleHolster();
            return;
        }
        _holsterAnimation = animation;
        _actionTransitions = Controller.Transitions;
    }

    private void ToggleHolster()
    {
        if (Weapon is not { } weapon) return;
        Holstered = !_drawing;
        weapon.SetLive(_drawing);
        Controller.WeaponVarient = _drawing ? _weaponVarient : AnimationVarient.None;
        if (!_drawing) Aim = null;
    }

    /// <summary>The pickup, holster, draw and disarm animations reach their action frames (or were cut short: nothing happens).</summary>
    private void ServeActionFrames()
    {
        if (Disarming is { } victim && _disarmAnimation is { } disarm)
        {
            if (!Alive || Controller.Animation != disarm || Controller.Transitions != _disarmTransitions) Disarming = null;
            else if (Controller.Frame >= ActionFrame(disarm))
            {
                Disarming = null;
                Steal(victim);
            }
        }
        if (_pickup is { } item && _pickupAnimation is { } pickup)
        {
            if (Controller.Animation != pickup || Controller.Transitions != _actionTransitions) _pickup = null;
            else if (Controller.Frame >= ActionFrame(pickup))
            {
                _pickup = null;
                Take(item);
            }
        }
        if (_holsterAnimation is not { } holster) return;
        bool reached, playing;
        if (holster.IsOverlay)
        {
            var track = Controller.Overlay(OverlaySlot.Weapon);
            playing = track.Animation == holster;
            reached = playing && track.Frame >= ActionFrame(holster);
        }
        else
        {
            playing = Controller.Animation == holster && Controller.Transitions == _actionTransitions;
            reached = playing && Controller.Frame >= ActionFrame(holster);
        }
        if (reached)
        {
            _holsterAnimation = null;
            ToggleHolster();
        }
        else if (!playing) _holsterAnimation = null;
    }

    /// <summary>The frame an action happens on: the animation's action frame, its last frame when it has none.</summary>
    private static int ActionFrame(MoveAnimation a) => a.ActionFrame >= 0 ? a.ActionFrame : a.FrameCount - 1;

    private bool HasArmedStand(AnimationVarient varient) =>
        Moves.Animations.Any(a => a.Type == T.Stand && (a.Varient & varient & WeaponVarients.Mask) != 0);

    /// <summary>
    /// Thrown (R-ThrowPlace): the target animation (from the thrower's collection) starts at once, facing the thrower's
    /// facing plus the throw's angle, and the victim slides to its start spot over the blend.
    /// </summary>
    internal void BeThrown(Fighter thrower, MoveChoice target, float facing, Vector3 spot)
    {
        Attacks.Break();
        InterruptReload();
        Controller.Hold(0);
        Controller.LandAs = null;
        _knocks.Clear();
        _staggerUntil = -1;
        _stunAfterStagger = 0;
        int blend = MovementSet.BlendLength(target, Controller.Animation);
        Controller.Play(target.Animation, blend);
        DropOnStart();   // R-Drop: plain throw targets carry DropWeapon, disarm targets do not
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
        if (total == 0) return 0;
        total = ApplyDamage(Shielded((int)MathF.Round(total * (ThrownBy?.MeleeDamageScale ?? 1)), weapon: false), ThrownBy);
        TouchCloak();
        EnterCombat();
        if (!Alive)
        {
            Attacks.Break();
            Controller.Hold(int.MaxValue);   // R-Death: the throw goes on and she stays down
            DropOnDeath();
        }
        return total;
    }

    /// <summary>
    /// R-Hurt, R-Death: takes up to <paramref name="damage"/> (never more than her health) and returns what was taken.
    /// Invincible: nothing. Otherwise her first damage raises a <see cref="CharacterEventKind.Hurt"/> event (once per
    /// character); unkillable, a lethal blow leaves 1 health and raises <see cref="CharacterEventKind.Defeated"/> once;
    /// the blow that empties her health raises <see cref="CharacterEventKind.Died"/> (the level's scripts run them in the
    /// CharacterEvents phase, in this order).
    /// </summary>
    private int ApplyDamage(int damage, Fighter? cause)
    {
        LastStruck = World.Tick;
        if (damage <= 0 || Invincible || !Alive) return 0;
        if (!HurtFired)
        {
            HurtFired = true;
            World.RecordEvent(new CharacterEvent(this, CharacterEventKind.Hurt, cause));
        }
        if (Unkillable && damage >= Health)
        {
            damage = Health - 1;
            if (!DefeatedFired)
            {
                DefeatedFired = true;
                World.RecordEvent(new CharacterEvent(this, CharacterEventKind.Defeated, cause));
            }
        }
        damage = Math.Min(damage, Health);
        Health -= damage;
        // R-Hypo [L]: damage eats 2.5 times itself of the hypo still to heal; death ends it.
        PendingHypo = Alive ? Math.Max(0, PendingHypo - (int)MathF.Round(HurtHypoScale * damage)) : 0;
        if (!Alive) World.RecordEvent(new CharacterEvent(this, CharacterEventKind.Died, cause));
        return damage;
    }

    /// <summary>
    /// <c>chr_poison</c> (assumed from its uses: the inside functions of fire and gas volumes, which run every tick she is
    /// in them): called on consecutive ticks, the first <paramref name="damage"/> comes after <paramref name="initial"/>
    /// ticks and then one every <paramref name="interval"/> ticks; a tick without the call ends the poisoning, so the next
    /// call starts with <paramref name="initial"/> again. A second call on the same tick does nothing.
    /// </summary>
    public void Poison(int damage, int interval, int initial)
    {
        if (!Alive || _poisonedAt == World.Tick) return;
        if (_poisonedAt != World.Tick - 1) _poisonIn = Math.Max(1, initial);
        _poisonedAt = World.Tick;
        if (--_poisonIn > 0) return;
        _poisonIn = Math.Max(1, interval);
        TakeScriptDamage(damage);
    }

    /// <summary>
    /// Damage from a script (<c>chr_poison</c>): health only, no reaction or knockback; the hurt, defeated and die events
    /// as for any damage, and a lethal one kills her through the death path.
    /// </summary>
    public int TakeScriptDamage(int damage)
    {
        int taken = ApplyDamage(damage, null);
        if (taken > 0 && !Alive) Die(T.KnockdownHead, false, Reactions.StanceOf(Controller));
        return taken;
    }

    /// <summary>
    /// R-FallDamage (movement.md §5.4): a touchdown from more than the class's MaxNoDamageFallingHeight above it takes
    /// (h − safe) / (lethal − safe) of the class's base health, rounded; from more than MaxDamageFallingHeight all of it
    /// [W]. Damage like any other (invincible: none; unkillable: down to 1; hurt, defeated and die events), with no cause;
    /// it puts her in fight mode. A fall that kills lands dead (LandDead) and she stays down.
    /// </summary>
    private void TakeFall(float height)
    {
        var air = Controller.Settings.Air;
        if (!Alive || height <= air.SafeFallHeight) return;
        int damage = height > air.LethalFallHeight
            ? Health
            : (int)MathF.Round((height - air.SafeFallHeight) / (air.LethalFallHeight - air.SafeFallHeight) * Stats.Health);
        if (ApplyDamage(damage, null) <= 0) return;
        EnterCombat();
        Controller.InCombat = true;   // the dead landing is a Combat varient animation
        if (Alive) return;
        Attacks.Break();
        DropOnDeath();
        InterruptReload();
        Controller.ReplaceLanding(T.LandDead);
        Controller.Hold(int.MaxValue);
        _knocks.Clear();
    }

    /// <summary>
    /// <c>chr_set_health</c> (R-Death): above 0 a living character gets that health and a dead one is revived with it
    /// (<see cref="Revive"/>); 0 or less kills a living one through the death path (Died event, weapon drop, the
    /// knockdown) whatever her flags.
    /// </summary>
    public void SetHealth(int health)
    {
        if (health > 0)
        {
            if (Alive) Health = health;
            else Revive(health);
            return;
        }
        if (!Alive) return;
        Health = 0;
        PendingHypo = 0;
        World.RecordEvent(new CharacterEvent(this, CharacterEventKind.Died, null));
        Die(T.KnockdownHead, false, Reactions.StanceOf(Controller));
    }

    /// <summary>
    /// R-Death: a dead character comes back in place with <paramref name="health"/>: she rejoins the living (collides, can
    /// be hit, thinks again) and gets up from her fallen pose the first way she can (R-Getup's order); nothing when she
    /// is alive or <paramref name="health"/> is not positive.
    /// </summary>
    public void Revive(int health)
    {
        if (Alive || health <= 0) return;
        Health = health;
        Controller.Hold(0);
        Controller.LandAs = null;
        DownHitTaken = false;
        _knocks.Clear();
        _staggerUntil = -1;
        _stunAfterStagger = 0;
        if (Reactions.StanceOf(Controller) != Stance.Fallen) return;
        foreach (var type in SparringBrain.GetupOrder)
            if (Controller.TryStart(type, FallenState(), force: true) is not null) return;
    }

    /// <summary>Takes or deals damage: combat mode for the class's fight-mode time.</summary>
    internal void EnterCombat() => _combatUntil = World.Tick + Stats.FightModeTicks;

    /// <summary><c>begin_cutscene</c> (R-CUTSCENE): she leaves fight mode at once (a target still keeps an AI in it).</summary>
    public void ExitCombat() => _combatUntil = 0;

    /// <summary>
    /// <c>begin_cutscene</c> without <c>animation</c> (R-CUTSCENE, R-CutsceneGetUp): she stands still. Knocked down on the
    /// floor (falling to it, thrown onto it or lying there) she gets up the first way she can (R-Getup's order) instead
    /// of being stood into her lying loop, which is typed Stand and would keep her down through the cutscene (the input
    /// is off); her knockback stops. In the air (R-CutsceneStand), a knockdown waiting for her landing (R-AirKD) is
    /// dropped: she lands on her feet. Dead, she stays as she is.
    /// </summary>
    public void StandForCutscene()
    {
        if (!Alive) return;
        var c = Controller;
        if (!c.OnFloor && c.LandAs is not null)
        {
            c.LandAs = null;
            _knocks.Clear();
        }
        if (c.OnFloor && !c.ScriptLocked && CharacterController.Group(c.State) == CharacterController.StateGroup.Fallen)
        {
            _knocks.Clear();
            foreach (var type in SparringBrain.GetupOrder)
                if (c.TryStart(type, FallenState(), force: true) is not null) return;
        }
        c.ForceStand();
    }

    /// <summary>Her knockbacks still to come stop (a set film's teleport, R-CutsceneStand).</summary>
    internal void StopKnockback() => _knocks.Clear();

    /// <summary>Starts a knockback of <paramref name="distance"/> units away from <paramref name="from"/> on the next 8 ticks.</summary>
    internal void Knock(Fighter from, float distance)
    {
        var away = from.Toward(this);
        if (distance <= 0 || away.LengthSquared() < 1e-8f) return;
        _knocks.Add((Vector2.Normalize(away), distance, World.Tick + 1));
    }

    /// <summary>Starts a knockback of <paramref name="distance"/> units along <paramref name="direction"/> (negative pulls) on the next 8 ticks.</summary>
    internal void Knock(Vector2 direction, float distance)
    {
        if (MathF.Abs(distance) < 1e-6f || direction.LengthSquared() < 1e-8f) return;
        _knocks.Add((Vector2.Normalize(direction), distance, World.Tick + 1));
    }

    /// <summary>
    /// Shot (particles.md §6, spec §7.9): the damage (never reduced), then stun and knockback × (1 − the class's damage
    /// factor for the type); knockback along the shot's horizontal direction (R-KBDir, R-KnockbackShared); the reaction
    /// of the type (<see cref="ShotReaction"/>), or death (R-Death). Shots cannot be blocked (R-NoBlock) and keep hurting
    /// a body on the floor (no R-FallenOnce). Null when she is already dead.
    /// </summary>
    internal ShotEvent? TakeShot(in ShotDamage shot)
    {
        if (!Alive || WeaponImmune && shot.FromWeapon) return null;
        var factors = Setup.Shooter.DamageFactors;
        int type = (int)shot.Type;
        float resist = type < factors.Count ? 1 - factors[type] : 1;
        float stun = shot.StunDamage * resist, knockback = shot.Knockback * resist;
        var stance = Reactions.StanceOf(Controller);
        var direction = new Vector2(shot.Direction.X, shot.Direction.Z);
        // R-Behind by the shot: travelling the way she faces, it hits her back.
        bool behind = direction.LengthSquared() > 1e-8f && Vector2.Dot(direction, Forward) > 0;
        int damage = ApplyDamage(Shielded((int)MathF.Round(shot.Damage), weapon: true), shot.Owner);
        TouchCloak();
        EnterCombat();
        shot.Owner?.EnterCombat();
        T? reaction = null;
        bool overlay = false;
        // R-ThrowHit: the throw goes on. Unstoppable and still alive: no knockback, no reaction.
        if (stance != Stance.Thrown && !(Unstoppable && Alive))
        {
            Knock(direction, knockback);
            if (!Alive) reaction = Die(shot.Type == ParticleDamageType.Blownup ? T.Blownup : T.KnockdownHead, behind, stance);
            else (reaction, overlay) = ShotReaction(shot.Type, stun, knockback, behind, stance);
        }
        else if (!Alive) reaction = Die(T.KnockdownHead, behind, stance);   // R-Death: the throw goes on, then she stays down
        if (reaction is not null) InterruptReload();   // R-ReloadCancel: a reaction, not a flinch
        var e = new ShotEvent(World.Tick, shot.Owner, this, shot.ParticleClass, shot.Type, damage, reaction, overlay);
        LastShot = e;
        if (shot.Owner is { } owner) owner.LastShot = e;
        World.RecordShot(e);
        return e;
    }

    /// <summary>
    /// The damage type's reaction (particles.md §6.2): Normal plays the class's HitOverlay only (R-Overlay; none when the
    /// class has none) and changes nothing else; MinorStun stuns for the stun ticks; MajorStun staggers for 30 ticks and
    /// then stuns for the rest; MinorKnockdown adds the knockback to the decaying sum (R-KDSum): from 2.2 a 22-tick
    /// stagger, from 4.1 a knockdown (which spends the sum); MajorKnockdown knocks down, Blownup blows up, both from
    /// behind by the shot's direction. Lying down she only takes damage and knockback; in the air she flails at once and a
    /// knockdown or blow-up becomes her landing (R-AirKD).
    /// </summary>
    private (T? Reaction, bool Overlay) ShotReaction(ParticleDamageType type, float stun, float knockback, bool behind, Stance stance)
    {
        if (type is ParticleDamageType.Normal or ParticleDamageType.Pickup)
            return stance is Stance.Fallen or Stance.Airborne ? (null, false)   // damage and knockback only
                : (null, Controller.StartOverlay(T.HitOverlay, OverlaySlot.Hit) is not null);
        T? fall = type switch
        {
            ParticleDamageType.MajorKnockdown => T.KnockdownHead,
            ParticleDamageType.Blownup => T.Blownup,
            _ => null,
        };
        bool stagger = false;
        if (type == ParticleDamageType.MinorKnockdown)
        {
            KnockdownSum += knockback;
            if (KnockdownSum >= World.Settings.MinorKnockdownFall)
            {
                KnockdownSum = 0;
                fall = T.KnockdownHead;
            }
            else if (KnockdownSum >= World.Settings.MinorKnockdownStagger) stagger = true;
            else return (null, false);
        }
        int ticks = (int)MathF.Round(stun);
        if (type == ParticleDamageType.MinorStun && ticks <= 0) return (null, false);
        switch (stance)
        {
            case Stance.Fallen:
                return (null, false);
            case Stance.Airborne:
                if (fall is null) return (null, false);
                if (Controller.OnFloor) break;   // R-AirKD: a jump's start, as in TakeHit
                Controller.LandAs = (behind ? Reactions.Behind(fall.Value) : fall.Value, S.Standing);
                Controller.Flail();
                return (null, false);
        }
        Attacks.Break();
        if (fall is { } knockdown) return (React(knockdown, behind, S.Standing, null), false);
        if (stagger) return (Stagger(behind, ShotReactions.MinorKnockdownStagger), false);
        if (type == ParticleDamageType.MajorStun)
        {
            var started = Stagger(behind, ShotReactions.MajorStunStagger);
            if (started is not null) _stunAfterStagger = ticks - ShotReactions.MajorStunStagger;
            return (started, false);
        }
        return (Stun(ticks), false);
    }

    /// <summary>The stun loop for <paramref name="ticks"/> ticks (a new stun restarts it), entered from her state or from standing.</summary>
    private T? Stun(int ticks)
    {
        if (ticks <= 0) return null;
        var started = React(T.Stun, false, Controller.State, null) ?? React(T.Stun, false, S.Standing, null);
        if (started is null) return null;
        Controller.Hold(ticks, T.Stun);
        _staggerUntil = World.Tick + ticks;
        return started;
    }

    /// <summary>
    /// An unblocked hit (combat.md §4.2, R-React): damage and knockback, then the reaction for the stance it found her in;
    /// at zero health she dies (R-Death). Returns the damage dealt and the reaction animation's type, if one started.
    /// </summary>
    internal (int Damage, T? Reaction) TakeHit(Fighter attacker, TramAttack part)
    {
        var stance = Reactions.StanceOf(Controller);
        bool behind = Reactions.FromBehind(this, attacker);
        int damage = ApplyDamage(Shielded((int)MathF.Round(part.Damage * attacker.MeleeDamageScale), weapon: false), attacker);
        TouchCloak();
        attacker.TouchCloak();
        EnterCombat();
        attacker.EnterCombat();
        if (Unstoppable && Alive) return (damage, null);   // no knockback, no reaction, nothing broken
        InterruptReload();   // R-ReloadCancel
        if (stance == Stance.Thrown) return (damage, Alive ? null : Die(part.HitType, behind, stance));   // R-ThrowHit: the throw goes on
        Knock(attacker, part.Knockback);
        Attacks.Break();
        var type = Stats.KnockdownResistant ? Reactions.Light(part.HitType) : part.HitType;
        if (!Alive) return (damage, Die(type, behind, stance));
        bool knockdown = Reactions.IsKnockdown(type);
        switch (stance)
        {
            case Stance.Airborne:
                // R-AirKD: still on the floor (a jump's start) a knockdown is a knockdown; off it she flails and lands in it.
                if (knockdown && Controller.OnFloor) break;
                // R-AirHit / R-AirKD: no reaction in the air; a knockdown turns the landing into one.
                if (knockdown)
                {
                    Controller.LandAs = (behind ? Reactions.Behind(type) : type, S.Standing);
                    Controller.Flail();
                }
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
        int damage = ApplyDamage(Shielded((part.Flags & AttackFlags.HalfDamage) != 0 ? (int)MathF.Round(part.Damage * attacker.MeleeDamageScale) / 2 : 0, weapon: false), attacker);
        TouchCloak();
        attacker.TouchCloak();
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
            DropOnStart();
            Controller.Hold(0);
            _staggerUntil = -1;
            _stunAfterStagger = 0;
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
    /// R-Death: no melee death animation exists. Standing or crouching (or on the floor between a jump's start and its
    /// landing, R-AirKD), the knockdown of the hit's zone plays; lying down, the fallen hit; off the floor, the dead landing.
    /// She then stays down for good (<see cref="StayDown"/>), and her weapon drops (R-Drop).
    /// </summary>
    private T? Die(T type, bool behind, Stance stance)
    {
        Attacks.Break();
        DropOnDeath();   // R-Drop, from the hand where it is before she falls
        Controller.InCombat = true;   // the dead landing is a Combat varient animation
        bool inAir = stance == Stance.Airborne && !Controller.OnFloor;
        T? reaction = stance switch
        {
            Stance.Airborne when inAir => null,
            Stance.Fallen => React(T.HitFallen, false, FallenState(), null),
            Stance.Thrown => null,
            _ => React(Reactions.Heavy(type), behind, S.Standing, null),
        };
        if (inAir) Controller.LandAs = (T.LandDead, null);
        Controller.Hold(int.MaxValue);
        _knocks.Clear();
        return reaction;
    }

    /// <summary>
    /// R-DeadStaysDown, each tick of a dead body: whatever she does when she leaves the floor (a knockdown carried over a
    /// ledge or a step) the next touchdown is the dead landing, as the normal landing would stand her up; on the floor, once
    /// a throw she was in has played out, a body that is not lying down and has no landing coming falls.
    /// </summary>
    private void StayDown()
    {
        var c = Controller;
        if (c.Driven || c.Animation.Has(AnimationFlags.ThrowSource) || c.Animation.Has(AnimationFlags.ThrowTarget)) return;
        if (!c.OnFloor)
        {
            c.LandAs ??= (T.LandDead, null);
            return;
        }
        var group = CharacterController.Group(c.State);
        if (group == CharacterController.StateGroup.Fallen || c.LandingPending) return;
        React(T.KnockdownBody, false, S.Standing, null);
        c.Hold(int.MaxValue);
    }

    /// <summary>The fallen state she lies in (or is getting up from).</summary>
    private S FallenState() => Controller.State == S.LieBack && Controller.Animation.FromState is not (S.FallenBack or S.FallenFront) ? S.FallenBack :
        Controller.Animation.FromState is S.FallenBack or S.FallenFront ? Controller.Animation.FromState : Controller.State;

    public override string ToString() => $"{Name}#{Id}";
}
