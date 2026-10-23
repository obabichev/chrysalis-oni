using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The debug label above a character (spec §3.3 Debug; the ruling "Labels"): its script name and team (and
/// <c>dead</c>), what drives it now, a scripted AI's alert, state and top contact (5b-1), and every script task stalled
/// on it. Reading a label changes nothing in the world.
/// </summary>
public static class CharacterLabel
{
    /// <summary>
    /// Four kinds of line: <c>name · Team[ · dead]</c>; the activity (<see cref="Activity"/>); for a living scripted AI
    /// <c>ai: </c><see cref="Ai"/>; one <c>waits: function (command name)</c> per stalled task whose command's first
    /// argument names the character (by name or script id, R-Name), the function being the task's innermost.
    /// </summary>
    public static string Text(LevelWorld world, Fighter fighter)
    {
        var lines = new List<string>
        {
            $"{world.NameOf(fighter)} · {Teams.Name(fighter.Team)}{(fighter.Alive ? "" : " · dead")}",
            Activity(world, fighter),
        };
        if (world.Characters.Of(fighter) is { } character)
        {
            if (fighter.Alive && character.Brain is ScriptedBrain brain) lines.Add($"ai: {Ai(brain.Ai)}");
            foreach (var task in world.Scripts.Tasks)
                if (task.State == ScriptTaskState.Stalled && task.StalledOn is { } on && on.Split(' ', 2) is [_, var who]
                    && world.Characters.Find(BslValue.Of(who), includeDead: true) == character)
                    lines.Add($"waits: {task.CallStack[^1]} ({on})");
        }
        return string.Join('\n', lines);
    }

    /// <summary>An AI's alert, state and top contact's strength: <c>high · pursuit · strong</c> (<c>-</c>: no contact).</summary>
    public static string Ai(AiBrain ai) =>
        $"{AiSystem.AlertNames[(int)ai.Alert.Level]} · {ai.State.ToString().ToLowerInvariant()} · " +
        (ai.Knowledge.Top?.Strength.ToString().ToLowerInvariant() ?? "-");

    /// <summary>
    /// <c>dead</c>; <c>film NAME F/N</c> while a film drives it; <c>envanim NAME F/N</c>; <c>anim NAME</c> while a scripted
    /// animation holds it; <c>talk</c> in a neutral talk; else its brain's: the scripted brain's
    /// <see cref="ScriptedBrain.Activity"/> (<c>path patrol_56 #3</c>, <c>fight konoko</c>, <c>alarm 9</c>,
    /// <c>passive</c>, <c>idle</c>), <c>sparring</c>, <c>player</c> (<c>player (taken over)</c> under
    /// <c>ai2_takecontrol</c>) or <c>idle</c>.
    /// </summary>
    public static string Activity(LevelWorld world, Fighter fighter)
    {
        if (!fighter.Alive) return "dead";
        var o = world.Overrides.Find(fighter);
        if (fighter.Driver is not null && o?.Film is { } film) return $"film {film.Film.Name} {film.Frame}/{film.Film.FrameCount}";
        if (o?.EnvAnim is { Playing: true } env) return $"envanim {env.Animation.Name} {env.Frame}/{env.Animation.FrameCount}";
        if (o?.Animation is { } animation && fighter.Controller.ScriptLocked) return $"anim {animation.ShortName}";
        if (world.Neutrals.Partner?.Fighter == fighter) return "talk";
        return fighter.Brain switch
        {
            ScriptedBrain brain => brain.Activity,
            SparringBrain => "sparring",
            _ when fighter == world.Player => world.TakeControl ? "player (taken over)" : "player",
            _ => "idle",
        };
    }
}
