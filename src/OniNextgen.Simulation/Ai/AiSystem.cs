using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The AIs' perception (ruling "Perception phase"; R-Vision, R-Hearing, R-Knowledge): in every Perception phase, for
/// each living scripted AI that is not passive (its own or the level's switch, or a cutscene's), in creation order: its
/// clock and decay (<see cref="AiBrain.Tick"/>); the previous tick's hits and shots that hurt it (melee hits as definite,
/// shots as strong threats on the attacker, unless a friend hurt it [L]); every noise of the previous tick it hears
/// (<see cref="AiHearing.Hear"/> with its class's acuity and the level's doors), in emission order, about characters
/// hostile to it or it to them (the player not while it ignores her; noises without a cause only when they are danger,
/// melee or gunshot noises [L]), where a run of unimportant noises from one cause is promoted to an interesting one
/// (<see cref="UnimportantCounter"/>, the BSL variables <c>ai2_stopignoring_count</c> and <c>ai2_stopignoring_time</c>
/// [L]); and, when its look schedule says so (<see cref="AiBrain.WantsLook"/>), a look at every such character
/// (<see cref="AiVision.Look"/>; a contact already definite stays seen in the wider cone). A character that leaves the
/// world is forgotten by every AI; a revived one starts afresh. The CHAR event scripts the AIs make due (the combat
/// script when one first fights in a life) are queued and run in the Scripts phase, after the scheduler, in order
/// (<see cref="LevelWorld.RunEvent"/>; ai.md §1.1).
/// </summary>
public sealed class AiSystem : ILevelSystem
{
    /// <summary>The BSL variables of the unimportant-noise promotion [L].</summary>
    public const string StopIgnoringCount = "ai2_stopignoring_count", StopIgnoringTime = "ai2_stopignoring_time";

    private readonly LevelWorld _world;
    private readonly List<(ScriptCharacter Character, string Function, string Origin)> _scripts = new();

    public AiSystem(LevelWorld world)
    {
        _world = world;
        world.Variables.Define(StopIgnoringCount, BslValue.Of(UnimportantCounter.DefaultCount));
        world.Variables.Define(StopIgnoringTime, BslValue.Of(UnimportantCounter.DefaultTicks));
        world.Characters.Removed += gone =>
        {
            foreach (var (_, brain) in Ais) brain.Ai.Forget(gone.Fighter);
        };
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Ai.Reset();
    }

    /// <summary>Every character with a scripted brain, in creation order.</summary>
    public IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> Ais =>
        _world.Characters.All.Where(c => c.Brain is ScriptedBrain).Select(c => (c, (ScriptedBrain)c.Brain));

    public void Register(CommandRegistry commands)
    {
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
            foreach (var (c, function, origin) in _scripts.ToList()) _world.RunEvent(function, c.Fighter, origin);
            _scripts.Clear();
            return;
        }
        if (phase != LevelPhase.Perception || _world.AiPassive) return;
        int count = _world.Variables[StopIgnoringCount].Int, ticks = _world.Variables[StopIgnoringTime].Int;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || brain.Passive) continue;
            var ai = brain.Ai;
            ai.Tick();
            foreach (var hit in _world.Combat.Hits)
                if (hit.Victim == self && hit.Damage > 0 && Hurts(self, hit.Attacker)) ai.Hurt(hit.Attacker, melee: true);
            foreach (var shot in _world.Combat.Shots)
                if (shot.Victim == self && shot.Damage > 0 && shot.Owner is { } owner && Hurts(self, owner)) ai.Hurt(owner, melee: false);
            Hear(brain, self, count, ticks);
            if (ai.WantsLook(character.Index)) Look(brain, self);
            if (ai.CombatScriptDue)
            {
                ai.CombatScriptDue = false;
                QueueScript(character, _world.ScriptsOf(self).Combat, "combat");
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

    /// <summary>Whether <paramref name="self"/> perceives <paramref name="other"/> (ruling "What an AI perceives").</summary>
    public bool Perceives(ScriptedBrain brain, Fighter self, Fighter other) =>
        other != self && other.Alive && (Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team))
        && !(other == _world.Player && brain.IgnorePlayer);

    /// <summary>A hurt from <paramref name="attacker"/> is knowledge unless a friend did it [L].</summary>
    private static bool Hurts(Fighter self, Fighter attacker) => attacker != self && !Teams.Friendly(self.Team, attacker.Team);

    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        foreach (var noise in _world.Noise.Heard)
        foreach (var heard in AiHearing.Hear(noise, self, acuity, _world.Doors.All))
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
            if (!Perceives(brain, self, other)) continue;
            bool definite = ai.Knowledge.Find(other)?.Strength == ContactStrength.Definite;
            var seen = AiVision.Look(_world.Combat.Level, self, cone, other, definite);
            if (seen != Sighting.None) ai.See(other, seen, true);
        }
    }
}
