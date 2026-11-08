using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>What the use key does (or would do): nothing, use a console, talk to a neutral, open a manual door.</summary>
public enum UseKind { None, Console, Neutral, Door }

/// <summary>
/// The HUD prompt for the use key: its kind and the SUBTmessages key of its text (<c>autoprompt_useconsole</c>,
/// <c>autoprompt_usealarm</c>, <c>autoprompt_nci</c>, <c>autoprompt_usedoor</c>; the original's autoprompt events).
/// </summary>
public readonly record struct UsePrompt(UseKind Kind, string MessageKey)
{
    public static readonly UsePrompt None = new(UseKind.None, "");
}

/// <summary>
/// The player's use key (spec §7.1; the ruling "Use key"; R-Action as ruled): a press (the tick the player's
/// <see cref="CombatIntent.Use"/> goes down; <c>lock_keys</c> without <c>keys_action</c> already removed it) uses, in this
/// order, the console she may use (<see cref="Consoles.Usable"/>, whatever its state: an inactive one only answers with
/// its sound), the neutral she may talk to (<see cref="NeutralTalk.Candidate"/>), the door the key would try
/// (<see cref="Doors.ManualDoorFor"/>: a manual door opens; a locked one answers with the failure sound the doors
/// play). Nothing else happens (no taunt). <see cref="Prompt"/> says what a press would do, in the same order but only
/// for a ready console, a neutral and a door she can open; none while <c>ui_suppress_prompt</c> is set, while she uses
/// a console or talks, or when she is dead.
/// </summary>
public sealed partial class UseAction : ILevelSystem
{
    private readonly LevelWorld _world;
    private bool _held;

    public UseAction(LevelWorld world) => _world = world;

    public UsePrompt Prompt { get; private set; } = UsePrompt.None;

    /// <summary>What the last press did.</summary>
    public UseKind LastUse { get; private set; }

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        if (_world.Player is not { Alive: true } player)
        {
            Prompt = UsePrompt.None;
            _held = false;
            return;
        }
        bool down = player.Intent.Use;
        if (down && !_held) LastUse = Press(player);
        _held = down;
        Prompt = Look(player);
    }

    public void Hash(StateHasher hasher) => hasher.Add(_held ? 1 : 0);

    private UseKind Press(Fighter player)
    {
        if (_world.Consoles.Usable(player) is { } console && _world.Consoles.Use(player, console)) return UseKind.Console;
        if (_world.Neutrals.Candidate(player) is { } neutral && _world.Neutrals.Start(neutral)) return UseKind.Neutral;
        if (_world.Doors.ManualDoorFor(player) is { } door)
        {
            _world.Doors.TryOpenManual(player, door);
            return UseKind.Door;
        }
        return UseKind.None;
    }

    private UsePrompt Look(Fighter player)
    {
        if (_world.Variables["ui_suppress_prompt"].AsBool || _world.Consoles.Using(player) || _world.Neutrals.Talking)
            return UsePrompt.None;
        if (_world.Consoles.Usable(player) is { Ready: true } console)
            return new UsePrompt(UseKind.Console, console.AlarmPrompt ? "autoprompt_usealarm" : "autoprompt_useconsole");
        if (_world.Neutrals.Candidate(player) is not null) return new UsePrompt(UseKind.Neutral, "autoprompt_nci");
        if (_world.Doors.ManualDoorFor(player) is { } door && door.CanOpen(player))
            return new UsePrompt(UseKind.Door, "autoprompt_usedoor");
        return UsePrompt.None;
    }
}
