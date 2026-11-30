using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>When saving is safe (spec §5.1) and the numbers the spec calls ours.</summary>
public static class AutosaveRules
{
    /// <summary>Ours (spec §5.1): no autosave below a quarter of her health.</summary>
    public const float HealthFloor = 0.25f;

    /// <summary>Ours (spec §5): rolling autosaves at least this far apart, script saves excepted (60 s).</summary>
    public const int MinTicksApart = 60 * 60;

    /// <summary>Spec §5: rolling autosaves kept per slot.</summary>
    public const int RollingCount = 3;

    /// <summary>All of spec §5.1, at a tick boundary.</summary>
    public static bool CanAutosave(LevelWorld world) => Refusal(world) is null;

    /// <summary>The first rule of spec §5.1 that refuses a save at this tick (a short name, for the log and the checks), or null: it may save.</summary>
    public static string? Refusal(LevelWorld world)
    {
        if (world.Outcome != LevelOutcome.Playing) return "outcome";
        if (world.Modal is not null) return "modal";
        if (world.Player is not { Alive: true } her) return "dead";
        var cutscene = world.Cutscene;
        if (cutscene.InCutscene || cutscene.LetterboxOn || cutscene.Fading || cutscene.Skipping) return "cutscene";
        if (!world.InputLock.InputEnabled) return "input";
        if (world.TakeControl) return "take-control";
        if (her.Driver is not null) return "driver";
        var c = her.Controller;
        if (!c.OnFloor) return "airborne";
        if (c.ScriptLocked) return "script-locked";
        if (her.Attacks.Pending is not null) return "attack";
        if (her.ThrownBy is not null) return "thrown";
        if (world.Sound.DialoguePlaying || world.Neutrals.Talking) return "dialogue";
        if (her.Health < HealthFloor * her.MaxHealth) return "health";
        if (world.Flow.TimerTicksLeft is not null) return "countdown";
        foreach (var (character, brain) in world.Ai.Ais)
            if (Threat(character.Fighter, brain, her)) return $"threat {character.Name}";
        foreach (var turret in world.Turrets.All)
            if (turret.Active && (turret.Target == her || turret.Firing)) return "turret";
        foreach (var p in world.Combat.Particles.Particles)
        {
            if (!InFlight(p) || !p.Class.MayHurt) continue;
            if (p.Shooter is { } shooter ? shooter != her && Teams.Hostile(shooter.Team, her.Team) : FromTurret(world, p)) return "shot";
        }
        return null;
    }

    /// <summary>
    /// A turret's shot, or what one emitted: a turret's slot particles have no owner, so its shots have no shooter. Not every damaging particle with no
    /// shooter: the levels' fire, power arcs and placed charges have none either, and would refuse every save on levels 3, 8, 9, 10, 11 and 18 (measured).
    /// </summary>
    private static bool FromTurret(LevelWorld world, Particle p)
    {
        for (var up = p.Parent; up is not null; up = up.Parent)
            if (up.IsSlot)
                foreach (var turret in world.Turrets.All)
                    if (Array.IndexOf(turret.Slots, up) >= 0) return true;
        return false;
    }

    /// <summary>
    /// A particle still in the air: not a weapon's slot, and not a mark left on a wall (whether it may hurt is its class's <see cref="ParticleClass.MayHurt"/>). A decal keeps its shooter and fades instead of dying, so on
    /// level 9 a dead striker's burn marks would refuse every save for the rest of the level (measured in Task 11).
    /// </summary>
    internal static bool InFlight(Particle p) => !p.IsSlot && !p.IsImpactDecal && p.DecalPiece is null;

    /// <summary>A hostile, non-passive, living AI alerted to or pursuing her.</summary>
    internal static bool Threat(Fighter ai, ScriptedBrain brain, Fighter her) =>
        ai.Alive && !brain.Passive && Teams.Hostile(ai.Team, her.Team)
        && (brain.Ai.Awareness == AiAwareness.Alerted || brain.State == AiState.Pursuit && brain.Ai.Focus?.Character == her);
}

/// <summary>
/// "A fight won" (spec §5.2): starts when a hostile, non-passive, living AI is in Combat or Alarm or she is in combat; counts hostile
/// deaths and damage she dealt during it; won after <see cref="QuietTicks"/> without a threat with her alive and a kill or a
/// hit to show for it. The host then saves at the first <see cref="AutosaveRules.CanAutosave"/> tick. Steps last, reads only.
/// </summary>
public sealed class FightWatch(LevelWorld world) : ILevelSystem
{
    /// <summary>Ours (spec §5.2): 4 s without a threat.</summary>
    public const int QuietTicks = 4 * 60;

    private bool _fighting, _earned;
    private int _quietFor;

    /// <summary>A fight has been won since the host last took this.</summary>
    public bool WonDue { get; private set; }

    /// <summary>The host saved: the fight's due is spent.</summary>
    public void TakeDue() => WonDue = false;

    public void Register(CommandRegistry commands) { }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Presentation || world.Player is not { } her) return;
        bool threat = her.InCombat;
        foreach (var (character, brain) in world.Ai.Ais)
        {
            var ai = character.Fighter;
            if (ai.Alive && !brain.Passive && Teams.Hostile(ai.Team, her.Team) && brain.State is AiState.Combat or AiState.Alarm) threat = true;
        }
        if (threat) _fighting = true;
        if (!_fighting) return;
        foreach (var e in world.Combat.CharacterEvents)
            if (e.Kind == CharacterEventKind.Died && Teams.Hostile(e.Fighter.Team, her.Team)) _earned = true;
        foreach (var hit in world.Combat.Hits)
            if (hit.Attacker == her && hit.Damage > 0) _earned = true;
        foreach (var shot in world.Combat.Shots)
            if (shot.Owner == her && shot.Damage > 0) _earned = true;
        _quietFor = threat ? 0 : _quietFor + 1;
        if (_quietFor < QuietTicks) return;
        if (_earned && her.Alive) WonDue = true;
        _fighting = _earned = false;
        _quietFor = 0;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((_fighting ? 1 : 0) | (_earned ? 2 : 0) | (WonDue ? 4 : 0));
        hasher.Add(_quietFor);
    }

    public void VisitState(IStateVisitor v)
    {
        _fighting = v.Bool(_fighting);
        _earned = v.Bool(_earned);
        _quietFor = v.Int(_quietFor);
        WonDue = v.Bool(WonDue);
    }
}

/// <summary>
/// Which moment is due (spec §5, §5.1): at most one save when several moments wait, script saves ignore the distance, the
/// others wait <see cref="AutosaveRules.MinTicksApart"/>. Pure: the host asks once a tick and writes on a yes.
/// </summary>
public sealed class AutosavePolicy
{
    private bool _start = true, _script;
    private int _lastSave = int.MinValue / 2;

    /// <summary>A script called <c>save_game</c>.</summary>
    public void ScriptDue() => _script = true;

    /// <summary>A script's save still waits for a safe tick.</summary>
    public bool ScriptPending => _script;

    /// <summary>The tick of a save restored from: the distance counts from it, and no start save follows a restore.</summary>
    public void Restored(int tick)
    {
        _start = false;
        _lastSave = tick;
    }

    /// <summary>What to save now, if anything. <paramref name="safe"/>: <see cref="AutosaveRules.CanAutosave"/> this tick. <paramref name="won"/>: a fight was won.</summary>
    public AutosaveKind? Ask(int tick, bool safe, bool won)
    {
        if (!safe) return null;
        AutosaveKind? kind = null;
        if (_start) kind = AutosaveKind.LevelStart;
        else if (_script) kind = AutosaveKind.Script;
        else if (won && tick - _lastSave >= AutosaveRules.MinTicksApart) kind = AutosaveKind.FightWon;
        if (kind is null) return null;
        _start = _script = false;
        _lastSave = tick;
        return kind;
    }

    /// <summary>
    /// What <paramref name="world"/> should save after this tick: notes the script's due, asks, and spends both dues on a yes.
    /// The host's one way in, and the tests': a fight won that the spacing refuses keeps its due, and saves at the next allowed moment.
    /// </summary>
    public AutosaveKind? Decide(LevelWorld world)
    {
        // The script's due stays the world's, which is saved, until a save is taken: a suspend save or a restore in between keeps it.
        if (world.Flow.SaveDue) ScriptDue();
        var watch = world.System<FightWatch>();
        if (Ask(world.Tick, AutosaveRules.CanAutosave(world), watch.WonDue) is not { } kind) return null;
        world.Flow.TakeSaveDue();
        watch.TakeDue();
        return kind;
    }
}

/// <summary>What made an autosave. <see cref="LevelStart"/> is kept for good for Chapter Select (spec §6); the others roll.</summary>
public enum AutosaveKind { LevelStart, Script, FightWon }

/// <summary>Spec §8.7: what was live at a save moment; a row that stays at zero is a gap.</summary>
public static class SaveCoverage
{
    public static readonly IReadOnlyList<string> Rows = new[]
    {
        "throw", "film", "console-use", "neutral-talk", "alarm-run", "gun-run", "boss-move", "door-moving", "stalled-task", "modal", "cutscene",
        "countdown", "particle-with-shooter", "removed-fighter",
    };

    /// <summary>The rows live in <paramref name="world"/> now. Cheap enough to ask every tick of a check: no row walks the world's state.</summary>
    public static IEnumerable<string> Live(LevelWorld world)
    {
        var fighters = world.Combat.Fighters;
        if (fighters.Any(f => f.ThrownBy is not null)) yield return "throw";
        if (fighters.Any(world.Overrides.FilmPlaying)) yield return "film";
        if (fighters.Any(world.Consoles.Using)) yield return "console-use";
        if (world.Neutrals.Partner is not null) yield return "neutral-talk";
        if (world.Ai.Ais.Any(a => a.Brain.State == AiState.Alarm)) yield return "alarm-run";
        if (world.Ai.Ais.Any(a => a.Brain.Search.Item is not null)) yield return "gun-run";
        // Activity names the last move begun and never goes back to "idle": a move under way is the row (found in Task 12, every AI counted).
        if (world.Ai.Ais.Any(a => a.Brain.Boss.Moving)) yield return "boss-move";
        if (world.Doors.All.Any(d => d.Phase is DoorPhase.Opening or DoorPhase.Closing)) yield return "door-moving";
        if (world.Scripts.Tasks.Any(t => t.State == ScriptTaskState.Stalled)) yield return "stalled-task";
        if (world.Modal is not null) yield return "modal";
        if (world.Cutscene.InCutscene) yield return "cutscene";
        if (world.Flow.TimerTicksLeft is not null) yield return "countdown";
        if (world.Combat.Particles.Particles.Any(p => !p.IsSlot && p.Shooter is not null)) yield return "particle-with-shooter";
        if (world.Combat.Removed > 0) yield return "removed-fighter";
    }
}
