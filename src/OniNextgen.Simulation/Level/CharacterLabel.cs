using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The debug label above a character (spec §3.3 Debug; the ruling "Labels"): its script name and team (and
/// <c>dead</c>), what drives it now, a scripted AI's alert, state and top contact (5b-1), its route (5b-2), its melee
/// technique, token and last reaction (5b-3), its gun line (5b-4), and every script task stalled on it. Reading a label changes nothing in
/// the world.
/// </summary>
public static class CharacterLabel
{
    /// <summary>
    /// Six kinds of line: <c>name · Team[ · dead]</c>; the activity (<see cref="Activity"/>); for a living scripted AI
    /// <c>ai: </c><see cref="Ai"/>, and while it fights hand to hand <c>melee: </c><see cref="Melee"/>, else <c>gun: </c><see cref="Gun"/>; for a living
    /// character whose route following is busy (<see cref="MoverOf"/>) <c>nav: </c><see cref="Route"/>; one
    /// <c>waits: function (command name)</c> per stalled task whose command's first argument names the character (by
    /// name or script id, R-Name), the function being the task's innermost.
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
            if (fighter.Alive && character.Brain is ScriptedBrain brain)
            {
                lines.Add($"ai: {Ai(brain.Ai)}");
                if (Melee(brain) is { } melee) lines.Add($"melee: {melee}");
                if (Gun(brain) is { } gun) lines.Add($"gun: {gun}");
            }
            if (fighter.Alive && Route(world, MoverOf(world, fighter)) is { } route) lines.Add($"nav: {route}");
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
    /// A scripted AI's melee line while its melee body fights someone (5b-3; null otherwise: closing in by route, shooting,
    /// passive, dead): the technique and move it carries out (<c>Punch_Cmbo #2</c>) or, between techniques, the melee
    /// activity (<c>block</c>, <c>dazed</c>, <c>no technique</c>, …); <c>token</c> or <c>no token</c> (an attack token
    /// on its target, <see cref="MeleeTokens"/>); its last reaction to an attack (<c>none</c>, <c>unnoticed</c>,
    /// <c>dodged</c>, <c>blocked</c>): <c>Punch_Cmbo #2 · token · blocked</c>.
    /// </summary>
    public static string? Melee(ScriptedBrain brain)
    {
        var melee = brain.Melee;
        var self = brain.Character.Fighter;
        if (!self.Alive || melee.Target is null) return null;
        string doing = melee.Current is { } t ? $"{t.Name} #{melee.MoveIndex}" : melee.Activity;
        string token = melee.Tokens?.Holds(self) == true ? "token" : "no token";
        return $"{doing} · {token} · {melee.LastReaction.ToString().ToLowerInvariant()}";
    }

    /// <summary>
    /// A scripted AI's gun line (5b-4) while it fights and does not fight hand to hand: its weapon and magazine
    /// (<c>none</c> unarmed), the combat mode, the gun body's activity (or <c>get gun …</c>), pulls and dodges so far, and
    /// <c>blocked</c> when its line of fire held the last pull; null otherwise.
    /// </summary>
    public static string? Gun(ScriptedBrain brain)
    {
        var self = brain.Character.Fighter;
        if (!self.Alive || brain.FightMode is not { } mode || brain.HandToHand && (mode != CombatMode.NoGun || brain.Search.Item is null)) return null;
        string weapon = self.Weapon is { } w ? $"{w.Class.Name} {w.Magazine}/{w.Class.Data.MaxShots}" : "none";
        string doing = brain.Search.Item is { } item ? $"get gun {item}" : brain.Gun.Activity;
        string blocked = brain.Gun.Blocked > 0 && brain.Gun.Activity == "aim" ? " · blocked" : "";
        return $"{weapon} · {mode} · {doing} · pulls {brain.Gun.Pulls} · dodges {brain.Dodge.Dodges}{blocked}";
    }

    /// <summary>
    /// The route line of a character's route following (rulings "Debug views", "Following"; null: none, or it is idle):
    /// <c>route 3/7</c> (the room being walked of the route's rooms; also once arrived), <c>plan</c> (its grid search
    /// waits for the budget), <c>wait door 16</c>, <c>yield NAME</c>, <c>nopath NoRoute</c> (the last plan's
    /// <see cref="NavFailure"/>, while it stands before the next try) or <c>straight</c> (no navigation here: the 5a
    /// mover).
    /// </summary>
    public static string? Route(LevelWorld world, NavMover? mover) => mover is null ? null : mover.State switch
    {
        NavMoveState.Walking or NavMoveState.Arrived when mover.Route is { } route => $"route {mover.Leg + 1}/{route.Legs.Count}",
        NavMoveState.Planning => "plan",
        NavMoveState.WaitingForDoor when mover.WaitingFor is { } door => $"wait door {door.Id}",
        NavMoveState.Yielding when mover.YieldingTo is { } other => $"yield {world.NameOf(other)}",
        NavMoveState.Failed => $"nopath {mover.LastFailure}",
        NavMoveState.Straight => "straight",
        _ => null,
    };

    /// <summary>
    /// The route following that moves <paramref name="fighter"/> now: a scripted AI's pursuit errand, else its path's;
    /// the player's <c>ai2_movetoflag</c> errand; null for anyone else, before its first routed step, and while it is
    /// not stepped (a fight, a glance, a passive AI: its path waits).
    /// </summary>
    public static NavMover? MoverOf(LevelWorld world, Fighter fighter)
    {
        var mover = world.Characters.Of(fighter)?.Brain switch
        {
            ScriptedBrain brain => brain.Errand?.Nav ?? brain.Current?.Nav,
            _ when fighter == world.Player => world.PlayerErrand?.Nav,
            _ => null,
        };
        return mover is not null && mover.SteppedAt >= world.Tick - 1 ? mover : null;
    }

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
