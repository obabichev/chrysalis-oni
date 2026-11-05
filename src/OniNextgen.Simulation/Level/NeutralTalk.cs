using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Neutral character interactions (scripted-characters.md §8; R-Neutral, the 5a minimum; spec §7.14): a living AI with
/// a NEUT behaviour (its placement's neutral id), not passive, not driven by anything else and not hostile to the player.
/// <list type="bullet">
/// <item>Trigger: every <see cref="CheckTicks"/> ticks while the player is within the trigger range and the level does
/// not block the line between their pelvises; an enemy of the neutral within its enemy range postpones the check by
/// <see cref="EnemyScareTicks"/> ticks. The use key also triggers it within <see cref="ManualRange"/> units and
/// <see cref="ManualAngle"/> of the player's facing (<see cref="CanTalk"/>, <see cref="Start"/>). The neutral says its
/// trigger line and runs towards the player (stopping at <see cref="ClosestRange"/>); it gives up when it gets farther
/// than its follow range from where it started (no new automatic trigger for <see cref="DisableTicks"/>) or the player
/// gets farther than 1.5 × the trigger range.</item>
/// <item>The conversation starts once the player has accepted it with the use key (as in the original) and the neutral
/// is within its talk range with a clear line: both stand and face each other (the player's own input is suspended),
/// the lines play in order through the dialogue system (a line waits while another is playing), the speaker plays
/// the line's animation type (ActTalk 202 …) and the other character its other type; a give-items line hands the
/// rewards to the player at once (clips, cells, hypos; shield, cloak, LSI; a weapon in her hand when she has none,
/// else on the floor). A line holds until its dialogue (or, without speech, its animation) is over.</item>
/// <item>The end: the neutral returns to its job and its AfterTalk function runs with its name; it never talks again.
/// An enemy within the enemy range (checked every <see cref="EnemyCheckTicks"/> ticks) or a death
/// aborts the talk with the enemy or abort line; NoResume forbids a second try once the conversation has begun,
/// NoResumeAfterGive once the items are given; an aborted talk resumes at the first line not finished.</item>
/// </list>
/// Simplified (5a): the walk-up and give animations of give-items lines, the hail animation and the player's keys
/// aborting a talk are left out; Uninterruptible therefore changes nothing.
/// </summary>
public sealed partial class NeutralTalk : ILevelSystem
{
    public const int CheckTicks = 30, EnemyScareTicks = 300, EnemyCheckTicks = 10, DisableTicks = 180, GiveUpTicks = 600;
    public const float ManualRange = 35, ClosestRange = 25;
    public static readonly float ManualAngle = 60 * MathF.PI / 180;

    private readonly LevelWorld _world;
    private readonly Dictionary<ScriptCharacter, Memory> _memory = new();
    private readonly Dictionary<ScriptCharacter, NeutralBehavior?> _assigned = new();
    private Session? _session;

    public NeutralTalk(LevelWorld world) => _world = world;

    /// <summary>The conversation itself is running (the lines; the player stands).</summary>
    public bool Talking => _session is { Line: >= 0 };

    /// <summary>The neutral of the running interaction (approaching or talking).</summary>
    public ScriptCharacter? Partner => _session?.Neutral;

    /// <summary>The neutral's behaviour (the one <c>ai2_neutralbehavior</c> gave it, else its placement's NEUT id), or null.</summary>
    public NeutralBehavior? BehaviorOf(ScriptCharacter c) =>
        _assigned.TryGetValue(c, out var assigned) ? assigned
        : c.Placement is { NeutralId: >= 0 } p && _world.Data.Characters.Neutrals.TryGetValue(p.NeutralId, out var b) ? b : null;

    /// <summary>
    /// Whether the use key would talk to <paramref name="neutral"/>: the neutral already approaching her, or one that may
    /// run its interaction, within <see cref="ManualRange"/> and <see cref="ManualAngle"/> of her facing (and in sight).
    /// </summary>
    public bool CanTalk(Fighter player, ScriptCharacter neutral)
    {
        if (_session is { } s)
        {
            if (s.Neutral != neutral || s.Line >= 0) return false;
        }
        else if (!Eligible(neutral, player, automatic: false)) return false;
        var delta = neutral.Fighter.Position - player.Position;
        if (delta.LengthSquared() > ManualRange * ManualRange) return false;
        float angle = Consoles.Wrap(MathF.Atan2(delta.X, delta.Z) - player.Facing);
        return MathF.Abs(angle) <= ManualAngle && (_session is not null || InSight(neutral.Fighter, player));
    }

    /// <summary>The neutral the use key would talk to, or null.</summary>
    public ScriptCharacter? Candidate(Fighter player) =>
        _session is { Line: < 0 } s ? (CanTalk(player, s.Neutral) ? s.Neutral : null)
        : _session is null ? _world.Characters.All.FirstOrDefault(c => CanTalk(player, c)) : null;

    /// <summary>The use key on <paramref name="neutral"/>: its interaction starts (or goes on), accepted by the player.</summary>
    public bool Start(ScriptCharacter neutral)
    {
        if (_world.Player is not { } player || !CanTalk(player, neutral)) return false;
        if (_session is null) Begin(neutral);
        _session!.Accepted = true;
        return true;
    }

    /// <summary>
    /// <c>ai2_neutralbehavior c name</c>: the character's neutral behaviour becomes the level's NEUT of that name
    /// (case-insensitive), or none with <c>none</c> (levels 9 and 11 use only that, before sending the neutral on a run).
    /// An interaction it is in ends at once, without its AfterTalk (assumed); a new behaviour may talk again.
    /// </summary>
    public void Register(CommandRegistry commands)
    {
        commands.Register("ai2_neutralbehavior", "[ai_name:string | script_id:int] behavior:string", c =>
        {
            if (_world.Characters.Find(c.Arg(0)) is not { } who)
            {
                c.Missing("character", c.Str(0));
                return CommandResult.Done();
            }
            string name = c.Str(1);
            NeutralBehavior? behavior = null;
            if (!string.Equals(name, "none", StringComparison.OrdinalIgnoreCase))
            {
                behavior = _world.Data.Characters.Neutrals.Values.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
                if (behavior is null)
                {
                    c.Missing("neutral behavior", name);
                    return CommandResult.Done();
                }
            }
            if (_session?.Neutral == who) End(abort: false, hostile: false, completed: false);
            _assigned[who] = behavior;
            _memory.Remove(who);
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        if (_world.Player is not { Alive: true } player || !_world.Options.Scripts)
        {
            if (_session is not null) End(abort: true, hostile: false);
            return;
        }
        if (_session is null) Trigger(player);
        else StepSession(player);
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var (c, b) in _assigned.OrderBy(e => e.Key.Index))
        {
            hasher.Add(c.Index);
            hasher.Add(b?.NeutralId ?? -1);
        }
        foreach (var (c, m) in _memory.OrderBy(e => e.Key.Index))
        {
            hasher.Add(c.Index);
            hasher.Add(m.NextCheck);
            hasher.Add(m.DisabledUntil);
            hasher.Add(m.ResumeLine);
            hasher.Add(m.Done ? 1 : 0);
        }
        if (_session is not { } s) return;
        hasher.Add(s.Neutral.Index);
        hasher.Add(s.Line);
        hasher.Add((s.Accepted ? 1 : 0) | (s.LinePlayed ? 2 : 0));
        hasher.Add(s.GiveUp);
    }

    /// <summary>The automatic trigger: the first neutral (in creation order) whose check passes this tick.</summary>
    private void Trigger(Fighter player)
    {
        foreach (var c in _world.Characters.All)
        {
            if (!Eligible(c, player, automatic: true)) continue;
            var memory = Remember(c);
            var b = BehaviorOf(c)!;
            if (Vector3.Distance(c.Fighter.Position, player.Position) > b.TriggerRange || _world.Tick < memory.NextCheck) continue;
            memory.NextCheck = _world.Tick + CheckTicks;
            if (!InSight(c.Fighter, player)) continue;
            if (EnemyNear(c.Fighter, b))
            {
                memory.NextCheck = _world.Tick + EnemyScareTicks;
                continue;
            }
            Begin(c);
            return;
        }
    }

    private bool Eligible(ScriptCharacter c, Fighter player, bool automatic)
    {
        if (c.Fighter == player || !c.Fighter.Alive || BehaviorOf(c) is null) return false;
        if (c.Brain is not ScriptedBrain { Passive: false } || _world.AiPassive || c.Fighter.Driver is not null) return false;
        if (Teams.Hostile(c.Fighter.Team, player.Team)) return false;
        if (_memory.TryGetValue(c, out var m) && (m.Done || automatic && _world.Tick < m.DisabledUntil)) return false;
        return true;
    }

    private void Begin(ScriptCharacter neutral)
    {
        var b = BehaviorOf(neutral)!;
        var s = new Session(neutral, b, neutral.Fighter.Ground);
        _session = s;
        neutral.Fighter.Driver = RelinkNeutral();
        if (b.TriggerSpeech.Length > 0) _world.Sound.Say(b.TriggerSpeech, neutral.Fighter.Position);
    }

    private void StepSession(Fighter player)
    {
        var s = _session!;
        var neutral = s.Neutral.Fighter;
        var memory = Remember(s.Neutral);
        if (!neutral.Alive || !_world.Combat.Fighters.Contains(neutral) || neutral.Driver != s.NeutralDriver)
        {
            End(abort: true, hostile: false);
            return;
        }
        if (_world.Tick >= s.LastEnemyCheck + EnemyCheckTicks)
        {
            s.LastEnemyCheck = _world.Tick;
            if (EnemyNear(neutral, s.Behavior))
            {
                End(abort: true, hostile: true);
                return;
            }
        }
        if (s.Line < 0)
        {
            Approach(s, player, memory);
            return;
        }
        if (s.Line >= s.Behavior.Lines.Count)
        {
            memory.Done = true;
            End(abort: false, hostile: false);
            return;
        }
        var line = s.Behavior.Lines[s.Line];
        var (speaker, other) = line.PlayerSpeaks ? (player, neutral) : (neutral, player);
        // A line the sound library lacks plays as one without speech (a warning), so the talk cannot wait on it for ever.
        bool speech = line.Speech.Length > 0 && _world.Sound.HasLine(line.Speech);
        if (!s.LinePlayed)
        {
            if (line.Speech.Length > 0 && !speech) _world.Data.Sounds.Warn($"missing neutral line {line.Speech}");
            if (speech && !_world.Sound.Say(line.Speech, speaker.Position)) return;   // another line plays: wait
            s.LinePlayed = true;
            if (line.GivesItems)
            {
                Give(s.Behavior, neutral, player);
                memory.ResumeLine = s.Line + 1;
                if ((s.Behavior.Flags & NeutralFlags.NoResumeAfterGive) != 0) memory.Done = true;
            }
            else
            {
                if (line.Animation > 0) speaker.Controller.TryStart((AnimationType)line.Animation, force: true);
                if (line.OtherAnimation > 0) other.Controller.TryStart((AnimationType)line.OtherAnimation, force: true);
            }
            return;
        }
        bool speaking = speech && _world.Sound.DialoguePlaying && _world.Sound.DialogueLine == line.Speech;
        bool animating = !speech && line.Animation > 0 && speaker.Controller.Animation.Type == (AnimationType)line.Animation;
        if (speaking || animating) return;
        s.Line++;
        s.LinePlayed = false;
        memory.ResumeLine = s.Line;
    }

    /// <summary>The neutral comes to the player; the conversation starts once she accepted and they are close and in sight.</summary>
    private void Approach(Session s, Fighter player, Memory memory)
    {
        var neutral = s.Neutral.Fighter;
        float distance = Vector3.Distance(neutral.Position, player.Position);
        bool close = distance < s.Behavior.TalkRange && InSight(neutral, player);
        if (close && s.Accepted)
        {
            if (player.Driver is not null) return;   // she is busy (a console, a film): wait
            if ((s.Behavior.Flags & NeutralFlags.NoResume) != 0) memory.Done = true;
            player.Driver = RelinkPlayer();
            s.Line = memory.ResumeLine;
            s.LinePlayed = false;
            return;
        }
        if (close)
        {
            if (s.GiveUp > 0 && --s.GiveUp == 0) memory.DisabledUntil = _world.Tick + DisableTicks;
            return;
        }
        if (Vector2.Distance(neutral.Ground, s.TriggeredAt) > s.Behavior.FollowRange)
        {
            memory.DisabledUntil = _world.Tick + DisableTicks;
            End(abort: false, hostile: false, completed: false);
        }
        else if (distance > 1.5f * s.Behavior.TriggerRange) End(abort: false, hostile: false, completed: false);
    }

    /// <summary>The running interaction's driver of the neutral, made once per interaction, kept in it.</summary>
    /// <exception cref="SnapshotException">No interaction runs: only a damaged snapshot asks that.</exception>
    internal IBrain RelinkNeutral()
    {
        var s = _session ?? throw new SnapshotException("a neutral's driver without a conversation");
        return s.NeutralDriver ??= new DelegateBrain((_, self) => NeutralIntent(s, self));
    }

    /// <summary>The running conversation's driver of the player: she stands and faces the neutral. Made once per interaction, kept in it.</summary>
    /// <exception cref="SnapshotException">No interaction runs: only a damaged snapshot asks that.</exception>
    internal IBrain RelinkPlayer()
    {
        var s = _session ?? throw new SnapshotException("a player's conversation driver without a conversation");
        return s.PlayerDriver ??= new DelegateBrain((_, self) =>
            new CombatIntent(new MovementIntent(Vector2.Zero, Face: s.Neutral.Fighter.Ground - self.Ground)));
    }

    /// <summary>
    /// After a load: the running interaction's drivers, whoever holds them now. A session keeps them from the moment it makes them (the neutral's in
    /// <see cref="Begin"/>, the player's as its first line is chosen) and compares them with what the fighters hold.
    /// </summary>
    internal void RelinkSession()
    {
        if (_session is not { } s) return;
        RelinkNeutral();
        if (s.Line >= 0) RelinkPlayer();
    }

    internal bool IsNeutralDriver(IBrain driver) => _session?.NeutralDriver == driver;

    internal bool IsPlayerDriver(IBrain driver) => _session?.PlayerDriver == driver;

    /// <summary>What the neutral does during its interaction: run to the player, then stand facing her.</summary>
    private CombatIntent NeutralIntent(Session s, Fighter self)
    {
        if (_world.Player is not { } player) return CombatIntent.None;
        var to = player.Ground - self.Ground;
        bool close = Vector3.Distance(self.Position, player.Position) < s.Behavior.TalkRange && InSight(self, player);
        if (s.Line < 0 && !close && to.Length() > ClosestRange) return new CombatIntent(new MovementIntent(Vector2.Normalize(to)));
        return new CombatIntent(new MovementIntent(Vector2.Zero, Face: to));
    }

    /// <summary>
    /// The interaction ends: the drivers let go, the neutral returns to its job; an abort says the enemy or abort line
    /// and keeps it from triggering again for a while; a completed one runs its AfterTalk function.
    /// </summary>
    private void End(bool abort, bool hostile, bool completed = true)
    {
        var s = _session!;
        _session = null;
        var neutral = s.Neutral.Fighter;
        if (neutral.Driver == s.NeutralDriver) neutral.Driver = null;
        if (_world.Player is { } player && player.Driver == s.PlayerDriver && s.PlayerDriver is not null) player.Driver = null;
        var memory = Remember(s.Neutral);
        if (abort)
        {
            memory.DisabledUntil = _world.Tick + DisableTicks;
            string speech = hostile ? s.Behavior.EnemySpeech : memory.Done ? "" : s.Behavior.AbortSpeech;
            if (speech.Length > 0 && neutral.Alive) _world.Sound.Say(speech, neutral.Position);
        }
        if (neutral.Alive) (s.Neutral.Brain as ScriptedBrain)?.ReturnToJob();
        if (!abort && completed && s.Behavior.AfterTalk.Length > 0) _world.RunEvent(s.Behavior.AfterTalk, neutral, "neutral");
    }

    /// <summary>A give-items line: the behaviour's rewards to the player [L].</summary>
    private void Give(NeutralBehavior b, Fighter neutral, Fighter player)
    {
        var inventory = player.Inventory;
        inventory.Give(PowerUpKind.Ammo, b.RewardClips);
        inventory.Give(PowerUpKind.EnergyCell, b.RewardCells);
        inventory.Give(PowerUpKind.Hypo, b.RewardHypos);
        if ((b.RewardOther & 1) != 0) inventory.Give(PowerUpKind.Shield, 1);
        if ((b.RewardOther & 2) != 0) inventory.Give(PowerUpKind.Invisibility, 1);
        if ((b.RewardOther & 4) != 0) inventory.Lsi = true;
        if (b.RewardWeapon.Length == 0 || b.RewardWeapon == "none" || _world.Data.Armory.Find(b.RewardWeapon) is null) return;
        var weapon = _world.Data.Armory.Create(b.RewardWeapon);
        if (player.Weapon is null) player.Arm(weapon);
        else _world.Combat.AddItem(weapon, neutral.Position);
    }

    /// <summary>An enemy of the neutral (alive, hostile to its team) within its enemy range.</summary>
    private bool EnemyNear(Fighter neutral, NeutralBehavior b) =>
        b.EnemyRange > 0 && _world.Combat.Fighters.Any(f => f != neutral && f.Alive && Teams.Hostile(neutral.Team, f.Team)
                                                            && Vector3.Distance(f.Position, neutral.Position) <= b.EnemyRange);

    /// <summary>Nothing of the level between the two pelvises.</summary>
    private bool InSight(Fighter a, Fighter b) => _world.Combat.Level.Cast(Consoles.Pelvis(a), Consoles.Pelvis(b)) is null;

    private Memory Remember(ScriptCharacter c)
    {
        if (!_memory.TryGetValue(c, out var m)) _memory[c] = m = new Memory();
        return m;
    }

    private sealed class Memory
    {
        public int NextCheck { get; set; }
        public int DisabledUntil { get; set; }
        public int ResumeLine { get; set; }
        public bool Done { get; set; }
    }

    private sealed class Session(ScriptCharacter neutral, NeutralBehavior behavior, Vector2 triggeredAt)
    {
        public ScriptCharacter Neutral { get; } = neutral;
        public NeutralBehavior Behavior { get; } = behavior;
        public Vector2 TriggeredAt { get; } = triggeredAt;
        public IBrain? NeutralDriver { get; set; }
        public IBrain? PlayerDriver { get; set; }
        public bool Accepted { get; set; }
        public int GiveUp { get; set; } = GiveUpTicks;
        public int LastEnemyCheck { get; set; } = int.MinValue / 2;

        /// <summary>The line being spoken; −1 while the neutral approaches.</summary>
        public int Line { get; set; } = -1;
        public bool LinePlayed { get; set; }
    }
}
