using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The AIs' perception (ruling "Perception phase"; R-Vision, R-Hearing, R-Knowledge): in every Perception phase, for
/// each living scripted AI that is not passive (its own or the level's switch, or a cutscene's), in creation order: its
/// clock and decay (<see cref="AiBrain.Tick"/>); the previous tick's hits and shots that hurt it (melee hits as definite,
/// shots as strong threats on the attacker, unless a friend hurt it [L]); every noise of the previous tick it hears
/// (<see cref="AiHearing.Hear"/> with its class's acuity: by a clear line or the noise's room-graph sound field, one per
/// noise shared by every hearer; the interim door rule without navigation), in emission order, about characters
/// hostile to it or it to them (the player not while it ignores her; noises without a cause only when they are danger,
/// melee or gunshot noises [L]), where a run of unimportant noises from one cause is promoted to an interesting one
/// (<see cref="UnimportantCounter"/>, the BSL variables <c>ai2_stopignoring_count</c> and <c>ai2_stopignoring_time</c>
/// [L]); and, when its look schedule says so (<see cref="AiBrain.WantsLook"/>), a look at every such character
/// (<see cref="AiVision.Look"/>; a contact already definite stays seen in the wider cone). A character that leaves the
/// world is forgotten by every AI; a revived one starts afresh. The CHAR event scripts the AIs make due (the combat
/// script when one first fights in a life, the alarm script when one first receives an alarm contact) are queued and
/// run in the Scripts phase, after the scheduler, in order (<see cref="LevelWorld.RunEvent"/>; ai.md §1.1).
/// <para>The script hooks (Task 11; ai.md §3.1): <c>ai2_attack</c> (registered by <see cref="ScriptedBrains"/>) forces a
/// target (<see cref="AiBrain.Force"/>); <c>ai2_setalert</c> sets an AI's alert by name (<see cref="AlertNames"/>);
/// <c>ai2_lookatchar</c> turns it to a character while it stands on its job; <c>ai2_tripalarm</c> and a console's
/// ActivateAlarm event trip an alarm group (<see cref="TripAlarm"/>, R-Alarm); the BSL variable <c>ai2_ignore_player</c>
/// hides the player from every AI [L]; <c>ai2_spacing_cookies</c>, <c>ai2_spacing_enable</c> and
/// <c>ai2_spacing_weights</c> set the attack tokens (<see cref="CombatWorld.MeleeTokens"/>) [L]. A frozen AI
/// (<see cref="Frozen"/>: passive, or every AI passive, or a cutscene's passivity) perceives nothing and ignores alarms
/// (ruling "Passivity"). <c>ai2_makeblind</c> stops its looks, <c>ai2_makedeaf</c> its hearing; hurts still reach it.</para>
/// </summary>
public sealed partial class AiSystem : ILevelSystem
{
    /// <summary>The BSL variables of the unimportant-noise promotion [L].</summary>
    public const string StopIgnoringCount = "ai2_stopignoring_count", StopIgnoringTime = "ai2_stopignoring_time";

    /// <summary>
    /// The BSL variables of the attack tokens [L] (dump_docs lists all three): the tokens per fight, the master switch
    /// and the position weighting of the spacing choice; read into <see cref="CombatWorld.MeleeTokens"/> every
    /// Perception phase.
    /// </summary>
    public const string SpacingCookies = "ai2_spacing_cookies", SpacingEnable = "ai2_spacing_enable", SpacingWeights = "ai2_spacing_weights";

    /// <summary>The BSL variable that makes every AI ignore the player [L] (an engine flag, <see cref="BasicCommands.Flags"/>).</summary>
    public const string IgnorePlayerVariable = "ai2_ignore_player";

    /// <summary>The <c>ai2_setalert</c> names, in <see cref="CharacterAlert"/> order [L].</summary>
    public static readonly IReadOnlyList<string> AlertNames = new[] { "lull", "low", "medium", "high", "combat" };

    private readonly LevelWorld _world;
    private readonly List<(ScriptCharacter Character, string Function, string Origin)> _scripts = new();
    private readonly Dictionary<int, NavSoundField> _fields = new();
    private int _fieldsTick = -1;
    private float _acuity;

    public AiSystem(LevelWorld world)
    {
        _world = world;
        world.Variables.Define(StopIgnoringCount, BslValue.Of(UnimportantCounter.DefaultCount));
        world.Variables.Define(StopIgnoringTime, BslValue.Of(UnimportantCounter.DefaultTicks));
        world.Variables.Define(SpacingCookies, BslValue.Of(2));
        world.Variables.Define(SpacingEnable, BslValue.Of(true));
        world.Variables.Define(SpacingWeights, BslValue.Of(true));
        world.Characters.Removed += gone =>
        {
            foreach (var (_, brain) in Ais) brain.Ai.Forget(gone.Fighter);
        };
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Ai.Reset();
        // R-Alarm: a console's ActivateAlarm N trips group N, caused by the console's user (an AI: its enemy).
        world.OnObjectEvent(ObjectEventType.ActivateAlarm, (e, user) => TripAlarm(e.TargetId, CauseOf(user)));
    }

    /// <summary>Every character with a scripted brain, in creation order.</summary>
    public IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> Ais =>
        _world.Characters.All.Where(c => c.Brain is ScriptedBrain).Select(c => (c, (ScriptedBrain)c.Brain));

    public void Register(CommandRegistry commands)
    {
        const string Who = "[ai_name:string | script_id:int]";
        commands.Register("ai2_setalert", $"{Who} alert:string", c => With(c, brain =>
        {
            int level = AlertNames.ToList().IndexOf(c.Str(1));
            if (level < 0) c.Error($"could not find alert status '{c.Str(1)}'");
            else brain.Ai.SetAlert((CharacterAlert)level);
        }));
        commands.Register("ai2_lookatchar", $"{Who} {Who}", c => With(c, brain =>
        {
            if (_world.Characters.Find(c.Arg(1)) is { } target) brain.Ai.LookAt = target.Fighter;
            else c.Missing("character", c.Str(1));
        }));
        commands.Register("ai2_tripalarm", "alarm_id:int [ai_name:string | script_id:int | ]", c =>
        {
            // [L]: the cause is the named AI; nobody, the player or an unknown name: the player.
            var cause = c.Has(1) && _world.Characters.Find(c.Arg(1)) is { Brain: ScriptedBrain } named ? named.Fighter : null;
            TripAlarm(c.Int(0), cause);
            return CommandResult.Done();
        });
    }

    /// <summary>The AI is frozen (ruling "Passivity"): passive itself, every AI passive, or a cutscene's passivity.</summary>
    public bool Frozen(ScriptedBrain brain) => brain.Passive || _world.AiPassive;

    /// <summary>
    /// R-Alarm [L]: every living AI that is not frozen, has <paramref name="group"/> (0–31) in its alarm groups and
    /// perceives the cause gets a strong alarm contact on it (<see cref="AiBrain.Alarm"/>); its alarm script is queued
    /// the first time. <paramref name="cause"/> null: the player.
    /// </summary>
    public void TripAlarm(int group, Fighter? cause)
    {
        cause ??= _world.Player;
        if (cause is null || group is < 0 or >= 32) return;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || Frozen(brain) || (brain.Ai.Profile.AlarmGroups & (1u << group)) == 0 || !Perceives(brain, self, cause)) continue;
            brain.Ai.Alarm(cause);
            if (!brain.Ai.AlarmScriptDue) continue;
            brain.Ai.AlarmScriptDue = false;
            QueueScript(character, _world.ScriptsOf(self).Alarm, "alarm");
        }
    }

    /// <summary>Queues a character's event script (<paramref name="function"/>; empty: none) for the next Scripts phase.</summary>
    public void QueueScript(ScriptCharacter c, string function, string origin)
    {
        if (function.Length > 0) _scripts.Add((c, function, origin));
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Scripts)
        {
            var due = _scripts.ToList();
            _scripts.Clear();   // a script these start may queue more (an alarm it trips): they run next tick
            foreach (var (c, function, origin) in due) _world.RunEvent(function, c.Fighter, origin);
            return;
        }
        if (phase != LevelPhase.Perception) return;
        var tokens = _world.Combat.MeleeTokens;
        tokens.Count = _world.Variables[SpacingCookies].Int;
        tokens.Enabled = _world.Variables[SpacingEnable].AsBool;
        tokens.Weights = _world.Variables[SpacingWeights].AsBool;
        if (_world.AiPassive) return;
        int count = _world.Variables[StopIgnoringCount].Int, ticks = _world.Variables[StopIgnoringTime].Int;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || brain.Passive) continue;
            var ai = brain.Ai;
            ai.Tick();
            // An attacker deleted since (a hurt or die script's chr_delete) has left the world: no contact on it. The
            // player is not felt by an AI that ignores her [L] (the level 1 hit-flash dummy never fights back).
            var fighters = _world.Combat.Fighters;
            foreach (var hit in _world.Combat.Hits)
                if (hit.Victim == self && hit.Damage > 0 && Hurts(self, hit.Attacker) && fighters.Contains(hit.Attacker)
                    && !IgnoresPlayer(brain, hit.Attacker))
                {
                    ai.TookDamage(hit.Attacker, hit.Damage);
                    ai.Hurt(hit.Attacker, melee: true);
                }
            foreach (var shot in _world.Combat.Shots)
                if (shot.Victim == self && shot.Damage > 0 && shot.Owner is { } owner && Hurts(self, owner) && fighters.Contains(owner)
                    && !IgnoresPlayer(brain, owner))
                {
                    ai.TookDamage(owner, shot.Damage);
                    ai.Hurt(owner, melee: false);
                }
            foreach (var hit in _world.Combat.Hits)
                if (hit.Attacker == self && hit.Damage > 0) ai.Damaged(hit.Victim);
            foreach (var shot in _world.Combat.Shots)
                if (shot.Owner == self && shot.Damage > 0) ai.Damaged(shot.Victim);
            // [L] a kill while it fought hand to hand lets it taunt at the body (5b-3).
            foreach (var e in _world.Combat.CharacterEvents)
                if (e.Kind == CharacterEventKind.Died && e.Cause == self && ai.InMelee) ai.KilledInMelee();
            if (!brain.Deaf)
            {
                Hear(brain, self, count, ticks);
                // Ruling "Dodging fire": a hostile projectile within its AIAlertRadius is a danger noise, once per particle.
                foreach (var p in brain.Dodge.NewAlerts(_world.Combat, self, f => Perceives(brain, self, f)))
                    ai.Hear(new HeardNoise(new AiNoise(AiSoundType.Danger, p.Position, p.Class.Data.AIAlertRadius, p.Owner, null, _world.Tick,
                        AiNoiseSource.Projectile), ContactKind.DangerSound, ContactStrength.Strong, p.Position, p.Owner), true);
            }
            if (ai.WantsLook(character.Index) && !brain.Blind) Look(brain, self);
            if (ai.CombatScriptDue)
            {
                ai.CombatScriptDue = false;
                QueueScript(character, _world.ScriptsOf(self).Combat, "combat");
            }
            // ai.md §4.1: the out-of-ammo script, once per life, the first time its drawn gun is empty without a spare.
            if (!ai.OutOfAmmoRan && !MeleeSwitch.UsableGun(self) && self is { Armed: true, Weapon: { Empty: true } })
            {
                ai.OutOfAmmoRan = true;
                QueueScript(character, _world.ScriptsOf(self).OutOfAmmo, "outofammo");
            }
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_scripts.Count);
        foreach (var (c, function, _) in _scripts)
        {
            hasher.Add(c.Index);
            hasher.Add(function);
        }
        foreach (var (character, brain) in Ais)
        {
            hasher.Add(character.Index);
            brain.Ai.Hash(hasher);
        }
    }

    /// <summary>
    /// Whether <paramref name="self"/> perceives <paramref name="other"/> (ruling "What an AI perceives"): its forced
    /// target always; else a character hostile either way, the player unless it ignores her or every AI does
    /// (<see cref="IgnorePlayerVariable"/>).
    /// </summary>
    public bool Perceives(ScriptedBrain brain, Fighter self, Fighter other) =>
        other != self && other.Alive
        && (other == brain.Ai.Forced
            || (Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team))
            && !IgnoresPlayer(brain, other));

    /// <summary><paramref name="other"/> is the player and the AI ignores her (<c>ai2_makeignoreplayer</c>, <see cref="IgnorePlayerVariable"/>), unless she is its forced target.</summary>
    private bool IgnoresPlayer(ScriptedBrain brain, Fighter other) =>
        other == _world.Player && other != brain.Ai.Forced
        && (brain.IgnorePlayer || _world.Variables[IgnorePlayerVariable].AsBool);

    /// <summary>The cause of an alarm a console's user trips: the player for her (or nobody); for an AI its most important living hostile contact, else the player.</summary>
    private Fighter? CauseOf(Fighter? user)
    {
        if (user is null || _world.Characters.All.FirstOrDefault(c => c.Fighter == user)?.Brain is not ScriptedBrain brain) return user;
        return brain.Ai.Knowledge.Contacts.FirstOrDefault(c => c.Character is { Alive: true } && c.Priority >= ContactPriority.Hostile
                                                               && c.Strength > ContactStrength.Forgotten)?.Character;
    }

    /// <summary>The command's AI (argument 0) with its scripted brain; a missing one is reported, the player and others without one are left alone.</summary>
    private CommandResult With(CommandContext call, Action<ScriptedBrain> action)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } c) call.Missing("character", call.Str(0));
        else if (c.Brain is ScriptedBrain brain) action(brain);
        return CommandResult.Done();
    }

    /// <summary>A hurt from <paramref name="attacker"/> is knowledge unless a friend did it [L].</summary>
    private static bool Hurts(Fighter self, Fighter attacker) => attacker != self && !Teams.Friendly(self.Team, attacker.Team);

    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        var noises = _world.Noise.Heard;
        int room = -1;
        for (int i = 0; i < noises.Count; i++)
        {
            var noise = noises[i];
            NavSoundField? field = null;
            if (_world.Nav.Available)
            {
                // Within the cheap reject only: the noise's field (searched once for every hearer) and the hearer's room.
                if (Vector3.Distance(noise.Position, self.Position) > noise.Radius * acuity) continue;
                field = Field(i, noise);
                if (room < 0) room = _world.Nav.RoomOf(self);
            }
            Hear(brain, self, AiHearing.Hear(noise, self, acuity, _world.Combat.Level, field, room, _world.Doors.All), count, ticks);
        }
    }

    /// <summary>
    /// The sound field of the tick's noise <paramref name="index"/> (ruling "Hearing by path"): one bounded search per
    /// noise, limit = its radius × the largest acuity of the level's AIs, made the first time a hearer needs it.
    /// </summary>
    private NavSoundField Field(int index, AiNoise noise)
    {
        if (_fieldsTick != _world.Tick)
        {
            _fieldsTick = _world.Tick;
            _fields.Clear();
            _acuity = Ais.Select(a => a.Brain.Ai.Profile.Class.EarshotRadius).DefaultIfEmpty(1).Max();
        }
        if (!_fields.TryGetValue(index, out var field)) _fields[index] = field = _world.Nav.SoundField(noise, noise.Radius * _acuity);
        return field;
    }

    private void Hear(ScriptedBrain brain, Fighter self, IReadOnlyList<HeardNoise> contacts, int count, int ticks)
    {
        var ai = brain.Ai;
        foreach (var heard in contacts)
        {
            bool hostile = heard.About is { } about
                ? Perceives(brain, self, about)
                : heard.Kind is ContactKind.DangerSound or ContactKind.MeleeSound or ContactKind.GunshotSound;
            if (!hostile) continue;
            var h = heard;
            if (h.Kind == ContactKind.UnimportantSound && ai.Unimportant.Count(h.About, ai.Clock, count, ticks))
                h = h with { Kind = ContactKind.InterestingSound };
            ai.Hear(h, true);
        }
    }

    private void Look(ScriptedBrain brain, Fighter self)
    {
        var ai = brain.Ai;
        var cone = ai.Profile.Class.Vision;
        foreach (var other in _world.Combat.Fighters)
        {
            if (!Perceives(brain, self, other) || other.Unseen && other != ai.Forced) continue;   // R-Cloak
            bool definite = ai.Knowledge.Find(other)?.Strength == ContactStrength.Definite;
            var seen = AiVision.Look(_world.Combat.Level, self, cone, other, definite);
            if (seen != Sighting.None) ai.See(other, seen, true);
        }
    }
}
