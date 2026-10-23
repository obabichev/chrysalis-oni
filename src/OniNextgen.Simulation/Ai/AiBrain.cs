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
/// forgets. Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
/// then, if it would still pursue (alert and distance from where it left its job), the CHAR's pursuit mode for the
/// contact's strength and alert takes over; a forgotten contact runs the lost behaviour (return to the job, keep
/// looking, or run for an alarm if it was ever certain of the enemy). A contact's decay pauses while the AI goes to it
/// [L]. In combat the target's last known position follows the target; when its contact is no longer definite the AI
/// switches to another definite contact or pursues the target from where it actually is (D9), and its alert drops to
/// high; a target that dies gives way to another strong contact, else the AI walks to the body, looks for the class's
/// InvestigateBodyDelay and returns to its job (the original kept walking back to the body [L]: fixed). Non-combatants
/// never fight or pursue (Task 10 adds their panic).</para>
/// </summary>
public sealed class AiBrain
{
    /// <summary>The look-around on reaching a contact; the combat target check period; a Look mode's scan direction lasts this long [L].</summary>
    public const int LookAroundTicks = 600, CombatCheckPeriod = 5, LookMinTicks = 100, LookMaxTicks = 200;

    /// <summary>A pursuit arrives this close to the contact [L]; the look-around and the Look and Glance modes scan this far each way (degrees).</summary>
    public const float ArriveDistance = 12, LookAroundAngle = 70, ScanAngle = 45;

    /// <summary>A glance's body has turned once its facing is this close to the glance direction (radians).</summary>
    public const float TurnedTolerance = 0.1f;

    private enum Check { Initial, PostGlance, PostArrival, ChangeTarget }

    private readonly AiTimers _timers;
    private bool _pursueDanger, _certain, _body, _lookAround, _turned = true;
    private int _scanUntil;
    private float _scanBase, _scanOffset;
    private Vector3 _position;
    private Vector3? _jobLocation;

    public AiBrain(AiProfile profile)
    {
        Profile = profile;
        _timers = AiTimers.From(profile.Class);
        Knowledge = new AiKnowledge(_timers, profile.Omniscient);
        Alert = new AiAlert(profile.InitialAlert, profile.MinimumAlert, _timers);
        Random = new Random(profile.Seed);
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

    public AiAwareness Awareness => State switch
    {
        AiState.Job => AiAwareness.Unaware,
        AiState.Glance or AiState.Pursuit => AiAwareness.Suspicious,
        _ => AiAwareness.Alerted,
    };

    /// <summary>The label text of the last decision.</summary>
    public string Activity { get; private set; } = "";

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
        Alert.Step(Clock, State == AiState.Job && !LockedIn);
        if (State == AiState.Combat && CombatTarget is { Alive: true } target && focus is { Strength: ContactStrength.Definite })
            focus.LastKnown = target.Position;   // [L]: in combat it knows where the target is until it loses contact
        if (focus is not null && focus == Focus && focus.Strength < before) Degraded(focus);
        if (Delay > 0 && State is AiState.Glance or AiState.Pursuit && --Delay == 0) NextMode();
    }

    /// <summary>A look found <paramref name="target"/> (5b-1 perceives only characters hostile either way).</summary>
    public void See(Fighter target, Sighting sighting, bool hostile)
    {
        if (!hostile || sighting == Sighting.None) return;
        var c = sighting == Sighting.Sight
            ? Knowledge.Post(ContactKind.Sight, ContactStrength.Definite, target.Position, target, ContactPriority.Hostile, Clock)
            : Knowledge.Post(ContactKind.Glimpse, ContactStrength.Weak, target.Position, target, ContactPriority.Hostile, Clock);
        Notify(c);
    }

    /// <summary>A heard noise's contact (the AI system has already promoted a run of unimportant ones).</summary>
    public void Hear(HeardNoise heard, bool hostile)
    {
        if (!hostile) return;
        Notify(Knowledge.Post(heard.Kind, heard.Strength, heard.Where, heard.About, ContactPriority.Hostile, Clock));
    }

    /// <summary>It was hurt by <paramref name="attacker"/>: a definite (melee) or strong (gun) threat [L].</summary>
    public void Hurt(Fighter attacker, bool melee) => Notify(Knowledge.Hurt(attacker, melee, Clock));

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
        LockedIn = lockedIn;
        if (AlarmRunning && State is AiState.Job or AiState.Glance or AiState.Pursuit)
        {
            if (State == AiState.Job) _jobLocation = _position;
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
        }
        else if (!AlarmRunning && State == AiState.Alarm) ReturnToJob();
        if (arrived && State == AiState.Pursuit && Mode == CharacterPursuit.GoTo) Arrive();

        var decision = State switch
        {
            AiState.Job => new AiDecision(AiState.Job, null, false, null, null, null, ""),
            AiState.Alarm => new AiDecision(AiState.Alarm, null, false, null, null, null, ""),
            AiState.Combat => new AiDecision(AiState.Combat, null, false, null, CombatTarget, null, "fight"),
            _ => Pursue(),
        };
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
        Knowledge.Remove(character);
        if (!focused) return;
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

    /// <summary>A revived character: fresh knowledge, its initial alert, its job.</summary>
    public void Reset()
    {
        Knowledge = new AiKnowledge(_timers, Profile.Omniscient);
        Alert = new AiAlert(Profile.InitialAlert, Profile.MinimumAlert, _timers);
        Unimportant = new UnimportantCounter();
        LockedIn = AlarmRunning = false;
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
        Knowledge.Hash(hasher);
        Alert.Hash(hasher);
        Unimportant.Hash(hasher);
    }

    /// <summary>R-Knowledge: new knowledge in each state.</summary>
    private void Notify(AiContact contact)
    {
        switch (State)
        {
            case AiState.Job:
                NotifyCasual(contact);
                break;
            case AiState.Glance or AiState.Pursuit:
                NotifyPursuit(contact);
                break;
            case AiState.Alarm when contact.Kind is ContactKind.HitMelee or ContactKind.HitGun && contact == Knowledge.Top:
                // 5b-1 stand-in for the alarm state's rules (5b-4): it fights back when hurt, else runs on.
                Alert.Raise(CharacterAlert.Combat, Clock);
                EnterCombat(contact);
                break;
            case AiState.Alarm:
                if (contact == Knowledge.Top) Alert.Raise(AiAlert.For(contact.Kind), Clock);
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
            Alert.Raise(to, Clock);
            if (to == CharacterAlert.Combat && contact.Character is { Alive: true } && !Profile.NonCombatant)
            {
                EnterCombat(contact);
                return;
            }
        }
        if (Alert.Level == CharacterAlert.Lull || Profile.NonCombatant) return;
        if (State == AiState.Job) EnterPursuit(contact);
    }

    /// <summary>R-Investigate: new knowledge while glancing or pursuing [L].</summary>
    private void NotifyPursuit(AiContact contact)
    {
        NotifyCasual(contact);
        if (State is not (AiState.Glance or AiState.Pursuit)) return;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        var best = Knowledge.Top;
        if (best != Focus)
        {
            if (best is not { Priority: >= ContactPriority.Hostile, Strength: > ContactStrength.Forgotten }) return;
            Focus = best;   // a new, more important threat
        }
        if (!DesirePursuit(Check.ChangeTarget)) return;
        _body = _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    private void EnterCombat(AiContact contact)
    {
        if (Profile.NonCombatant) return;
        if (State == AiState.Job) _jobLocation = _position;
        State = AiState.Combat;
        Focus = contact;
        CombatTarget = contact.Character;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
    }

    /// <summary>The start of a pursuit [L]: at once to a danger within reach, else a glance first.</summary>
    private void EnterPursuit(AiContact contact)
    {
        if (State == AiState.Job) _jobLocation = _position;
        Focus = contact;
        CombatTarget = null;
        _body = _lookAround = false;
        _certain = contact.Highest >= ContactStrength.Definite;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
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
                _scanBase = Focus is { } f ? MathF.Atan2(f.LastKnown.X - _position.X, f.LastKnown.Z - _position.Z) : 0;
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
        Delay = _body ? Math.Max(1, Profile.Class.InvestigateBodyDelay) : LookAroundTicks;
        BeginMode();
    }

    /// <summary>The focus contact weakened [L].</summary>
    private void Degraded(AiContact contact)
    {
        if (State == AiState.Combat)
        {
            if (contact.Strength == ContactStrength.Dead) TargetDied();
            else if (contact.Strength < ContactStrength.Definite) LostContact();
        }
        else if (State is AiState.Glance or AiState.Pursuit && ChangeMode()) BeginMode();
    }

    /// <summary>The target died: another strong contact, else the body [L].</summary>
    private void TargetDied()
    {
        var dead = Focus!;
        var next = Best(ContactStrength.Strong, dead);
        if (next is { Strength: ContactStrength.Definite })
        {
            EnterCombat(next);
            return;
        }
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

    /// <summary>The target is no longer definite: another definite contact, else pursue it from where it is (D9) [L].</summary>
    private void LostContact()
    {
        var target = Focus!;
        if (Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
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

    /// <summary>Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance.</summary>
    private bool DesirePursuit(Check check)
    {
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // 5b-1: straight-line distances (5b-2: path distances). After arriving, or for a new target, measured from where
        // it left its job; before, from where it stands to the contact.
        if (check is Check.PostArrival or Check.ChangeTarget) return _jobLocation is not { } job || Vector3.Distance(_position, job) < limit;
        return Focus is { } f && Vector3.Distance(_position, f.LastKnown) < limit;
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
        State = AiState.Job;
        Focus = null;
        CombatTarget = null;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
        _jobLocation = null;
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

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
