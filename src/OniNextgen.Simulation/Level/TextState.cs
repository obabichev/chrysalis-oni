using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Where a text shows (sound.md §5.2, §5.3): the message area, the in-game subtitle line, or the console text area (the lower bar in a cutscene).</summary>
public enum TextArea { Message, Subtitle, Console }

/// <summary>
/// A text on screen (R-Message, R-SubtitlesOn): its key (the message name, the subtitle key, or empty for <c>dmsg</c>),
/// the plain text and its colour spans (R-TextMarkup), the tick it appeared, the tick it is gone
/// (<see cref="Forever"/>: until removed) and the tick its fade starts (<see cref="TextState.FadeTicks"/> before the end).
/// </summary>
public sealed record ShownText(string Key, string Text, IReadOnlyList<TextSpan> Spans, int StartTick, int EndTick, int FadeFrom, TextArea Area)
{
    public const int Forever = int.MaxValue;
}

/// <summary>
/// The text the scripts and the dialogue put on screen, the objectives, the compass target, the HUD switches and the
/// modal text screens (sound.md §5.2–§5.6, cutscenes.md §4.7; R-Message, R-SubtitlesOn, R-TextConsole, R-Objective,
/// R-BslModal; spec §7.28, §7.31; the rulings "Modal screens" and "Checkpoints"):
/// <list type="bullet">
/// <item><c>message name [ticks]</c> shows the SUBTmessages text <c>name</c> (exact, case ignored) in the message area,
/// else the subtitle the name without its first character finds in the subtitle area, else it is a missing object
/// (<c>message &lt;name&gt;</c>). Ticks 0 or none: until removed. The message area keeps the newest
/// <see cref="MaxMessages"/>; a text fades over its last <see cref="FadeTicks"/> ticks; <c>message_remove name</c>
/// (or every message without a name) starts that fade at once. <c>dmsg</c> shows its text for
/// <see cref="DebugMessageTicks"/> ticks (and is the debug line).</item>
/// <item>A dialogue line (a <see cref="SoundCueKind.DialogueStart"/> cue, not silent) shows its subtitle (sound.md §5.1)
/// until the line's end + <see cref="SubtitleStayTicks"/>, in the console area while the letterbox is up, else in the
/// subtitle area. A new line replaces the shown subtitle. An AI's callout (a <see cref="SoundCueKind.Callout"/> cue,
/// R-Callouts) shows its subtitle the same way in the subtitle area, for its line's length +
/// <see cref="SubtitleStayTicks"/>, only outside cutscenes and when no dialogue subtitle shows (a newer callout replaces
/// an older one). Subtitles are presentation only (not in the state hash).</item>
/// <item><c>text_console name</c> and <c>splash_screen texture</c> open a modal screen and stall; the world stands
/// still until the host dismisses it, then the command returns and the task goes on in the same tick. A missing
/// console is a missing object and opens nothing.</item>
/// <item><c>objective_set page [silent]</c> selects the page (clamped to the page count; the same page again does
/// nothing). Unless silent or within <see cref="QuietAfterRestoreTicks"/> ticks of a restore, a prompt is pending: at
/// once, then every <see cref="PromptRepeatTicks"/> ticks until the player looks at the objective
/// (<see cref="ShowObjective"/>), the <c>new_objective</c> message shows for <see cref="PromptTicks"/> ticks (when not
/// already shown) with the <c>objective_new</c> sound the first time and <c>objective_prompt</c> after (no sound in a
/// cutscene); <c>ui_suppress_prompt</c> holds it back. <c>objective_complete</c> only plays its sound.</item>
/// <item><c>target_set flag distance</c> points the compass at the flag (distance 0 turns it off; a target within
/// <see cref="SameTargetDistance"/> units of the current one is ignored); <c>ui_show_element</c> switches the HUD's
/// left or right side, <c>ui_flash_element</c> makes an element (or <c>all</c>) flash.</item>
/// </list>
/// </summary>
public sealed partial class TextState : ILevelSystem
{
    public const int FadeTicks = 64;
    public const int MaxMessages = 10;
    public const int SubtitleStayTicks = 60;
    public const int DebugMessageTicks = 600;

    /// <summary>How long the <c>new_objective</c> prompt message shows [L].</summary>
    public const int PromptTicks = 240;

    /// <summary>A pending objective prompt repeats after 30 s [L].</summary>
    public const int PromptRepeatTicks = 1800;

    /// <summary>An objective set this soon after <c>restore_game</c> is silent [L].</summary>
    public const int QuietAfterRestoreTicks = 300;

    public const float SameTargetDistance = 10;
    public const string NewObjectiveMessage = "new_objective";


    /// <summary>The HUD sides <c>ui_show_element</c> switches.</summary>
    public static readonly IReadOnlyList<string> SideElements = new[] { "left", "right" };

    /// <summary>The HUD elements <c>ui_flash_element</c> knows [L].</summary>
    public static readonly IReadOnlyList<string> FlashElements = new[]
    {
        "health", "damage", "invis", "shield", "hypo", "weapon", "ammo", "compass", "arrow", "ballistic", "energy", "lsi",
    };

    private readonly LevelWorld _world;
    private readonly List<ShownText> _messages = new();
    private readonly Dictionary<string, bool> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _flashing = new(StringComparer.Ordinal);
    private ScriptTask? _modalTask;
    private bool _calloutShown;
    private int _objective;
    private bool _promptPending, _promptImmediate;
    private int _lastPrompt;
    private int _restoredAt = -1;

    public TextState(LevelWorld world)
    {
        _world = world;
        foreach (var side in SideElements) _shown[side] = true;
        foreach (var element in FlashElements) _flashing[element] = false;
    }

    private GameText Text => _world.Data.Text;

    /// <summary>The script messages on screen, oldest first (fading ones included).</summary>
    public IReadOnlyList<ShownText> Messages => _messages;

    /// <summary>The subtitle of the last dialogue line, while it shows.</summary>
    public ShownText? Subtitle { get; private set; }

    /// <summary>The objective page (1-based; null before the first <c>objective_set</c> or after page 0).</summary>
    public int? Objective => _objective > 0 ? _objective : null;

    /// <summary>The level's objective pages (OPge; null when the level has none).</summary>
    public ObjectivePages? Pages => Text.Objectives;

    /// <summary>The tick of the last objective change (−1: never).</summary>
    public int ObjectiveChangedAt { get; private set; } = -1;

    /// <summary>A new objective has not been looked at yet (the HUD highlights the objective; the prompt repeats).</summary>
    public bool ObjectivePromptVisible => _promptPending;

    /// <summary>The tick the player last looked at the objective (<see cref="ShowObjective"/>; −1: never).</summary>
    public int ObjectiveShownAt { get; private set; } = -1;

    /// <summary>
    /// The objective page is up: looked at and not closed since, and the level has that page
    /// (R-ObjectiveClose; the HUD also hides it while <see cref="Cutscene.HudHidden"/>).
    /// </summary>
    public bool ObjectivePageOpen => ObjectiveShownAt >= 0
        && Objective is { } page && Pages is { } pages && page <= pages.Pages.Count;

    /// <summary>The compass target (a flag's position; null: none).</summary>
    public Vector3? Target { get; private set; }

    /// <summary>Within this distance of the target the compass arrow is not needed (units).</summary>
    public float TargetMinDistance { get; private set; }

    /// <summary><c>ui_show_element</c>: the HUD's left and right sides.</summary>
    public IReadOnlyDictionary<string, bool> UiShown => _shown;

    /// <summary><c>ui_flash_element</c>: the HUD elements that flash.</summary>
    public IReadOnlyDictionary<string, bool> UiFlashing => _flashing;

    /// <summary>
    /// The tick of the last <c>restore_game</c> (−1: none). Setting it ends a pending objective prompt and makes an
    /// objective set in the next <see cref="QuietAfterRestoreTicks"/> ticks silent.
    /// </summary>
    public int RestoredAt
    {
        get => _restoredAt;
        set
        {
            _restoredAt = value;
            _promptPending = false;
            Remove(NewObjectiveMessage);
        }
    }

    /// <summary>How opaque a text is at <paramref name="tick"/>: 1, then linearly to 0 over its last <see cref="FadeTicks"/> ticks.</summary>
    public float Alpha(ShownText text, int tick)
    {
        if (tick < text.FadeFrom) return 1;
        if (text.EndTick == ShownText.Forever) return 1;
        return Math.Clamp((text.EndTick - tick) / (float)FadeTicks, 0, 1);
    }

    /// <summary>The objective key (O): the player looks at the current objective; a pending prompt ends.</summary>
    public void ShowObjective()
    {
        ObjectiveShownAt = _world.Tick;
        _promptPending = false;
        Remove(NewObjectiveMessage);
    }

    /// <summary>R-ObjectiveClose: the O key: the page opens (<see cref="ShowObjective"/>), or closes when it is up.</summary>
    public void ToggleObjective()
    {
        if (!CloseObjective()) ShowObjective();
    }

    /// <summary>R-ObjectiveClose: the page closes now; false when none was up.</summary>
    public bool CloseObjective()
    {
        if (!ObjectivePageOpen) return false;
        ObjectiveShownAt = -1;
        return true;
    }

    /// <summary>The subtitle goes (the letterbox stopping, <c>end_cutscene</c>, the start of a skip).</summary>
    public void ClearSubtitle() => Subtitle = null;

    /// <summary>Shows a SUBTmessages text by key (true), as <c>message</c> does; false when the table lacks it.</summary>
    public bool ShowMessage(string key, int ticks)
    {
        if (Text.Message(key) is not { } text) return false;
        Add(key, text, ticks, TextArea.Message);
        return true;
    }

    /// <summary>Starts the fade of the messages with <paramref name="key"/> (every message when null); false when none matched.</summary>
    public bool Remove(string? key)
    {
        bool found = false;
        for (int i = 0; i < _messages.Count; i++)
        {
            var m = _messages[i];
            if (key is not null && m.Key != key) continue;
            found = true;
            int end = Math.Min(m.EndTick, _world.Tick + FadeTicks);
            _messages[i] = m with { EndTick = end, FadeFrom = Math.Min(m.FadeFrom, end - FadeTicks) };
        }
        return found;
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("message", "message:string [timer:int]", c =>
        {
            string key = c.Str(0);
            int ticks = c.Has(1) ? c.Int(1) : 0;
            if (ShowMessage(key, ticks)) return CommandResult.Done();
            if (key.Length > 0 && Text.Subtitle(key[1..]) is { } subtitle) Add(key, subtitle, ticks, TextArea.Subtitle);
            else c.Missing("message", key);
            return CommandResult.Done();
        });
        commands.Register("message_remove", "[message:string | ]", c =>
        {
            Remove(c.Has(0) ? c.Str(0) : null);
            return CommandResult.Done();
        });
        commands.Register("dmsg", "astring:string", c =>
        {
            Add("", c.Str(0), DebugMessageTicks, TextArea.Message);
            _world.Print(c.Str(0));
            return CommandResult.Done();
        });
        commands.Register("text_console", "name:string", c =>
        {
            if (Text.Console(c.Str(0)) is not { } console)
            {
                c.Missing("text console", c.Str(0));
                return CommandResult.Done();
            }
            return Modal(c, new ModalScreen(ModalKind.TextConsole, console.Name, c.Task, console));
        });
        commands.Register("splash_screen", "texture:string", c =>
            Modal(c, new ModalScreen(ModalKind.Splash, c.Str(0), c.Task, Texture: c.Str(0))));
        commands.Register("objective_set", "page:int [make_silent:string{\"silent\"} | ]", c =>
        {
            SetObjective(c.Int(0), c.Has(1));
            return CommandResult.Done();
        });
        commands.Register("objective_complete", "", _ =>
        {
            _world.Sound.Event(GameSoundEvent.ObjectiveComplete);
            return CommandResult.Done();
        });
        commands.Register("target_set", "flag_id:int min_distance:float", c =>
        {
            if (c.Float(1) == 0) Target = null;
            else if (!_world.Data.Objects.Flags.TryGetValue(c.Int(0), out var flag)) c.Missing("flag", c.Str(0));
            else if (Target is not { } current || Vector3.Distance(current, flag.Position) >= SameTargetDistance)
            {
                Target = flag.Position;
                TargetMinDistance = c.Float(1);
                // R-CompassSound (the moment is ours, like the item sounds): a new target, not in a cutscene or right after a restore.
                if (!_world.Letterbox && !(_restoredAt >= 0 && _world.Tick < _restoredAt + QuietAfterRestoreTicks))
                    _world.Sound.Event(GameSoundEvent.Compass);
            }
            return CommandResult.Done();
        });
        commands.Register("ui_show_element", "element_name:string show:int", c =>
        {
            if (_shown.ContainsKey(c.Str(0))) _shown[c.Str(0)] = c.Int(1) > 0;
            else c.Warn($"ui_show_element: unknown element '{c.Str(0)}'");
            return CommandResult.Done();
        });
        commands.Register("ui_flash_element", "element_name:string fill:int", c =>
        {
            string name = c.Str(0);
            if (name == "all")
                foreach (var element in FlashElements) _flashing[element] = c.Int(1) > 0;
            else if (_flashing.ContainsKey(name)) _flashing[name] = c.Int(1) > 0;
            else c.Warn($"ui_flash_element: unknown element '{name}'");
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Presentation) return;
        // R-WeaponDial (ours): the weapon dial a script hid comes back once the player carries a weapon. Level 1's training
        // hides it until its pistol lesson shows it at the pickup; a lesson that stalls must not keep it hidden for the rest
        // of the level.
        if (!_shown["left"] && _world.Player?.Weapon is not null) _shown["left"] = true;
        foreach (var cue in _world.Sound.Cues)
        {
            if (cue.Kind is not (SoundCueKind.DialogueStart or SoundCueKind.Callout) || cue.Tick != _world.Tick || cue.Silent) continue;
            if (Text.Subtitle(cue.Name) is not { } text) continue;
            if (cue.Kind == SoundCueKind.Callout)
            {
                // R-Callouts: shown only outside cutscenes and when no dialogue subtitle shows.
                if (_world.Cutscene.InCutscene || _world.Letterbox || Subtitle is not null && !_calloutShown) continue;
                Subtitle = Shown(Text.SubtitleKey(cue.Name) ?? cue.Name, text,
                    _world.Tick + _world.Data.Sounds.DialogueTicks(cue.Name) + SubtitleStayTicks, TextArea.Subtitle);
                _calloutShown = true;
                continue;
            }
            int end = _world.Sound.DialogueEndsAt + SubtitleStayTicks;
            Subtitle = Shown(Text.SubtitleKey(cue.Name) ?? cue.Name, text, end, _world.Letterbox ? TextArea.Console : TextArea.Subtitle);
            _calloutShown = false;
        }
        Prompt();
        int now = _world.Tick + 1;   // what is left on screen after this tick
        _messages.RemoveAll(m => m.EndTick <= now);
        if (Subtitle is { } s && s.EndTick <= now) Subtitle = null;
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var m in _messages)
        {
            hasher.Add(m.Key);
            hasher.Add(m.EndTick);
            hasher.Add(m.FadeFrom);
        }
        hasher.Add(_objective);
        hasher.Add((_promptPending ? 1 : 0) | (_promptImmediate ? 2 : 0));
        hasher.Add(_lastPrompt);
        hasher.Add(_restoredAt);
        hasher.Add(Target ?? new Vector3(float.NaN));
        hasher.Add(TargetMinDistance);
        foreach (var (name, on) in _shown.OrderBy(e => e.Key, StringComparer.Ordinal).Concat(_flashing.OrderBy(e => e.Key, StringComparer.Ordinal)))
        {
            hasher.Add(name);
            hasher.Add(on ? 1 : 0);
        }
    }

    /// <summary>R-BslModal: open the screen and stall; the retry after the host dismissed it returns at once.</summary>
    private CommandResult Modal(CommandContext call, ModalScreen screen)
    {
        if (call.Task is null)
        {
            _world.OpenModal(screen);
            return CommandResult.Done();
        }
        if (_modalTask == call.Task)
        {
            if (_world.Modal is not null) return CommandResult.Stall;
            _modalTask = null;
            return CommandResult.Done();
        }
        if (_world.Modal is not null) return CommandResult.Stall;   // another screen is open: wait for it
        _modalTask = call.Task;
        _world.OpenModal(screen);
        return CommandResult.Stall;
    }

    private void SetObjective(int page, bool silent)
    {
        if (Pages is not { } pages) return;
        int clamped = Math.Min(page, pages.Pages.Count);
        if (clamped == _objective) return;
        _objective = clamped;
        ObjectiveChangedAt = _world.Tick;
        if (_restoredAt >= 0 && _world.Tick < _restoredAt + QuietAfterRestoreTicks) silent = true;
        if (silent) return;
        _promptPending = true;
        _promptImmediate = true;
    }

    /// <summary>The pending objective prompt: at once, then every <see cref="PromptRepeatTicks"/> ticks [L].</summary>
    private void Prompt()
    {
        if (!_promptPending || _world.Variables["ui_suppress_prompt"].AsBool) return;
        if (!_promptImmediate && _world.Tick - _lastPrompt <= PromptRepeatTicks) return;
        if (!_world.Letterbox)
            _world.Sound.Event(_promptImmediate ? GameSoundEvent.ObjectiveNew : GameSoundEvent.ObjectivePrompt);
        if (!_messages.Any(m => m.Key == NewObjectiveMessage)) ShowMessage(NewObjectiveMessage, PromptTicks);
        _promptImmediate = false;
        _lastPrompt = _world.Tick;
    }

    private void Add(string key, string text, int ticks, TextArea area)
    {
        if (text.Length == 0) return;
        if (_messages.Count == MaxMessages) _messages.RemoveAt(0);
        _messages.Add(Shown(key, text, ticks > 0 ? _world.Tick + ticks : ShownText.Forever, area));
    }

    private ShownText Shown(string key, string text, int end, TextArea area) =>
        new(key, TextMarkup.Plain(text), TextMarkup.Parse(text), _world.Tick, end,
            end == ShownText.Forever ? ShownText.Forever : end - FadeTicks, area);
}
