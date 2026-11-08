using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What an AI is doing (ai.md §3): its job, the first glance at a new contact, a pursuit (going to the contact, looking
/// around, the CHAR's pursuit modes), combat, an alarm run, or panic (Task 10).
/// </summary>
public enum AiState { Job, Glance, Pursuit, Combat, Alarm, Panic }

/// <summary>What the awareness indicator shows (the user's decision, spec §3): nothing, "?" or "!".</summary>
public enum AiAwareness { Unaware, Suspicious, Alerted }

/// <summary>
/// What the AI wants its body (<see cref="ScriptedBrain"/>) to do this tick: <see cref="MoveTo"/> an errand to that
/// point (running when <see cref="Run"/>), <see cref="Face"/> turn to that world direction (x, z), <see cref="Fight"/>
/// the sparring target, <see cref="Play"/> a one-off animation (Task 10); none of them in the job state, where the body
/// runs its job. <see cref="Activity"/> is the label's text ("" in the job: the path's).
/// </summary>
public readonly record struct AiDecision(AiState State, Vector3? MoveTo, bool Run, Vector2? Face, Fighter? Fight, AnimationType? Play,
    string Activity);

/// <summary>
/// One AI's knowledge, alert and state machine (ai.md §2.3, §3; R-Knowledge, R-Alert, R-Investigate; rulings "Combat
/// body", "Pursuit modes", "Unimportant noises"), the original's rules [L] in our structure. All its timers count its own
/// <see cref="Clock"/>, which advances once per Perception phase in which it is not passive.
/// <para>New knowledge about a hostile (<see cref="See"/>, <see cref="Hear"/>, <see cref="Hurt"/>) reaches the state
/// machine only when it concerns the most important contact. On the job (unless locked into an IgnorePlayer path point)
/// it raises the alert to the kind's level; a rise to combat with a character (a central sight, a hit) starts
/// <see cref="AiState.Combat"/>; at lull alert nothing else happens; otherwise it starts a pursuit: at once to the
/// contact (<see cref="CharacterPursuit.GoTo"/>) when the alert is at least medium and the contact is within the combat
/// profile's pursuit distance, else a <see cref="AiState.Glance"/> towards it for <see cref="GlanceTicks"/> (a lazy one
/// below medium alert: it does not look again until its body has turned or the glance is over), after which it goes
/// there if its alert is at least the CHAR's investigate level and the contact within the pursuit distance, else it
/// forgets. New knowledge about the focus while glancing or pursuing, or a new, more important contact, sends it there
/// at once (also mid-glance) if its alert is high enough and it is within the pursuit distance of where it left its
/// job [L]; knowledge about a lesser contact changes nothing (our fix). These distances are route lengths on the room
/// graph (<see cref="PathDistance"/>, 5b-2): no route to the contact means no pursuit, no route back to the job does not
/// stop one [L]. Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
/// then, if it would still pursue (alert and distance from where it left its job), the CHAR's pursuit mode for the
/// contact's strength and alert takes over; a forgotten contact runs the lost behaviour (return to the job, keep
/// looking, or run for an alarm if it was ever certain of the enemy). A contact's decay pauses while the AI goes to it
/// [L]. In combat the target's last known position follows the target; when its contact is no longer definite the AI
/// switches to another definite contact or, after the class's LostContactDelay (<see cref="LostSince"/>, facing where it
/// last saw the target), pursues the target from where it actually is (D9), and its alert drops to high; every
/// <see cref="CombatCheckPeriod"/> ticks a nearer or more pressing contact may take over (<see cref="SwitchTarget"/>); a target that dies gives way to another strong contact, else the AI walks to the body, looks for the class's
/// InvestigateBodyDelay and returns to its job (the original kept walking back to the body [L]: fixed). 5b-3 [L]: an
/// AI with a loaded gun that does not fight hand to hand (<see cref="InMelee"/>) first keeps facing the dead target for
/// the class's DeadMakeSureDelay (<see cref="DeadTargetUntil"/>, "make sure"); one that killed its target hand to hand
/// (<see cref="KilledInMelee"/>) taunts at the body by the class's DeadTauntChance when it says its check-body line,
/// standing and if its class has a taunt. <see cref="PunchedAt"/> is the clock of the last melee hit by its combat
/// target (the melee switch's IfPunched).</para>
/// <para>R-Startle (Task 10): a rise of the alert to high or combat startles the AI (<see cref="AiDecision.Play"/>: the
/// startle animation by the contact's bearing, <see cref="StartleFor"/>) unless its class never startles or lacks that
/// animation, the contact is a forced target, it had already seen that character for certain, it was first alerted
/// more than <see cref="StartleWindowTicks"/> earlier, or it startled less than <see cref="StartledTicks"/> ago (the
/// original could startle again mid-startle: fixed) [L]; for <see cref="StartledTicks"/> after a startle, unless it
/// fights, it looks every 4 ticks. Its first rise of the alert says the startle line at once if it startled or went to
/// combat, else the alert line 60–90 ticks later unless a rise to combat comes first; once per life [L]. In the Look,
/// Wait, Move and Hunt pursuit modes it says the pursue line 120 ticks into the pursuit, then every 720–900 [L]; half
/// way through looking at a body, the check-body line [L]. R-Panic: a non-combatant does not raise its alert, fight or
/// pursue; a hurt, a gunshot or melee noise or a central sight of a hostile within its neutral enemy range (100 without
/// a NEUT) makes it panic for the combat profile's timer of that cause plus up to half of it again [L], cowering away
/// from the cause (Cower line 45 ticks in, then every 1500–2000 [L]); it stops 180 ticks after its cause is forgotten
/// or gone [L] and returns to its job when the time is up. The CHAR combat script is due when it first fights in a life
/// (<see cref="CombatScriptDue"/>). Lines are picked with its own random numbers (<see cref="AiCallouts"/>) and said
/// through <see cref="Speak"/>.</para>
/// <para>Script hooks (Task 11): <see cref="Force"/> (<c>ai2_attack</c>) posts a definite contact of the forced priority
/// and fights the target at once, whatever the state, lock-in or team, without a startle [L]; the target stays the most
/// important contact while it lives, is perceived whatever its team, and is pursued whatever the distance; once it
/// dies, leaves or is forgotten (or a second order names another), its contact becomes an ordinary one and the AI
/// carries on by its knowledge [L]. A non-combatant only takes note [L]. <see cref="SetAlert"/>
/// (<c>ai2_setalert</c>) sets the alert level up or down, without a contact and so without a startle [L].
/// <see cref="Alarm"/> (a tripped alarm group) posts a strong alarm contact on the cause, handled like any other new
/// knowledge (alert high, then a pursuit by the usual rules), and makes the CHAR alarm script due once per life [L].
/// <see cref="LookAt"/> (<c>ai2_lookatchar</c>) turns it to a character while it stands on its job; leaving the job
/// ends it.</para>
/// </summary>
public sealed partial class AiBrain
{
    /// <summary>The look-around on reaching a contact; the combat target check period; a Look mode's scan direction lasts this long [L].</summary>
    public const int LookAroundTicks = 600, CombatCheckPeriod = 5, LookMinTicks = 100, LookMaxTicks = 200;

    /// <summary>A pursuit arrives this close to the contact [L]; the look-around and the Look and Glance modes scan this far each way (degrees).</summary>
    public const float ArriveDistance = 12, LookAroundAngle = 70, ScanAngle = 45;

    /// <summary>A glance's body has turned once its facing is this close to the glance direction (radians).</summary>
    public const float TurnedTolerance = 0.1f;

    /// <summary>R-Startle: no startle when first alerted longer ago; how long a startle makes it look every 4 ticks [L].</summary>
    public const int StartleWindowTicks = 60, StartledTicks = 180;

    /// <summary>R-Callouts [L]: the alert line's delay, the pursue line's first and following delays, the cower line's.</summary>
    public const int AlertLineMin = 60, AlertLineMax = 90, PursueLineFirst = 120, PursueLineMin = 720, PursueLineMax = 900,
        CowerLineFirst = 45, CowerLineMin = 1500, CowerLineMax = 2000;

    /// <summary>R-Panic [L]: how long a panic goes on once its cause is forgotten or gone.</summary>
    public const int PanicStopTicks = 180;

    /// <summary>
    /// Ruling "Target switching" [L]: another contact takes over nearer than this × the target's distance; or merely nearer
    /// once this AI has not hurt its target for <see cref="SwitchUnhitTicks"/>; a gunman prefers its melee attacker for
    /// <see cref="MeleePreferTicks"/>.
    /// </summary>
    public const float SwitchCloser = 0.8f;

    public const int SwitchUnhitTicks = 150, MeleePreferTicks = 90;

    private enum Check { Initial, PostGlance, PostArrival, ChangeTarget }

    private readonly AiTimers _timers;
    private bool _pursueDanger, _certain, _body, _lookAround, _turned = true, _saidAlert, _fought, _checkedBody, _alarmed;
    private int _scanUntil, _alertLineAt = -1, _startledAt = -1, _pursueSay, _cowerSay;
    private bool _tauntBody;
    private int _hitTargetAt = int.MinValue, _targetSince, _meleeAt = int.MinValue;
    private Fighter? _meleeBy;
    private float _scanBase, _scanOffset, _facing;
    private AnimationType? _play;
    private ContactStrength _known;
    private Vector3 _position;
    private Vector3? _jobLocation;

    public AiBrain(AiProfile profile)
    {
        Profile = profile;
        _timers = AiTimers.From(profile.Class);
        Knowledge = new AiKnowledge(_timers, profile.Omniscient);
        Alert = new AiAlert(profile.InitialAlert, profile.MinimumAlert, _timers);
        Random = new SimRandom(profile.Seed);
        Callouts = new AiCallouts(profile.Class.Vocalisations);
    }

    public AiProfile Profile { get; }
    public AiKnowledge Knowledge { get; private set; }
    public AiAlert Alert { get; private set; }
    public AiState State { get; private set; }

    /// <summary>The contact it glances at, pursues or fights (null on the job).</summary>
    public AiContact? Focus { get; private set; }

    /// <summary>Whom it fights (in <see cref="AiState.Combat"/>).</summary>
    public Fighter? CombatTarget { get; private set; }

    /// <summary>Ticks it has perceived (Perception phases while not passive).</summary>
    public int Clock { get; private set; }

    /// <summary>Its own random numbers (ruling "Determinism"; seeded by <see cref="AiProfile.Seed"/>).</summary>
    public Random Random { get; }

    /// <summary>The pursuit mode in <see cref="AiState.Glance"/> (Glance) and <see cref="AiState.Pursuit"/>; None otherwise.</summary>
    public CharacterPursuit Mode { get; private set; }

    /// <summary>Ticks left of the timed mode: the first glance, the look-around (0: none).</summary>
    public int Delay { get; private set; }

    /// <summary>Ticks left in which it does not look (a lazy glance until the body has turned; 0: none).</summary>
    public int VisionDelay { get; private set; }

    /// <summary>R-Hearing's 6-in-240 count of its unimportant noises per cause.</summary>
    public UnimportantCounter Unimportant { get; private set; } = new();

    /// <summary>The body is locked into an IgnorePlayer path point: new knowledge changes nothing on the job [L].</summary>
    public bool LockedIn { get; set; }

    /// <summary>The body runs to an alarm console (<c>ai2_doalarm</c>, or <see cref="StartAlarm"/>).</summary>
    public bool AlarmRunning { get; set; }

    /// <summary>The lost behaviour FindAlarm: the body starts a run to the nearest ready alarm console (false: none).</summary>
    public Func<bool>? StartAlarm { get; set; }

    /// <summary>Its class's vocalisations (R-Callouts).</summary>
    public AiCallouts Callouts { get; }

    /// <summary>Says a picked line (the body: <see cref="SoundState.Callout"/>); null: silent.</summary>
    public Action<string>? Speak { get; set; }

    /// <summary>The character it thinks for (its position and facing for the rules); null: those of its last <see cref="Think"/>.</summary>
    public Fighter? Body { get; set; }

    /// <summary>Whether the body can play an animation of that type now (null: yes); a startle it cannot play does not happen [L].</summary>
    public Func<AnimationType, bool>? CanPlay { get; set; }

    /// <summary>
    /// The route length from a point to another for its body, at most the limit (null: no route within it; ruling
    /// "Pursuit distance by path", <see cref="NavSystem.PathDistance"/>); null: straight lines (no navigation, 5b-1).
    /// </summary>
    public Func<Vector3, Vector3, float, float?>? PathDistance { get; set; }

    /// <summary>R-Startle: it startled less than <see cref="StartledTicks"/> ago and does not fight: it looks every 4 ticks.</summary>
    public bool Startled => _startledAt >= 0 && Clock - _startledAt < StartledTicks && State != AiState.Combat;

    /// <summary>R-Panic: the clock at which its panic ends.</summary>
    public int PanicUntil { get; private set; }

    /// <summary>It has just fought for the first time in this life: the CHAR combat script is due (the AI system runs it, then clears this).</summary>
    public bool CombatScriptDue { get; set; }

    /// <summary>It received its first alarm contact of this life: the CHAR alarm script is due (the AI system runs it, then clears this).</summary>
    public bool AlarmScriptDue { get; set; }

    /// <summary><c>ai2_attack</c>: the target a script ordered it to fight, while that one lives (null: none).</summary>
    public Fighter? Forced { get; private set; }

    /// <summary><c>ai2_lookatchar</c>: the character it turns to while it stands on its job (null: none; leaving the job ends it).</summary>
    public Fighter? LookAt { get; set; }

    /// <summary>Its body fights hand to hand now (set by the body every tick; 5b-3): no make-sure, and a kill lets it taunt.</summary>
    public bool InMelee { get; set; }

    /// <summary>The clock of the last melee hit its combat target landed on it (<see cref="int.MinValue"/>: never).</summary>
    public int PunchedAt { get; private set; } = int.MinValue;

    /// <summary>Ticks since <see cref="PunchedAt"/> (<see cref="int.MaxValue"/>: never punched).</summary>
    public int SincePunched => PunchedAt == int.MinValue ? int.MaxValue : Clock - PunchedAt;

    /// <summary>The clock until which it makes sure of its dead target (−1: not now) [L].</summary>
    public int DeadTargetUntil { get; private set; } = -1;

    /// <summary>
    /// It went into combat within <see cref="StartledTicks"/> of a startle (not at a forced target): the body's first pull
    /// is the wild shot (ai.md §4.1; the body takes it over); cleared when it leaves combat.
    /// </summary>
    public bool WildShotDue { get; set; }

    /// <summary>The clock at which its target stopped being definite, while it waits the class's LostContactDelay (−1: not losing it).</summary>
    public int LostSince { get; private set; } = -1;

    /// <summary>The clock at which this AI last hurt its current target (<see cref="int.MinValue"/>: not since it took it).</summary>
    public int HitTargetAt => _hitTargetAt;

    /// <summary>The character that last hit it in melee, while that was within <see cref="MeleePreferTicks"/>.</summary>
    public Fighter? MeleeAttacker => _meleeBy is { Alive: true } && Clock - _meleeAt < MeleePreferTicks ? _meleeBy : null;

    /// <summary>The CHAR out-of-ammo script has run in this life (the AI system runs it once, ai.md §4.1).</summary>
    public bool OutOfAmmoRan { get; set; }

    /// <summary>The dead target it makes sure of, while <see cref="DeadTargetUntil"/> runs.</summary>
    public Fighter? DeadTarget => DeadTargetUntil >= 0 ? Focus?.Character : null;

    public AiAwareness Awareness => State switch
    {
        AiState.Job => AiAwareness.Unaware,
        AiState.Glance or AiState.Pursuit => AiAwareness.Suspicious,
        _ => AiAwareness.Alerted,
    };

    /// <summary>The label text of the last decision.</summary>
    public string Activity { get; private set; } = "";

    /// <summary>
    /// R-Startle [L]: the startle animation for a contact at <paramref name="bearingRadians"/> from the facing (positive:
    /// towards the left): within ±45° forward, 45–135° left, beyond 135° back, −135 to −45° right.
    /// </summary>
    public static AnimationType StartleFor(float bearingRadians)
    {
        float a = Wrap(bearingRadians + MathF.PI / 4);
        if (a < 0) a += 2 * MathF.PI;
        return a < MathF.PI / 2 ? AnimationType.StartleFw
            : a < MathF.PI ? AnimationType.StartleLt
            : a < 1.5f * MathF.PI ? AnimationType.StartleBk
            : AnimationType.StartleRt;
    }

    /// <summary>How long a first glance at a contact of <paramref name="kind"/> lasts [L] (a forced target gets none).</summary>
    public static int GlanceTicks(ContactKind kind) => kind switch
    {
        ContactKind.UnimportantSound => 30,
        ContactKind.InterestingSound => 60,
        ContactKind.DangerSound => 90,
        ContactKind.MeleeSound or ContactKind.GunshotSound => 120,
        ContactKind.Glimpse or ContactKind.Sight => 180,
        ContactKind.HitMelee or ContactKind.HitGun => 600,
        ContactKind.Alarm => 300,
        _ => 0,
    };

    /// <summary>One Perception phase: the clock, the decay of contacts (paused for the contact it goes to) and alert, the timed modes.</summary>
    public void Tick()
    {
        Clock++;
        var focus = Focus;
        if (State == AiState.Pursuit && Mode == CharacterPursuit.GoTo && focus is { Strength: > ContactStrength.Forgotten })
            focus.ChangedAt++;   // [L]: no decay while it goes there
        var before = focus?.Strength;
        Knowledge.Step(Clock);
        if (Forced is { } forced && (!forced.Alive || Knowledge.Find(forced) is not { Strength: > ContactStrength.Forgotten })) Unforce();
        Alert.Step(Clock, State == AiState.Job && !LockedIn);
        if (focus is { Strength: ContactStrength.Definite, Character.Unseen: true } && focus.Character != Forced)
        {
            focus.Strength = ContactStrength.Strong;   // R-Cloak (ai.md §4.1): a cloaked target is lost at once
            focus.ChangedAt = Clock;
        }
        if (State == AiState.Combat && CombatTarget is { Alive: true } target && focus is { Strength: ContactStrength.Definite })
            focus.LastKnown = target.Position;   // [L]: in combat it knows where the target is until it loses contact
        if (focus is not null && focus == Focus && focus.Strength < before) Degraded(focus);
        if (DeadTargetUntil >= 0 && Clock >= DeadTargetUntil && State == AiState.Combat)
        {
            DeadTargetUntil = -1;
            AfterDeath(Focus!);
        }
        if (AlarmFightUntil >= 0 && (Clock >= AlarmFightUntil || !AlarmRunning || State != AiState.Combat))
        {
            if (AlarmRunning) ResumeAlarm();
            else AlarmFightUntil = -1;
        }
        if (State == AiState.Combat && LostSince >= 0) LosingTarget();
        else if (State == AiState.Combat && Clock % CombatCheckPeriod == 0) SwitchTarget();
        if (Delay > 0 && State is AiState.Glance or AiState.Pursuit && --Delay == 0) NextMode();
        Lines();
        if (State == AiState.Panic && Clock > PanicUntil) ReturnToJob();
    }

    /// <summary>A look found <paramref name="target"/> (5b-1 perceives only characters hostile either way).</summary>
    public void See(Fighter target, Sighting sighting, bool hostile)
    {
        if (!hostile || sighting == Sighting.None) return;
        Before(target);
        var c = sighting == Sighting.Sight
            ? Knowledge.Post(ContactKind.Sight, ContactStrength.Definite, target.Position, target, ContactPriority.Hostile, Clock)
            : Knowledge.Post(ContactKind.Glimpse, ContactStrength.Weak, target.Position, target, ContactPriority.Hostile, Clock);
        Notify(c);
    }

    /// <summary>A heard noise's contact (the AI system has already promoted a run of unimportant ones).</summary>
    public void Hear(HeardNoise heard, bool hostile)
    {
        if (!hostile) return;
        Before(heard.About);
        Notify(Knowledge.Post(heard.Kind, heard.Strength, heard.Where, heard.About, ContactPriority.Hostile, Clock));
    }

    /// <summary>It was hurt by <paramref name="attacker"/>: a definite (melee) or strong (gun) threat [L].</summary>
    public void Hurt(Fighter attacker, bool melee)
    {
        Before(attacker);
        Notify(Knowledge.Hurt(attacker, melee, Clock));
        if (melee && attacker == CombatTarget) PunchedAt = Clock;   // [L] the melee switch's IfPunched
        if (melee) (_meleeBy, _meleeAt) = (attacker, Clock);
    }

    /// <summary>This AI's hit or shot hurt <paramref name="victim"/> (the AI system, Perception phase).</summary>
    public void Damaged(Fighter victim)
    {
        if (victim == CombatTarget) _hitTargetAt = Clock;
    }

    /// <summary>
    /// The no-gun behaviour (and band behaviour) RunForAlarm (ai.md §4.1, §4.4): an alarm run to the nearest ready console
    /// (<see cref="StartAlarm"/>); the fight is left for it, the target stays the focus. False: no console within reach.
    /// </summary>
    public bool RunForAlarm()
    {
        if (StartAlarm?.Invoke() != true) return false;
        Alert.LeaveCombat(Clock);
        State = AiState.Alarm;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        AlarmRunning = true;
        CombatTarget = null;
        WildShotDue = false;
        LostSince = -1;
        return true;
    }

    /// <summary>The clock until which it fights back during an alarm run (−1: not fighting back) [L].</summary>
    public int AlarmFightUntil { get; private set; } = -1;

    /// <summary>Damage taken during the current alarm run since it last fought back.</summary>
    public int AlarmDamage { get; private set; }

    /// <summary>
    /// It took <paramref name="damage"/> from <paramref name="attacker"/> (a hit or a shot; the AI system). During an alarm
    /// run the damage adds up; at the CMBT damage threshold it fights back (ai.md §4.4 [L]).
    /// </summary>
    public void TookDamage(Fighter attacker, int damage)
    {
        if (State != AiState.Alarm || !AlarmRunning || damage <= 0) return;
        AlarmDamage += damage;
        if (AlarmDamage >= Profile.Combat.Alarm.DamageThreshold && attacker.Alive) FightBack(Knowledge.Find(attacker) ?? Knowledge.Hurt(attacker, true, Clock));
    }

    /// <summary>R-Alarm [L]: combat with <paramref name="contact"/> for the CMBT fight timer; the run is kept and resumed after.</summary>
    private void FightBack(AiContact contact)
    {
        AlarmDamage = 0;
        Alert.Raise(CharacterAlert.Combat, Clock);
        EnterCombat(contact);
        AlarmFightUntil = Clock + Profile.Combat.Alarm.FightTimer;
    }

    /// <summary>The fight-back is over (its time, or its target died or was lost): back to the alarm run.</summary>
    private void ResumeAlarm()
    {
        AlarmFightUntil = -1;
        AlarmDamage = 0;
        Alert.LeaveCombat(Clock);
        State = AiState.Alarm;
        CombatTarget = null;
        Focus = null;
        LostSince = DeadTargetUntil = -1;
        WildShotDue = false;
    }

    /// <summary>It killed its target while fighting hand to hand [L]: it may taunt at the body (once).</summary>
    public void KilledInMelee() => _tauntBody = true;

    /// <summary>Says <paramref name="v"/> by its chance (R-Callouts; 5b-3: the melee taunt technique's line).</summary>
    public void Say(AiVocalisation v)
    {
        if (Callouts.Pick(v, Random) is { } line) Speak?.Invoke(line);
    }

    /// <summary>
    /// <c>ai2_attack</c> [L]: a definite contact of the forced priority on <paramref name="target"/> (a previous forced
    /// target becomes an ordinary contact) and combat with it at once, without a startle, whatever its state, lock-in
    /// or team; a non-combatant only takes note. A passive AI fights once released.
    /// </summary>
    public void Force(Fighter target)
    {
        if (Forced is not null && Forced != target) Unforce();
        var contact = Knowledge.Post(ContactKind.Forced, ContactStrength.Definite, target.Position, target, ContactPriority.Forced, Clock);
        if (Profile.NonCombatant) return;
        Forced = target;
        Rise(contact, CharacterAlert.Combat);
        EnterCombat(contact);
    }

    /// <summary><c>ai2_setalert</c> [L]: the alert becomes <paramref name="level"/>, up or down (even below the minimum); no contact, no startle.</summary>
    public void SetAlert(CharacterAlert level) => Alert.Set(level, Clock);

    /// <summary>A tripped alarm group [L]: a strong alarm contact on <paramref name="cause"/>, new knowledge as any other; the alarm script once per life.</summary>
    public void Alarm(Fighter cause)
    {
        Before(cause);
        var contact = Knowledge.Post(ContactKind.Alarm, ContactStrength.Strong, cause.Position, cause, ContactPriority.Hostile, Clock);
        if (!_alarmed)
        {
            _alarmed = true;
            AlarmScriptDue = true;
        }
        Notify(contact);
    }

    /// <summary>
    /// Whether it looks this Perception phase: not while a lazy glance turns its body (until turned or the delay runs
    /// out: then at once); else on its staggered schedule, every 59 ticks on the job, 15 glancing or pursuing, 5 in combat.
    /// Called once per Perception phase.
    /// </summary>
    public bool WantsLook(int index)
    {
        if (VisionDelay > 0)
        {
            if (_turned) VisionDelay = 0;
            else VisionDelay--;
            return VisionDelay == 0;
        }
        if (Startled) return AiVision.LooksThisTick(Clock, index, AiVision.StartledPeriod);
        int period = State switch
        {
            AiState.Combat => CombatCheckPeriod,
            AiState.Pursuit => AiVision.PursuitPeriod,
            AiState.Glance => AiVision.GlancePeriod,
            _ => AiVision.LookPeriod,
        };
        return AiVision.LooksThisTick(Clock, index, period);
    }

    /// <summary>
    /// The decision for this tick. <paramref name="lockedIn"/>: the body stands on an IgnorePlayer path point;
    /// <paramref name="arrived"/>: the errand to <see cref="AiDecision.MoveTo"/> finished (or was skipped as stuck).
    /// </summary>
    public AiDecision Think(Fighter self, bool lockedIn, bool arrived)
    {
        _position = self.Position;
        _facing = self.Facing;
        LockedIn = lockedIn;
        if (AlarmRunning && State is AiState.Job or AiState.Glance or AiState.Pursuit)
        {
            if (State == AiState.Job) _jobLocation = Here;
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
        }
        else if (!AlarmRunning && State == AiState.Alarm) ReturnToJob();
        if (arrived && State == AiState.Pursuit && Mode == CharacterPursuit.GoTo) Arrive();
        if (State != AiState.Job || LookAt is { Alive: false }) LookAt = null;

        var decision = State switch
        {
            AiState.Job when LookAt is { } look => new AiDecision(AiState.Job, null, false, Toward(look.Position), null, null, "look at"),
            AiState.Job => new AiDecision(AiState.Job, null, false, null, null, null, ""),
            AiState.Alarm => new AiDecision(AiState.Alarm, null, false, null, null, null, ""),
            AiState.Combat when DeadTargetUntil >= 0 => new AiDecision(AiState.Combat, null, false, Toward(Focus!.LastKnown), null, null, "make sure"),
            AiState.Combat when LostSince >= 0 => new AiDecision(AiState.Combat, null, false, Toward(Focus!.LastKnown), null, null, "lost contact"),
            AiState.Combat => new AiDecision(AiState.Combat, null, false, null, CombatTarget, null, "fight"),
            AiState.Panic => Cower(),
            _ => Pursue(),
        };
        if (_play is { } play)
        {
            decision = decision with { Play = play };
            _play = null;
        }
        _turned = decision.Face is not { } face || MathF.Abs(Wrap(MathF.Atan2(face.X, face.Y) - self.Facing)) < TurnedTolerance;
        Activity = decision.Activity;
        return decision;
    }

    /// <summary>
    /// <paramref name="character"/> left the world: its contact goes; if it was the focus, the AI goes to its next
    /// hostile contact when it would pursue it, else back to its job [L].
    /// </summary>
    public void Forget(Fighter character)
    {
        bool focused = Focus?.Character == character || CombatTarget == character;
        if (focused) LostSince = -1;
        if (Forced == character) Forced = null;
        if (LookAt == character) LookAt = null;
        Knowledge.Remove(character);
        if (!focused) return;
        if (State == AiState.Panic)
        {
            Focus = null;
            PanicUntil = Math.Min(PanicUntil, Clock + PanicStopTicks);   // [L]: its cause is gone
            return;
        }
        if (State == AiState.Combat) Alert.LeaveCombat(Clock);
        Focus = null;
        CombatTarget = null;
        if (State != AiState.Alarm
            && Knowledge.Contacts.FirstOrDefault(c => c.Strength > ContactStrength.Forgotten && c.Priority >= ContactPriority.Hostile) is { } next)
        {
            Focus = next;
            if (DesirePursuit(Check.ChangeTarget))
            {
                _body = _lookAround = false;
                Delay = 0;
                Mode = CharacterPursuit.GoTo;
                BeginMode();
                return;
            }
        }
        if (State != AiState.Alarm) ReturnToJob();
    }

    /// <summary>
    /// <c>ai2_forget</c> with no character (assumed: "forget everything"): every contact goes, a forced target too; a fight,
    /// pursuit, glance or panic ends and the AI returns to its job (an alarm run goes on); leaving combat lets the alert
    /// fall as usual. Only new knowledge brings it back.
    /// </summary>
    public void ForgetAll()
    {
        if (State == AiState.Combat) Alert.LeaveCombat(Clock);
        Knowledge = new AiKnowledge(_timers, Profile.Omniscient);
        Forced = LookAt = null;
        InMelee = false;
        if (State != AiState.Alarm) ReturnToJob();
        else
        {
            Focus = null;
            CombatTarget = null;
        }
    }

    /// <summary>
    /// <c>ai2_makeaware</c> (assumed: the AI learns where <paramref name="target"/> is, as a sighting): a definite contact,
    /// as if it saw it, when the target is hostile to it either way; nothing for a friend.
    /// </summary>
    public void MakeAware(Fighter target, bool hostile) => See(target, Sighting.Sight, hostile);

    /// <summary>
    /// <c>ai2_dopath</c> [L]: the current state — combat, a pursuit or glance, a panic — is left for the path (the job
    /// state), keeping what it knows; leaving combat lets the alert fall as usual. Only new knowledge brings it back.
    /// </summary>
    public void LeaveForPath()
    {
        if (State == AiState.Combat) Alert.LeaveCombat(Clock);
        if (State != AiState.Alarm) ReturnToJob();
    }

    private Vector3 Here => Body?.Position ?? _position;

    private float Facing => Body?.Facing ?? _facing;

    /// <summary>A revived character: fresh knowledge, its initial alert, its job.</summary>
    public void Reset()
    {
        Knowledge = new AiKnowledge(_timers, Profile.Omniscient);
        Alert = new AiAlert(Profile.InitialAlert, Profile.MinimumAlert, _timers);
        Unimportant = new UnimportantCounter();
        LockedIn = AlarmRunning = false;
        _saidAlert = _fought = CombatScriptDue = _alarmed = AlarmScriptDue = false;
        Forced = LookAt = null;
        _alertLineAt = _startledAt = -1;
        _play = null;
        InMelee = _tauntBody = WildShotDue = OutOfAmmoRan = false;
        PunchedAt = int.MinValue;
        _meleeAt = _hitTargetAt = int.MinValue;
        _meleeBy = null;
        LostSince = AlarmFightUntil = -1;
        AlarmDamage = 0;
        ReturnToJob();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Clock);
        hasher.Add((int)State | (int)Mode << 4 | (_pursueDanger ? 1 << 8 : 0) | (_certain ? 1 << 9 : 0) | (_body ? 1 << 10 : 0)
                   | (_lookAround ? 1 << 11 : 0) | (_turned ? 1 << 12 : 0) | (LockedIn ? 1 << 13 : 0) | (AlarmRunning ? 1 << 14 : 0));
        hasher.Add(Delay);
        hasher.Add(VisionDelay);
        hasher.Add(Focus is null ? -2 : Focus.Character?.Id ?? -1);
        hasher.Add(CombatTarget?.Id ?? -1);
        hasher.Add(_scanUntil);
        hasher.Add(_scanBase);
        hasher.Add(_scanOffset);
        hasher.Add(_jobLocation ?? new Vector3(float.NaN));
        hasher.Add((_saidAlert ? 1 : 0) | (_fought ? 2 : 0) | (_checkedBody ? 4 : 0) | (CombatScriptDue ? 8 : 0) | (_alarmed ? 16 : 0)
                   | (AlarmScriptDue ? 32 : 0) | (WildShotDue ? 64 : 0) | (OutOfAmmoRan ? 128 : 0));
        hasher.Add(Forced?.Id ?? -1);
        hasher.Add(LookAt?.Id ?? -1);
        hasher.Add(_alertLineAt);
        hasher.Add(_startledAt);
        hasher.Add(_pursueSay);
        hasher.Add(_cowerSay);
        hasher.Add(PanicUntil);
        hasher.Add((int?)_play ?? -1);
        hasher.Add((InMelee ? 1 : 0) | (_tauntBody ? 2 : 0));
        hasher.Add(PunchedAt);
        hasher.Add(DeadTargetUntil);
        hasher.Add(LostSince);
        hasher.Add(AlarmFightUntil);
        hasher.Add(AlarmDamage);
        hasher.Add(_hitTargetAt);
        hasher.Add(_targetSince);
        hasher.Add(_meleeAt);
        hasher.Add(_meleeBy?.Id ?? -1);
        Knowledge.Hash(hasher);
        Alert.Hash(hasher);
        Unimportant.Hash(hasher);
    }

    /// <summary>R-Knowledge: new knowledge in each state.</summary>
    private void Notify(AiContact contact)
    {
        if (Profile.NonCombatant)
        {
            NotifyNonCombatant(contact);
            return;
        }
        switch (State)
        {
            case AiState.Job:
                NotifyCasual(contact);
                break;
            case AiState.Glance or AiState.Pursuit:
                NotifyPursuit(contact);
                break;
            case AiState.Alarm:
                // R-Alarm [L]: beyond the ignore distance only the alert; nearer than the attack distance (0 in every
                // profile) it fights back; damage past the threshold too (TookDamage).
                if (contact == Knowledge.Top) Alert.Raise(AiAlert.For(contact.Kind), Clock);
                if (contact.Character is { Alive: true } c && Distance(c) < Profile.Combat.Alarm.EnemyAttackDistance) FightBack(contact);
                break;
        }
    }

    /// <summary>R-Alert in the casual states [L]: the alert, combat, and (on the job) the start of a pursuit.</summary>
    private void NotifyCasual(AiContact contact)
    {
        if (State == AiState.Job && LockedIn) return;
        if (contact != Knowledge.Top || contact.Strength <= ContactStrength.Forgotten) return;
        var to = AiAlert.For(contact.Kind);
        if (to >= Alert.Level)
        {
            Rise(contact, to);
            if (to == CharacterAlert.Combat && contact.Character is { Alive: true })
            {
                EnterCombat(contact);
                return;
            }
        }
        if (Alert.Level == CharacterAlert.Lull) return;
        if (State == AiState.Job) EnterPursuit(contact);
    }

    /// <summary>R-Alert, R-Startle, R-Callouts [L]: the alert rises to <paramref name="to"/> because of <paramref name="contact"/>.</summary>
    private void Rise(AiContact contact, CharacterAlert to)
    {
        bool rose = Alert.Raise(to, Clock);
        bool startled = rose && Alert.Level >= CharacterAlert.High && Startle(contact);
        if (!rose || _saidAlert) return;
        // R-Callouts [L]: the startle line at once when startled or fully alerted, else the alert line soon.
        if (startled || Alert.Level == CharacterAlert.Combat)
        {
            Say(AiVocalisation.Startle);
            _saidAlert = true;
            _alertLineAt = -1;
        }
        else if (_alertLineAt < 0) _alertLineAt = Clock + Random.Next(AlertLineMin, AlertLineMax);
    }

    /// <summary>The forced target died, left, was forgotten or replaced: its contact becomes an ordinary one.</summary>
    private void Unforce()
    {
        if (Forced is { } old && Knowledge.Find(old) is { } contact)
            Knowledge.Prioritize(contact, contact.HurtUs ? ContactPriority.HostileThreat : ContactPriority.Hostile);
        Forced = null;
    }

    /// <summary>R-Investigate: new knowledge while glancing or pursuing [L].</summary>
    private void NotifyPursuit(AiContact contact)
    {
        NotifyCasual(contact);
        if (contact != Knowledge.Top || State is not (AiState.Glance or AiState.Pursuit)) return;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        var best = Knowledge.Top;
        if (best != Focus)
        {
            if (best is not { Priority: >= ContactPriority.Hostile, Strength: > ContactStrength.Forgotten }) return;
            Focus = best;   // a new, more important threat
        }
        // [L]: new or more important, it goes there at once (also mid-glance) if it is within the pursuit distance of its job.
        if (!DesirePursuit(Check.ChangeTarget)) return;
        _body = _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    private void EnterCombat(AiContact contact)
    {
        if (Profile.NonCombatant) return;
        if (State == AiState.Job) _jobLocation = Here;
        if (!_fought)
        {
            _fought = true;
            CombatScriptDue = true;   // the CHAR combat script, once per life
        }
        bool fighting = State == AiState.Combat;   // a switch is no new combat: no second wild shot
        State = AiState.Combat;
        _targetSince = Clock;
        _hitTargetAt = int.MinValue;
        LostSince = -1;
        if (!fighting) WildShotDue = contact.Priority != ContactPriority.Forced && _startledAt >= 0 && Clock - _startledAt < StartledTicks;
        Focus = contact;
        CombatTarget = contact.Character;
        DeadTargetUntil = -1;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
    }

    /// <summary>The start of a pursuit [L]: at once to a danger within reach, else a glance first.</summary>
    private void EnterPursuit(AiContact contact)
    {
        if (State == AiState.Job) _jobLocation = Here;
        Focus = contact;
        CombatTarget = null;
        DeadTargetUntil = -1;
        _body = _lookAround = false;
        _certain = contact.Highest >= ContactStrength.Definite;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        _pursueSay = PursueLineFirst;
        Delay = 0;
        if (_pursueDanger && DesirePursuit(Check.Initial))
        {
            State = AiState.Pursuit;
            Mode = CharacterPursuit.GoTo;
        }
        else
        {
            State = AiState.Glance;
            Mode = CharacterPursuit.Glance;
            Delay = GlanceTicks(contact.Kind);
            if (!_pursueDanger) VisionDelay = Delay;   // a lazy glance: no looks until the body has turned
        }
        ChangeMode();
        BeginMode();
        // The last Think's turn state is stale (a job decision counts as turned): measure it against the glance.
        if (VisionDelay > 0) _turned = MathF.Abs(Wrap(_scanBase - Facing)) < TurnedTolerance;
    }

    /// <summary>Starts <see cref="Mode"/>.</summary>
    private void BeginMode()
    {
        switch (Mode)
        {
            case CharacterPursuit.Forget:
                Lost();
                return;
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (State != AiState.Glance) State = AiState.Pursuit;
                _scanBase = Focus is { } f ? MathF.Atan2(f.LastKnown.X - Here.X, f.LastKnown.Z - Here.Z) : 0;
                _scanOffset = 0;
                _scanUntil = State == AiState.Glance ? int.MaxValue : Clock;   // a first glance looks straight at it
                return;
            default:
                State = AiState.Pursuit;   // GoTo, and Wait, Move, Hunt: stand still [L]
                return;
        }
    }

    /// <summary>A timed mode ran out [L].</summary>
    private void NextMode()
    {
        if (State == AiState.Glance)
        {
            State = AiState.Pursuit;
            Mode = DesirePursuit(Check.PostGlance) ? CharacterPursuit.GoTo : CharacterPursuit.Forget;
            BeginMode();
        }
        else if (_lookAround)
        {
            _lookAround = false;
            if (_body || !DesirePursuit(Check.PostArrival))
            {
                Mode = CharacterPursuit.Forget;
                BeginMode();
            }
            else if (ChangeMode()) BeginMode();
        }
    }

    /// <summary>Reached the contact (or the body): the look-around, or the look at the body.</summary>
    private void Arrive()
    {
        Mode = CharacterPursuit.Look;
        _lookAround = true;
        _checkedBody = false;
        Delay = _body ? Math.Max(1, Profile.Class.InvestigateBodyDelay) : LookAroundTicks;
        BeginMode();
    }

    /// <summary>The focus contact weakened [L].</summary>
    private void Degraded(AiContact contact)
    {
        if (State == AiState.Panic)
        {
            if (contact.Strength <= ContactStrength.Forgotten) PanicUntil = Math.Min(PanicUntil, Clock + PanicStopTicks);
        }
        else if (State == AiState.Combat)
        {
            if (contact.Strength == ContactStrength.Dead) TargetDied();
            else if (contact.Strength < ContactStrength.Definite && LostSince < 0) LostContact();
        }
        else if (State is AiState.Glance or AiState.Pursuit && ChangeMode()) BeginMode();
    }

    /// <summary>
    /// The target died: another definite contact to fight; else, with a loaded gun and not hand to hand, it makes sure
    /// for the class's DeadMakeSureDelay first [L]; then <see cref="AfterDeath"/>.
    /// </summary>
    private void TargetDied()
    {
        if (AlarmFightUntil >= 0 && AlarmRunning)
        {
            ResumeAlarm();
            return;
        }
        LostSince = -1;
        var dead = Focus!;
        if (Best(ContactStrength.Strong, dead) is { Strength: ContactStrength.Definite } next)
        {
            EnterCombat(next);
            return;
        }
        if (!InMelee && Body is { Weapon: { Empty: false } } && Profile.Class.DeadMakeSureDelay > 0)
        {
            DeadTargetUntil = Clock + Profile.Class.DeadMakeSureDelay;
            CombatTarget = null;
            return;
        }
        AfterDeath(dead);
    }

    /// <summary>After its target died (and it made sure): another strong contact to pursue, else the body [L].</summary>
    private void AfterDeath(AiContact dead)
    {
        var next = Best(ContactStrength.Strong, dead);
        if (next is { Strength: ContactStrength.Definite })
        {
            EnterCombat(next);
            return;
        }
        CombatTarget = null;
        WildShotDue = false;
        Alert.LeaveCombat(Clock);
        if (next is not null)
        {
            State = AiState.Pursuit;
            EnterPursuit(next);
            return;
        }
        State = AiState.Pursuit;
        Focus = dead;
        CombatTarget = null;
        _body = true;
        _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    /// <summary>
    /// Ruling "Target switching" [L]: not for a forced target, a dead one or one being lost. A gunman's melee attacker of
    /// the last <see cref="MeleePreferTicks"/> (seen for certain) first; else a definite hostile contact of at least the
    /// target's priority nearer than <see cref="SwitchCloser"/> × the target's distance, or merely nearer once this AI has
    /// not hurt its target for <see cref="SwitchUnhitTicks"/>; the nearest such, then the lower id.
    /// </summary>
    private void SwitchTarget()
    {
        if (Forced is not null || DeadTargetUntil >= 0 || CombatTarget is not { Alive: true } target || Focus is not { } current) return;
        AiContact? best = null;
        bool gunman = Body is { } body && MeleeSwitch.UsableGun(body);
        if (gunman && MeleeAttacker == target) return;   // it stays on the one hitting it: no flapping with a nearer contact
        if (gunman && MeleeAttacker is { } m && Knowledge.Find(m) is { Strength: ContactStrength.Definite } mc)
            best = mc;
        else
        {
            float d = Distance(target);
            bool stale = Clock - Math.Max(_hitTargetAt, _targetSince) >= SwitchUnhitTicks;
            float bestD = float.MaxValue;
            foreach (var c in Knowledge.Contacts)
            {
                if (c == current || c.Character is not { Alive: true } ch || c.Strength != ContactStrength.Definite
                    || c.Priority < current.Priority || c.Priority < ContactPriority.Hostile) continue;
                float dc = Distance(ch);
                if (!(dc < SwitchCloser * d || stale && dc < d)) continue;
                if (dc < bestD || dc == bestD && ch.Id < best!.Character!.Id) (best, bestD) = (c, dc);
            }
        }
        if (best is not null) EnterCombat(best);
    }

    private float Distance(Fighter f) => Vector2.Distance(new Vector2(Here.X, Here.Z), f.Ground);

    /// <summary>
    /// The target is no longer definite [L]: another definite contact is fought at once; else the AI waits the class's
    /// LostContactDelay facing where it last saw the target (<see cref="LosingTarget"/>), then pursues it from where it
    /// actually is (D9).
    /// </summary>
    private void LostContact()
    {
        if (AlarmFightUntil >= 0 && AlarmRunning)
        {
            ResumeAlarm();
            return;
        }
        var target = Focus!;
        if (target.Priority != ContactPriority.Forced && Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        if (Profile.Class.LostContactDelay > 0 && target.Character is { Alive: true })
        {
            LostSince = Clock;
            return;
        }
        Pursue(target);
    }

    /// <summary>During the delay: seen again, it fights on; another definite contact is fought; at its end, D9.</summary>
    private void LosingTarget()
    {
        var target = Focus!;
        if (target.Strength == ContactStrength.Definite)
        {
            LostSince = -1;
            return;
        }
        if (target.Priority != ContactPriority.Forced && Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        if (Clock - LostSince < Profile.Class.LostContactDelay) return;
        LostSince = -1;
        // D9 [L]; ours: not while she is cloaked, or a cloak would not shake a pursuit.
        if (target.Character is { Alive: true, Unseen: false } where) target.LastKnown = where.Position;
        Pursue(target);
    }

    private void Pursue(AiContact target)
    {
        WildShotDue = false;
        Alert.LeaveCombat(Clock);
        State = AiState.Pursuit;
        EnterPursuit(target);
    }

    /// <summary>The most important other living hostile contact at least <paramref name="strength"/>.</summary>
    private AiContact? Best(ContactStrength strength, AiContact except) =>
        Knowledge.Contacts.FirstOrDefault(c => c != except && c.Character is { Alive: true } && c.Strength >= strength
                                               && c.Priority >= ContactPriority.Hostile);

    /// <summary>The pursuit mode for the focus's strength and the alert [L]; true when it changed.</summary>
    private bool ChangeMode()
    {
        if (Delay > 0 || Focus is not { } focus) return false;
        CharacterPursuit next;
        bool forced = false;
        if (Mode == CharacterPursuit.Forget)
        {
            next = Mode;
            forced = true;
        }
        else
        {
            bool seen = Alert.Level >= CharacterAlert.Medium;
            switch (focus.Strength)
            {
                case ContactStrength.Definite or ContactStrength.Strong or ContactStrength.Weak:
                    if (focus.Strength == ContactStrength.Definite) _certain = true;
                    next = Profile.PursuitFor(focus.Strength, seen);
                    break;
                case ContactStrength.Forgotten:
                    if (Profile.Lost == CharacterLostBehavior.KeepLooking) return false;
                    next = CharacterPursuit.Forget;
                    forced = true;
                    break;
                default:
                    // Dead: walk to the body, look, return (the original went back to the body for ever [L]).
                    _body = true;
                    _lookAround = false;
                    Mode = CharacterPursuit.GoTo;
                    return true;
            }
        }
        if (next == CharacterPursuit.None) return false;
        if (next != CharacterPursuit.Forget && next == Mode) return false;
        if (Mode == CharacterPursuit.GoTo && !forced) return false;   // a GoTo is not interrupted
        Mode = next;
        return true;
    }

    /// <summary>
    /// Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance (by
    /// <see cref="PathDistance"/> when it has one).
    /// </summary>
    private bool DesirePursuit(Check check)
    {
        if (Focus is { Priority: ContactPriority.Forced }) return true;   // the script's order stands
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // [L] After arriving, or for new knowledge while glancing or pursuing: from where it stands back to where it left
        // its job, and no route back pursues too; before: from where it stands to the contact, only along a route.
        // Path distances on the room graph (5b-2); straight lines without navigation (5b-1).
        if (check is Check.PostArrival or Check.ChangeTarget)
        {
            if (_jobLocation is not { } job) return true;
            if (PathDistance is null) return Vector3.Distance(Here, job) < limit;
            return PathDistance(Here, job, float.PositiveInfinity) is not { } back || back < limit;
        }
        if (Focus is not { } f) return false;
        if (PathDistance is null) return Vector3.Distance(Here, f.LastKnown) < limit;
        return PathDistance(Here, f.LastKnown, limit) is { } way && way < limit;
    }

    /// <summary>The lost behaviour [L]: an alarm run if it was certain of the enemy and finds a console, else the job.</summary>
    private void Lost()
    {
        if (!_body && Profile.Lost == CharacterLostBehavior.FindAlarm && _certain && StartAlarm?.Invoke() == true)
        {
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
            AlarmRunning = true;
            return;
        }
        ReturnToJob();
    }

    private void ReturnToJob()
    {
        LostSince = AlarmFightUntil = -1;
        AlarmDamage = 0;
        State = AiState.Job;
        WildShotDue = false;
        Focus = null;
        CombatTarget = null;
        DeadTargetUntil = -1;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
        _jobLocation = null;
    }

    /// <summary>Remembers the highest strength known of <paramref name="character"/> before a post (a startle needs a first sighting).</summary>
    private void Before(Fighter? character) => _known = Knowledge.Find(character)?.Highest ?? ContactStrength.Forgotten;

    /// <summary>R-Startle [L]: the animation to play, if this rise startles it.</summary>
    private bool Startle(AiContact contact)
    {
        if ((Profile.Class.Flags & OnccAiFlags.NoStartleAnim) != 0 || contact.Priority == ContactPriority.Forced) return false;
        if (contact.Highest <= _known && contact.Highest >= ContactStrength.Definite) return false;   // seen before
        if (Alert.FirstAlertedAt >= 0 && Clock > Alert.FirstAlertedAt + StartleWindowTicks) return false;
        if (_startledAt >= 0 && Clock - _startledAt < StartledTicks) return false;
        var type = StartleFor(MathF.Atan2(contact.LastKnown.X - Here.X, contact.LastKnown.Z - Here.Z) - Facing);
        if (CanPlay is { } can && !can(type)) return false;
        _play = type;
        _startledAt = Clock;
        return true;
    }

    /// <summary>R-Panic [L]: a non-combatant's new knowledge.</summary>
    private void NotifyNonCombatant(AiContact contact)
    {
        if (contact.Strength <= ContactStrength.Forgotten || contact.Character is null) return;
        int ticks = contact.Kind switch
        {
            ContactKind.MeleeSound => Profile.Combat.Panic.Melee,
            ContactKind.GunshotSound => Profile.Combat.Panic.GunFire,
            ContactKind.Sight => Profile.Combat.Panic.Sight,
            ContactKind.HitMelee or ContactKind.HitGun => Profile.Combat.Panic.Hurt,
            _ => -1,
        };
        if (ticks < 0) return;
        bool hurt = contact.Kind is ContactKind.HitMelee or ContactKind.HitGun;
        if (!hurt && Vector3.Distance(Here, contact.LastKnown) > Profile.EnemyRange) return;   // too far to worry
        if (State != AiState.Panic)
        {
            if (State == AiState.Job) _jobLocation = Here;
            State = AiState.Panic;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
            _cowerSay = CowerLineFirst;
            Focus = null;
        }
        PanicUntil = Math.Max(PanicUntil, Clock + Random.Next(ticks, ticks + ticks / 2 + 1));
        if (Focus is null || contact.Strength > Focus.Strength) Focus = contact;   // the most disturbing cause
    }

    /// <summary>The timed lines [L]: the alert line, the pursue line, the check-body line, the cower line.</summary>
    private void Lines()
    {
        if (_alertLineAt >= 0 && Clock >= _alertLineAt)
        {
            _alertLineAt = -1;
            _saidAlert = true;
            Say(AiVocalisation.Alert);
        }
        if (State == AiState.Pursuit && !_body && Mode is CharacterPursuit.Look or CharacterPursuit.Wait or CharacterPursuit.Move
                or CharacterPursuit.Hunt && _pursueSay > 0 && --_pursueSay == 0)
        {
            Say(AiVocalisation.Pursue);
            _pursueSay = Random.Next(PursueLineMin, PursueLineMax);
        }
        if (State == AiState.Pursuit && _body && _lookAround && !_checkedBody && Delay < Profile.Class.InvestigateBodyDelay / 2)
        {
            _checkedBody = true;
            if (_tauntBody)
            {
                // [L] the taunt over the body of a target it killed hand to hand: its chance, standing, a class with a taunt.
                _tauntBody = false;
                bool standing = Body is null || Reactions.StanceOf(Body.Controller) == Stance.Standing;
                if (Random.Next(100) < Profile.Class.DeadTauntChance && standing && CanPlay?.Invoke(AnimationType.Taunt) != false)
                    _play = AnimationType.Taunt;
            }
            Say(AiVocalisation.CheckBody);
        }
        if (State == AiState.Panic && _cowerSay > 0 && --_cowerSay == 0)
        {
            Say(AiVocalisation.Cower);
            _cowerSay = Random.Next(CowerLineMin, CowerLineMax);
        }
    }

    /// <summary>The decision while panicking: face away from its cause (stand where it is).</summary>
    private AiDecision Cower()
    {
        Vector2? away = null;
        if (Focus is { } cause)
        {
            var d = new Vector2(Here.X - cause.LastKnown.X, Here.Z - cause.LastKnown.Z);
            if (d.LengthSquared() > 1e-6f) away = Vector2.Normalize(d);
        }
        return new AiDecision(AiState.Panic, null, false, away, null, null, $"panic {Math.Max(0, PanicUntil - Clock)}");
    }

    /// <summary>The decision while glancing or pursuing.</summary>
    private AiDecision Pursue()
    {
        var focus = Focus!;
        switch (Mode)
        {
            case CharacterPursuit.GoTo:
                return new AiDecision(State, focus.LastKnown, _pursueDanger, null, null, null, _body ? "check body" : "pursuit GoTo");
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (Clock >= _scanUntil)
                {
                    float range = (_lookAround && !_body ? LookAroundAngle : ScanAngle) * MathF.PI / 180;
                    _scanOffset = (float)(Random.NextDouble() * 2 - 1) * range;
                    _scanUntil = Clock + Random.Next(LookMinTicks, LookMaxTicks + 1);
                }
                float angle = _scanBase + _scanOffset;
                string text = State == AiState.Glance ? $"glance {Delay}" : _lookAround ? $"look around {Delay}" : $"pursuit {Mode}";
                return new AiDecision(State, null, false, new Vector2(MathF.Sin(angle), MathF.Cos(angle)), null, null, text);
            default:
                return new AiDecision(State, null, false, null, null, null, $"pursuit {Mode}");
        }
    }

    /// <summary>The horizontal direction (x, z) from where it stands to <paramref name="at"/> (null when there).</summary>
    private Vector2? Toward(Vector3 at)
    {
        var d = new Vector2(at.X - Here.X, at.Z - Here.Z);
        return d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : null;
    }

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
