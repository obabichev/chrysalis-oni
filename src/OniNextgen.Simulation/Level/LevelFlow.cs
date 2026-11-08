using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Save points, the level's end and the countdown (R-BslSave, bsl.md §6, §8; spec §7.17, §7.30, §7.31; the ruling
/// "Checkpoints and level flow"; mid-level saves spec §7):
/// <list type="bullet">
/// <item><c>save_game K [autosave]</c> means "autosave here": it sets <see cref="SaveDue"/> (the host saves at the first safe
/// tick) and counts <see cref="SavesMade"/>; <c>autosave</c> also plays the autosave sound and shows the <c>autosave</c> message
/// for 120 ticks. Save points are 0–9 (0 warns, as the original did). <c>save_point</c> stays 0 in play, so <c>main</c> takes the
/// level's start branch.</item>
/// <item>Development only (<see cref="LevelWorldOptions.ScriptSavePoints"/>: <c>--from-save</c>, <c>--drive</c>, <c>--fights</c>,
/// <c>--saves</c>): the level starts with the continue stored for (level, <see cref="LevelWorldOptions.SavePoint"/>) in
/// <see cref="LevelWorldOptions.Checkpoints"/> (level 1's save point 1 has a built-in one that restores nothing), and
/// <c>save_game K</c> makes the player's continue for K (position, facing, health with the pending hypo, inventory, her weapon
/// with its magazine), stores it as the level's latest and sets <c>save_point</c> to K. <c>restore_game</c> applies the current
/// continue to the player (health scaled when her maximum differs, the weapon rebuilt; nothing for an ignore continue or none)
/// and always counts as a restore for the objective prompt (<see cref="TextState.RestoredAt"/>).</item>
/// <item><c>killed_griffen</c> and <c>did_kill_griffen</c> write and read <see cref="LevelWorldOptions.StoryFlags"/>.</item>
/// <item><c>win</c> and <c>lose</c> end the level (<see cref="LevelWorld.Outcome"/>, the first one counts); the host loads
/// <see cref="LevelOrder.Next"/> at save point 0 or brings her back.</item>
/// <item><c>timer_start s f</c>: a countdown of round(s × 60) ticks (at most an hour) in the Timer phase; the tick
/// sound every second until the last ten; at 0 the function <c>f</c> starts (no argument) and 00:00 stays for 300
/// ticks. <c>timer_stop</c> ends it (with the success sound while it runs) [L].</item>
/// </list>
/// </summary>
public sealed partial class LevelFlow : ILevelSystem
{
    public const int MaxSavePoint = 9;

    /// <summary>The story flag of <c>killed_griffen</c> / <c>did_kill_griffen</c>.</summary>
    public const string GriffinFlag = "killed_griffen";
    public const string AutosaveMessage = "autosave";
    public const int AutosaveMessageTicks = 120;

    /// <summary>The countdown's limit: one hour.</summary>
    public const int MaxTimerTicks = 60 * 60 * 60;

    /// <summary>No tick sound in the last ten seconds.</summary>
    public const int CriticalTimerTicks = 10 * 60;

    /// <summary>How long 00:00 stays after the countdown ran out.</summary>
    public const int ExpiredTimerTicks = 5 * 60;

    private enum TimerMode { Off, On, Expired }

    private readonly LevelWorld _world;
    private TimerMode _timer;
    private int _timerTicks;

    public LevelFlow(LevelWorld world)
    {
        _world = world;
        int level = world.Data.Number, point = world.Options.SavePoint;
        Continue = point > 0 ? world.Options.Checkpoints.Get(level, point) ?? Checkpoint.BuiltIn(level, point) : null;
    }

    /// <summary>The continue <c>restore_game</c> applies: the one the level was entered with, then the last one saved. Null in play (no <see cref="LevelWorldOptions.ScriptSavePoints"/>).</summary>
    public Checkpoint? Continue { get; private set; }

    /// <summary>A script called <c>save_game</c> since the host last took it (spec §5): the host saves at the first safe tick. Saved.</summary>
    public bool SaveDue { get; private set; }

    /// <summary>How many times <c>save_game</c> has run in this level (a menu run's <c>until saved N</c>: the slot no longer records a save point). Saved.</summary>
    public int SavesMade { get; private set; }

    /// <summary>The host takes the due, after a tick: true once per <c>save_game</c>.</summary>
    public bool TakeSaveDue()
    {
        bool due = SaveDue;
        SaveDue = false;
        return due;
    }

    /// <summary>The countdown's ticks left (0 while 00:00 shows after it ran out); null when there is none.</summary>
    public int? TimerTicksLeft => _timer switch { TimerMode.On => _timerTicks, TimerMode.Expired => 0, _ => null };

    /// <summary>The function the countdown starts at 0.</summary>
    public string? TimerFunction { get; private set; }

    /// <summary><c>win</c>: the level is won (unless it already ended).</summary>
    public void Win()
    {
        if (_world.Outcome == LevelOutcome.Playing) _world.Outcome = LevelOutcome.Won;
    }

    /// <summary><c>lose</c>: the level is lost (unless it already ended).</summary>
    public void Lose()
    {
        if (_world.Outcome == LevelOutcome.Playing) _world.Outcome = LevelOutcome.Lost;
    }

    /// <summary>The player's continue for <paramref name="savePoint"/> now; null without a player.</summary>
    public Checkpoint? Capture(int savePoint)
    {
        if (_world.Player is not { } p) return null;
        var inv = p.Inventory;
        var weapons = p.Weapon is { } w ? new[] { new WeaponSlot(w.Class.Name, w.Magazine) } : Array.Empty<WeaponSlot>();
        return new Checkpoint(_world.Data.Number, savePoint, p.Position, p.Facing, p.Health + p.PendingHypo, p.MaxHealth, p.PendingHypo,
            inv.Clips, inv.Cells, inv.Hypos, inv.Shields, inv.Cloaks, inv.Lsi, 0, weapons, Ignore: false);
    }

    /// <summary><c>restore_game</c>'s effect on the player (nothing for an ignore continue).</summary>
    public void Apply(Checkpoint checkpoint)
    {
        if (checkpoint.Ignore || _world.Player is not { } p) return;
        int health = checkpoint.MaxHealth == p.MaxHealth || checkpoint.MaxHealth <= 0
            ? checkpoint.Health
            : checkpoint.Health * p.MaxHealth / checkpoint.MaxHealth;
        if (health > 0) p.SetHealth(health);
        p.Controller.Teleport(checkpoint.Position);
        p.Controller.SetFacing(checkpoint.Facing);
        p.Moved();
        var inv = p.Inventory;
        (inv.Clips, inv.Cells, inv.Hypos, inv.Shields, inv.Cloaks, inv.Lsi) =
            (checkpoint.Clips, checkpoint.Cells, checkpoint.Hypos, checkpoint.Shields, checkpoint.Cloaks, checkpoint.Lsi);
        p.ReleaseWeapon();
        foreach (var slot in checkpoint.Weapons.Take(1))
        {
            if (_world.Data.Armory.Find(slot.Class) is { } weaponClass) p.Arm(new Weapon(weaponClass, slot.Magazine));
            else _world.Log.Missing("weapon", slot.Class, new SourcePos("restore_game", 0));
        }
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("save_game", "save_point:int [type:string{\"autosave\"} | ]", c =>
        {
            Save(c, c.Int(0), c.Has(1));
            return CommandResult.Done();
        });
        commands.Register("restore_game", "", c =>
        {
            Restore(c);
            return CommandResult.Done();
        });
        commands.Register("win", "*", _ =>
        {
            Win();
            return CommandResult.Done();
        });
        commands.Register("lose", "*", _ =>
        {
            Lose();
            return CommandResult.Done();
        });
        // The Griffin choice: level 18's two outros set it (grifdies 1, t35 0); level 19's restore and intro read it to pick
        // the final enemy (Mutant Muro or Griffin). It outlives the level, so it lives with the game (the slot); never set: 0.
        commands.Register("killed_griffen", "killed:int{0 | 1}", c =>
        {
            _world.Options.StoryFlags.SetStoryFlag(GriffinFlag, c.Int(0) != 0 ? 1 : 0);
            return CommandResult.Done();
        });
        commands.Register("did_kill_griffen", "", _ => CommandResult.Done(BslValue.Of(_world.Options.StoryFlags.StoryFlag(GriffinFlag))),
            BslType.Int);
        commands.Register("timer_start", "duration:float script:string", c =>
        {
            _timer = TimerMode.On;
            _timerTicks = (int)MathF.Round(Math.Clamp(c.Float(0) * 60, 0, MaxTimerTicks));
            TimerFunction = c.Str(1);
            return CommandResult.Done();
        });
        commands.Register("timer_stop", "", _ =>
        {
            if (_timer == TimerMode.On) _world.Sound.Event(GameSoundEvent.TimerSuccess);
            _timer = TimerMode.Off;
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Timer) return;
        switch (_timer)
        {
            case TimerMode.On:
                if (_timerTicks > CriticalTimerTicks && _timerTicks % 60 == 0) _world.Sound.Event(GameSoundEvent.TimerTick);
                if (--_timerTicks > 0) break;
                _timer = TimerMode.Expired;
                _timerTicks = ExpiredTimerTicks;
                StartTimerFunction();
                break;
            case TimerMode.Expired:
                if (--_timerTicks <= 0) _timer = TimerMode.Off;
                break;
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)_timer);
        hasher.Add(_timerTicks);
        hasher.Add(TimerFunction);
        hasher.Add(Continue?.SavePoint ?? -1);
        hasher.Add(Continue?.Health ?? -1);
        hasher.Add(Continue?.Position ?? default);
    }

    private void Save(CommandContext call, int point, bool autosave)
    {
        if (autosave)
        {
            _world.Sound.Event(GameSoundEvent.Autosave);
            _world.Text.ShowMessage(AutosaveMessage, AutosaveMessageTicks);
        }
        if (point is < 0 or > MaxSavePoint)
        {
            call.Warn($"save point {point} is not 0–{MaxSavePoint}");
            return;
        }
        if (point == 0) call.Warn("invalid save point 0");
        SaveDue = true;   // spec §7: it now means "autosave here"
        SavesMade++;      // the menu runs' "until saved": the slot no longer records a save point
        if (!_world.Options.ScriptSavePoints) return;   // save_point stays 0 in play: main takes the level's start branch
        if (Capture(point) is not { } checkpoint) return;
        Continue = checkpoint;
        _world.Options.Checkpoints.Put(checkpoint);
        _world.Variables.TrySet("save_point", BslValue.Of(point), out _);
    }

    private void Restore(CommandContext call)
    {
        _world.Text.RestoredAt = _world.Tick;
        if (Continue is not { SavePoint: > 0 } checkpoint)
        {
            call.Warn("no continue to restore");
            return;
        }
        Apply(checkpoint);
    }

    /// <summary>The countdown's function, with no argument (R-BslEvents' timer call); a missing one is a missing object.</summary>
    private void StartTimerFunction()
    {
        if (!_world.Options.Scripts || TimerFunction is not { Length: > 0 } function) return;
        if (_world.Scripts.HasFunction(function)) _world.Scripts.Start(function, origin: "timer");
        else _world.Log.Missing("function", function, new SourcePos("timer", 0));
    }
}
