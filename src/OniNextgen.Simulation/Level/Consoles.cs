using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>
/// A console in play (level-objects.md §3; R-Console): its id (several consoles may share one), whether it is active
/// (it can be used) and used (its events ran), and the screen texture of its state.
/// </summary>
public sealed class ConsoleState
{
    internal ConsoleState(LevelConsole console)
    {
        Console = console;
        Reset();
    }

    public LevelConsole Console { get; }
    public int Id => Console.Object.ConsoleId;
    public bool Active { get; internal set; }
    public bool Used { get; internal set; }

    /// <summary>An AI alarm console (flag 0x40): what <c>ai2_doalarm c 0</c> looks for.</summary>
    public bool IsAlarm => (Console.Object.Flags & ConsoleFlags.IsAlarm) != 0;

    /// <summary>Its class prompts <c>usealarm</c> instead of <c>useconsole</c>.</summary>
    public bool AlarmPrompt => Console.Class?.AlarmPrompt == true;

    /// <summary>Using it now would run its events (active, not yet used).</summary>
    public bool Ready => Active && !Used;

    /// <summary>The screen texture of the state: used (active and used), active, or inactive; the object's name, else the class default.</summary>
    public string Screen
    {
        get
        {
            int state = Active && Used ? 2 : Active ? 1 : 0;
            var o = Console.Object;
            string name = state switch { 2 => o.UsedScreen, 1 => o.ActiveScreen, _ => o.InactiveScreen };
            if (name.Length > 0) return name;
            var defaults = Console.Class?.DefaultScreens;
            return defaults is not null && state < defaults.Count ? defaults[state] : "";
        }
    }

    /// <summary><c>console_reset</c>: not used, active as it started (InitialActive).</summary>
    internal void Reset()
    {
        Used = false;
        Active = (Console.Object.Flags & ConsoleFlags.InitialActive) != 0;
    }
}

/// <summary>
/// The level's consoles (level-objects.md §3.3, §3.4; R-Console, simplified as the rule allows; spec §7.10):
/// <list type="bullet">
/// <item>Acceptance (<see cref="Usable"/>): the marker nearest to the pelvis; she is upright and not sprinting
/// (standing, turning, walking, running, landing, starting or stopping), not reloading and not locked in a scripted
/// animation; the pelvis within <see cref="MaxHeight"/> of the marker's height; between <see cref="MinDistance"/> and
/// <see cref="MaxDistance"/> behind the marker along its facing, within <see cref="MaxSideways"/> sideways; facing within
/// <see cref="LookAngle"/> of the marker's facing; and, farther than <see cref="ObstructionDistance"/> from the marker,
/// nothing solid between her pelvis and a point that far in front of it.</item>
/// <item>A use (<see cref="Use"/>): the character's own brain is suspended (a driver gives no input); she slides to the
/// marker and turns to its facing at up to <see cref="SlideSpeed"/> units a tick (at most <see cref="MaxSlideTicks"/>
/// ticks), then plays <c>Console</c> (<c>Console_Punch</c> for a Punch console); at its action frame the console is
/// activated (<see cref="Activate"/>) and she is free again. Without the animation the console is activated at once.</item>
/// <item>Activation: inactive → the <c>console_locked</c> sound only; already used → <c>console_already_used</c>;
/// otherwise <c>console_activate</c>, the console is used (its screen changes) and its event list runs with the user's
/// name (Script events; ActivateConsole/DeactivateConsole set the active state of the target id; the alarm, turret and
/// laser-trigger events go to their systems).</item>
/// <item>Commands: <c>console_activate</c> and <c>console_deactivate</c> set or clear Active, <c>console_reset</c> clears
/// Used and restores the initial Active; every console with the id (65535: all); a missing id is a missing object.</item>
/// </list>
/// </summary>
public sealed partial class Consoles : ILevelSystem
{
    public const int AllConsoles = 65535;
    public const float MaxHeight = 8, MinDistance = -2, MaxDistance = 10, MaxSideways = 8, ObstructionDistance = 3;
    public static readonly float LookAngle = 70 * MathF.PI / 180;
    public const float SlideSpeed = 0.5f;
    public const int MaxSlideTicks = 20;

    /// <summary>The animation types in which a character can use a console [L].</summary>
    public static readonly IReadOnlySet<T> UprightTypes = new HashSet<T>
    {
        T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.RunStop, T.WalkStop, T.OneStepStop, T.Walk, T.WalkSidestepLeft,
        T.WalkSidestepRight, T.Run, T.RunBackwards, T.RunSidestepLeft, T.RunSidestepRight, T.WalkBackwards, T.Land,
        T.RunStart, T.WalkStart, T.RunBackwardsStart, T.WalkBackwardsStart, T.RunSidestepLeftStart, T.RunSidestepRightStart,
    };

    private static readonly IBrain Hold = new DelegateBrain((_, _) => CombatIntent.None);

    private readonly LevelWorld _world;
    private readonly List<ConsoleState> _all;
    private readonly SortedDictionary<Fighter, ConsoleUse> _uses = new(StateOrder.Fighters);

    public Consoles(LevelWorld world)
    {
        _world = world;
        _all = world.Data.Objects.Consoles.Select(c => new ConsoleState(c)).ToList();
        world.OnObjectEvent(ObjectEventType.ActivateConsole, (e, _) => SetActive(e.TargetId, true));
        world.OnObjectEvent(ObjectEventType.DeactivateConsole, (e, _) => SetActive(e.TargetId, false));
    }

    public IReadOnlyList<ConsoleState> All => _all;

    /// <summary>The texture an empty state names when the class has no default either: nothing is drawn.</summary>
    public const string NoScreen = "NONE";

    /// <summary>
    /// The full TXMP names of every screen the level's consoles can show (objects' state names and class defaults,
    /// without <see cref="NoScreen"/>): what <see cref="LevelData.NamedTextures"/> loads for the screens.
    /// </summary>
    public static IEnumerable<string> ScreenNames(LevelObjects objects) =>
        objects.Consoles.SelectMany(c => new[] { c.Object.InactiveScreen, c.Object.ActiveScreen, c.Object.UsedScreen }
                .Concat(c.Class?.DefaultScreens ?? Array.Empty<string>()))
            .Where(n => n.Length > 0 && !n.Equals(NoScreen, StringComparison.OrdinalIgnoreCase))
            .Select(n => "TXMP" + n).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised when a console is activated by a character (whatever the outcome), before its events run.</summary>
    public event Action<ConsoleState, Fighter?>? Activated;

    public IEnumerable<ConsoleState> WithId(int id) => id == AllConsoles ? _all : _all.Where(c => c.Id == id);

    /// <summary>Whether <paramref name="fighter"/> is in the middle of using a console.</summary>
    public bool Using(Fighter fighter) => _uses.ContainsKey(fighter);

    /// <summary>R-Console's acceptance test: the console whose marker is nearest to the pelvis, if she may use it from here (any state).</summary>
    public ConsoleState? Usable(Fighter fighter)
    {
        if (!fighter.Alive || Using(fighter) || fighter.Reloading || fighter.Controller.ScriptLocked || !fighter.Controller.OnFloor) return null;
        if ((fighter.Controller.Varient & AnimationVarient.Sprint) != 0 || !UprightTypes.Contains(fighter.Controller.Animation.Type)) return null;
        var pelvis = Pelvis(fighter);
        var nearest = _all.MinBy(c => Vector3.DistanceSquared(c.Console.Marker, pelvis));
        if (nearest is null) return null;
        var marker = nearest.Console.Marker;
        var delta = pelvis - marker;
        if (MathF.Abs(delta.Y) > MaxHeight) return null;
        float facing = nearest.Console.MarkerFacing, sin = MathF.Sin(facing), cos = MathF.Cos(facing);
        float behind = -(delta.X * sin + delta.Z * cos);
        if (behind is < MinDistance or > MaxDistance) return null;
        if (MathF.Abs(delta.X * cos - delta.Z * sin) > MaxSideways) return null;
        if (MathF.Abs(Wrap(fighter.Facing - facing)) > LookAngle) return null;
        if (delta.LengthSquared() > ObstructionDistance * ObstructionDistance)
        {
            var front = marker - new Vector3(sin, 0, cos) * ObstructionDistance;
            if (Blocked(fighter, pelvis, front)) return null;
        }
        return nearest;
    }

    /// <summary>
    /// <paramref name="fighter"/> starts using <paramref name="console"/> (the player's use key, an AI's alarm run): false
    /// when she is dead, already using one or driven by something else (a film).
    /// </summary>
    public bool Use(Fighter fighter, ConsoleState console)
    {
        if (!fighter.Alive || Using(fighter) || fighter.Driver is not null) return false;
        var to = new Vector2(console.Console.Marker.X, console.Console.Marker.Z) - fighter.Ground;
        int ticks = Math.Clamp((int)MathF.Ceiling(to.Length() / SlideSpeed), 1, MaxSlideTicks);
        fighter.Driver = Hold;
        _uses[fighter] = new ConsoleUse(console, ticks);
        return true;
    }

    /// <summary>The console's activation by <paramref name="by"/> (R-Console): a sound, and for a ready console its events.</summary>
    public void Activate(ConsoleState console, Fighter? by)
    {
        Activated?.Invoke(console, by);
        var at = console.Console.Object.Position;
        if (!console.Active)
        {
            _world.Sound.Impulse("console_locked", at);
            return;
        }
        if (console.Used)
        {
            _world.Sound.Impulse("console_already_used", at);
            return;
        }
        _world.Sound.Impulse("console_activate", at);
        console.Used = true;
        _world.RunEvents(console.Console.Object.Events, by, $"console {console.Id}");
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("console_activate", "console_id:int", c => Command(c, s => s.Active = true));
        commands.Register("console_deactivate", "console_id:int", c => Command(c, s => s.Active = false));
        commands.Register("console_reset", "console_id:int", c => Command(c, s => s.Reset()));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        foreach (var (fighter, use) in _uses.ToList()) StepUse(fighter, use);
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var c in _all) hasher.Add((c.Active ? 1 : 0) | (c.Used ? 2 : 0));
        foreach (var (fighter, use) in _uses)
        {
            hasher.Add(fighter.Id);
            hasher.Add(use.Console.Id);
            hasher.Add(use.SlideLeft);
        }
    }

    /// <summary>One tick of a use: the slide, the animation, the activation at its action frame.</summary>
    private void StepUse(Fighter fighter, ConsoleUse use)
    {
        if (!fighter.Alive || !_world.Combat.Fighters.Contains(fighter))
        {
            Finish(fighter);
            return;
        }
        var controller = fighter.Controller;
        if (use.SlideLeft > 0)
        {
            var marker = use.Console.Console.Marker;
            var to = new Vector2(marker.X, marker.Z) - fighter.Ground;
            controller.Push(to / use.SlideLeft, _world.Combat.Level);
            // Turned a share of the way; no momentum left (a runner arriving at an alarm stops on the marker).
            controller.Place(controller.Position, fighter.Facing + Wrap(use.Console.Console.MarkerFacing - fighter.Facing) / use.SlideLeft);
            use.SlideLeft--;
            if (use.SlideLeft > 0) return;
            var type = (use.Console.Console.Object.Flags & ConsoleFlags.Punch) != 0 ? T.ConsolePunch : T.Console;
            use.Animation = controller.TryStart(type, force: true, blend: 0)?.Animation;   // snapped: no blend carries the run on
            if (use.Animation is null)
            {
                Activate(use.Console, fighter);
                Finish(fighter);
            }
            return;
        }
        if (controller.Animation != use.Animation)
        {
            Finish(fighter);   // knocked out of it: nothing happens
            return;
        }
        int action = use.Animation.ActionFrame >= 0 ? use.Animation.ActionFrame : use.Animation.FrameCount - 1;
        if (controller.Frame < action) return;
        Activate(use.Console, fighter);
        Finish(fighter);
    }

    private void Finish(Fighter fighter)
    {
        _uses.Remove(fighter);
        if (fighter.Driver == Hold) fighter.Driver = null;
    }

    private void SetActive(int id, bool active)
    {
        foreach (var c in WithId(id)) c.Active = active;
    }

    private CommandResult Command(CommandContext call, Action<ConsoleState> action)
    {
        int id = call.Int(0);
        var consoles = WithId(id).ToList();
        if (consoles.Count == 0) call.Missing("console", id.ToString(CultureInfo.InvariantCulture));
        foreach (var c in consoles) action(c);
        return CommandResult.Done();
    }

    /// <summary>The pelvis: the feet raised by the current animation's pelvis height.</summary>
    internal static Vector3 Pelvis(Fighter fighter) => fighter.Position + new Vector3(0, fighter.Controller.PelvisHeight, 0);

    /// <summary>Whether the level or another living character stands between <paramref name="from"/> and <paramref name="to"/>.</summary>
    internal bool Blocked(Fighter self, Vector3 from, Vector3 to)
    {
        if (Vector3.DistanceSquared(from, to) < 1e-8f) return false;
        if (_world.Combat.Level.Cast(from, to) is not null) return true;
        foreach (var other in _world.Combat.Fighters)
        {
            if (other == self || !other.Alive) continue;
            if (SegmentDistance(new Vector2(from.X, from.Z), new Vector2(to.X, to.Z), other.Ground) < other.Controller.Shape.Radius) return true;
        }
        return false;
    }

    private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / Math.Max(ab.LengthSquared(), 1e-8f), 0, 1);
        return Vector2.Distance(a + ab * t, p);
    }

    internal static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }

    private sealed class ConsoleUse(ConsoleState console, int slide)
    {
        public ConsoleState Console { get; } = console;
        public int SlideLeft { get; set; } = slide;
        public MoveAnimation? Animation { get; set; }
    }
}
