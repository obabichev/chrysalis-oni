using System.Globalization;

namespace OniNextgen.Simulation;

/// <summary>
/// Scripted input for automated play (spec §3.4 "--input=forward:3s,jump"). A script is a comma-separated list of steps
/// <c>action[+action…][:duration]</c>. Actions: <c>wait</c>, <c>forward</c>, <c>back</c>, <c>left</c>, <c>right</c>
/// (relative to the camera, like W/S/A/D), <c>walk</c>, <c>sprint</c>, <c>jump</c>,
/// <c>crouch</c>, <c>punch</c> (the F key), <c>kick</c>, <c>fire</c> (left mouse), <c>fire2</c> (middle mouse),
/// <c>reload</c>, <c>swap</c> (Q), <c>drop</c> (E), <c>use</c> (Ctrl) and <c>hypo</c> (Tab) (held during the step; a
/// one-tick step is a press); <c>skip</c> (Esc or Enter) presses no button: the host asks for a cutscene skip during
/// the step (<see cref="Skips"/>).
/// Durations: <c>3s</c>, <c>0.5s</c>, <c>250ms</c> or <c>20t</c> (ticks); the default is one tick, so <c>jump</c> alone
/// is a tap.
/// </summary>
public sealed class InputScript
{
    public const int TicksPerSecond = 60;

    /// <summary>The action names, in the order error messages list them.</summary>
    public static readonly IReadOnlyList<string> Actions = new[]
    {
        "wait", "forward", "back", "left", "right", "walk", "sprint", "jump", "crouch", "punch", "kick", "fire", "fire2",
        "reload", "swap", "drop", "use", "hypo", "skip", "objective",
    };

    private readonly List<(HashSet<string> Actions, int Ticks)> _steps;

    private InputScript(List<(HashSet<string>, int)> steps, string text)
    {
        _steps = steps;
        Text = text;
        TotalTicks = steps.Sum(s => s.Item2);
    }

    public string Text { get; }
    public int TotalTicks { get; }
    public int StepCount => _steps.Count;

    /// <exception cref="FormatException">An unknown action, a bad duration or an empty step; the message names the step.</exception>
    public static InputScript Parse(string text)
    {
        var steps = new List<(HashSet<string>, int)>();
        foreach (var raw in text.Split(','))
        {
            string step = raw.Trim();
            if (step.Length == 0) throw new FormatException($"empty step in input script '{text}'");
            int colon = step.IndexOf(':');
            string names = colon < 0 ? step : step[..colon];
            int ticks = colon < 0 ? 1 : ParseDuration(step[(colon + 1)..], step);
            var actions = new HashSet<string>(names.Split('+').Select(n => n.Trim()), StringComparer.Ordinal);
            foreach (var a in actions)
                if (!Actions.Contains(a))
                    throw new FormatException($"unknown action '{a}' in step '{step}' (known: {string.Join(", ", Actions)})");
            steps.Add((actions, ticks));
        }
        return new InputScript(steps, text);
    }

    /// <summary>The player's controls at <paramref name="tick"/> (0-based), as the keyboard and mouse would give them; none after the end.</summary>
    public PlayerInput Controls(int tick, float cameraYaw)
    {
        foreach (var (actions, ticks) in _steps)
        {
            if (tick < ticks)
            {
                float forward = (actions.Contains("forward") ? 1 : 0) - (actions.Contains("back") ? 1 : 0);
                float right = (actions.Contains("right") ? 1 : 0) - (actions.Contains("left") ? 1 : 0);
                return new PlayerInput(forward, right, cameraYaw, actions.Contains("walk"), actions.Contains("sprint"),
                    actions.Contains("jump"), actions.Contains("crouch"), actions.Contains("punch"), actions.Contains("kick"),
                    actions.Contains("fire"), actions.Contains("fire2"), actions.Contains("reload"), actions.Contains("swap"),
                    actions.Contains("drop"), Use: actions.Contains("use"), Hypo: actions.Contains("hypo"));
            }
            tick -= ticks;
        }
        return new PlayerInput(0, 0, cameraYaw);
    }

    /// <summary>Whether the step at <paramref name="tick"/> holds <c>skip</c> (the host starts a skip when one is offered).</summary>
    public bool Skips(int tick) => Holds(tick, "skip");

    /// <summary>Whether the step at <paramref name="tick"/> holds <paramref name="action"/> (<c>objective</c>: the O key).</summary>
    public bool Holds(int tick, string action)
    {
        foreach (var (actions, ticks) in _steps)
        {
            if (tick < ticks) return actions.Contains(action);
            tick -= ticks;
        }
        return false;
    }

    /// <summary>
    /// The movement part of <see cref="Controls"/> as an intent with directions relative to <paramref name="cameraYaw"/>
    /// (the controller-only view of a script, used by the movement tests).
    /// </summary>
    public MovementIntent At(int tick, float cameraYaw)
    {
        var c = Controls(tick, cameraYaw);
        return new MovementIntent(MovementIntent.FromCamera(c.Forward, c.Right, cameraYaw),
            Walk: c.Walk, Sprint: c.Sprint, Jump: c.Jump, Crouch: c.Crouch);
    }

    private static int ParseDuration(string text, string step)
    {
        double value;
        double scale;
        if (text.EndsWith("ms", StringComparison.Ordinal)) (value, scale) = (Number(text[..^2]), TicksPerSecond / 1000.0);
        else if (text.EndsWith('s')) (value, scale) = (Number(text[..^1]), TicksPerSecond);
        else if (text.EndsWith('t')) (value, scale) = (Number(text[..^1]), 1);
        else throw new FormatException($"duration '{text}' in step '{step}' needs a unit: s, ms or t");
        int ticks = (int)Math.Round(value * scale);
        if (ticks < 1) throw new FormatException($"duration '{text}' in step '{step}' is shorter than one tick");
        return ticks;

        double Number(string n) => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0
            ? v
            : throw new FormatException($"bad duration '{text}' in step '{step}'");
    }
}
