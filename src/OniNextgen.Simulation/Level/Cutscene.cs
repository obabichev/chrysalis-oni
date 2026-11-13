using System.Numerics;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>The <c>begin_cutscene</c> flags (cutscenes.md §4.1): what the cutscene leaves alone.</summary>
[Flags]
public enum CutsceneFlags { None = 0, Weapon = 1, Jello = 2, Ai = 4, Invis = 8, NoSync = 16, KeepParticles = 32, Animation = 64, NoJump = 128 }

/// <summary>The screen fade after the last tick: its colour (0–1 per component) and opacity.</summary>
public readonly record struct FadeState(Vector3 Color, float Alpha);

/// <summary>
/// A portrait insert (R-INSERTS) after the last tick: its TXMP name, its size and top-left position on the 1024×728
/// virtual area, the position codes it moves from and to at <see cref="Speed"/> virtual pixels a tick, mirrored or
/// not; <see cref="Leaving"/> once <c>cinematic_stop</c> sends it away (it is deleted on arrival); <see
/// cref="Arrived"/> once it rests on its end code.
/// </summary>
public sealed record PortraitInsert(string Texture, Vector2 Size, int From, int To, float Speed, bool Mirror, Vector2 Position, bool Leaving,
    bool Arrived = false);

/// <summary>
/// Where a portrait insert goes on the window (R-INSERTS-FIT, playtest 1). The original scales the 1024×768 virtual
/// screen by width/1024 and height/768 separately, stretching the portraits on wide windows; ours keeps the picture's
/// aspect with the smaller of the two scales and maps the insert's centre the original's way, so an insert inside the
/// virtual screen stays inside the window at any size. A texture-sized (−1) insert, which the world places by the
/// codes as if it had no size, is shifted along its whole path to where its real size puts it, and an insert resting
/// on an on-screen code (1–9) is also kept wholly inside the window, with room for its frame (R-InsertFrame). Fly-ins
/// and fly-outs still travel from and to off-screen codes.
/// </summary>
public static class InsertLayout
{
    /// <summary>The highest on-screen position code (1–9: corners, edges, centre).</summary>
    public const int LastOnScreenCode = 9;

    /// <summary>
    /// The insert's top-left corner and size in window pixels; <paramref name="drawSize"/> is its size in virtual
    /// pixels (the texture's where the script gave −1), <paramref name="window"/> the window's size,
    /// <paramref name="margin"/> what a resting insert keeps clear of the window's edges (window pixels: its frame).
    /// </summary>
    public static (Vector2 Position, Vector2 Size) Place(PortraitInsert insert, Vector2 drawSize, Vector2 window, float margin = 0)
    {
        float sx = window.X / Cutscene.ScreenWidth, sy = window.Y / Cutscene.ScreenHeight, s = MathF.Min(sx, sy);
        var placed = new Vector2(insert.Size.X < 0 ? 0 : drawSize.X, insert.Size.Y < 0 ? 0 : drawSize.Y);
        var position = insert.Position;
        if (placed != drawSize)
        {
            // A texture-sized (−1) insert: the world placed it by the codes as if it had no size; shift its whole path
            // by what its real size changes at its on-screen end, as the original (which knows the texture) places it.
            int code = insert.Leaving ? insert.From : insert.To;
            position += Cutscene.Corner(code, drawSize) - Cutscene.Corner(code, placed);
        }
        var centre = position + drawSize / 2;
        var size = drawSize * s;
        var at = new Vector2(centre.X * sx, centre.Y * sy) - size / 2;
        if (insert.Arrived && !insert.Leaving && insert.To is >= 1 and <= LastOnScreenCode)
            at = Vector2.Clamp(at, new Vector2(margin), Vector2.Max(new Vector2(margin), window - size - new Vector2(margin)));
        return (at, size);
    }
}

/// <summary>
/// The cutscene state, the letterbox, the fades, the portrait inserts and the skip (R-CUTSCENE, R-FADE, R-INSERTS,
/// R-SYNC, R-SKIP-SCOPE, R-SKIP-RUN, R-SKIP-SOUND; cutscenes.md §4, §6; spec §7.19, §7.22; the ruling "Skip").
/// <list type="bullet">
/// <item><c>begin_cutscene [flags]</c>: the letterbox starts; the player leaves fight mode and, unless <c>animation</c>,
/// stands still (not while a scripted animation holds her); unless <c>weapon</c> her drawn weapon goes into a cinematic
/// holster; unless <c>ai</c> every AI is passive: the same switch as the scripts' <c>ai2_allpassive</c>
/// (<see cref="LevelWorld.AllPassive"/>; power's intro notes that begin_cutscene does a silent <c>ai2_allpassive 1</c>, and
/// compound's intro turns it on again before <c>end_cutscene</c> and expects its AIs to act afterwards); input is off. Jello, particles and sync are not modelled; without the invis flag her phase cloak ends.
/// <c>end_cutscene</c>: input on, AI active again (the switch off, whoever set it), every insert deleted, the letterbox stops (the subtitle is cleared),
/// the cinematic holster draws her weapon again.</item>
/// <item><c>letterbox 1|0</c>: the bars alone, 60 ticks in or out (<see cref="LetterboxHeight"/> of the screen each);
/// the HUD is hidden from the first tick of the bars until they are told to go.</item>
/// <item><c>fade_out [r g b] ticks</c> and <c>fade_in ticks</c> as cutscenes.md §4.5: the weight is t^1.9 of the elapsed
/// part, t counted in game ticks after the tick the fade began; a fade-in only runs while a fade is on and ends it.</item>
/// <item><c>cinematic_start</c>/<c>cinematic_stop</c> move portrait inserts between position codes (1–9 on screen,
/// 10–25 off it) [L]; <c>cutscene_sync</c> does nothing (R-SYNC).</item>
/// <item>The skip (<see cref="RequestSkip"/>, <see cref="LevelWorld.RunSkip"/>): offered inside a cutscene, or while
/// input is off with the camera out of follow mode, after the first <see cref="SkipGuardTicks"/> ticks of that span;
/// whole ticks then run with the sound cues silent until <c>end_cutscene</c>, <c>letterbox 0</c>, input back outside a
/// cutscene, the camera back in follow mode outside a cutscene, a modal screen, the level's end or the player's
/// death. Nothing the world does depends on skipping, so the state after a skip is the played one.</item>
/// </list>
/// </summary>
public sealed partial class Cutscene : ILevelSystem
{
    /// <summary>The bars take this many ticks to slide fully in or out (1.25 of 75 pixels a tick).</summary>
    public const int LetterboxTicks = 60;

    /// <summary>Each bar's height when fully in: 75 pixels of a 480-pixel screen.</summary>
    public const float LetterboxHeight = 75f / 480;

    public const float FadeExponent = 1.9f;

    /// <summary>A skip is refused in the first ticks of a skippable span.</summary>
    public const int SkipGuardTicks = 30;

    /// <summary>The inserts' virtual area (768 less 40 pixels kept for the subtitles) and margins [L].</summary>
    public const float InsertAreaWidth = 1024, InsertAreaHeight = 728, InsertMarginX = 20, InsertMarginY = 65;

    /// <summary>The virtual screen the inserts are scaled from (the original's 1024 × 768) [L].</summary>
    public const float ScreenWidth = 1024, ScreenHeight = 768;

    public const int MaxInsertPosition = 25;

    /// <summary>The position codes [L]: x and y margin signs, whether the far screen edge is added, and the insert's corner at the point.</summary>
    private static readonly (int X, int Y, bool Width, bool Height, int Col, int Row)[] Codes =
    {
        (0, 0, false, false, 0, 0),
        (1, 1, false, false, 0, 0), (0, 1, false, false, 1, 0), (-1, 1, true, false, 2, 0),
        (1, 0, false, false, 0, 1), (0, 0, false, false, 1, 1), (-1, 0, true, false, 2, 1),
        (1, -1, false, true, 0, 2), (0, -1, false, true, 1, 2), (-1, -1, true, true, 2, 2),
        (-1, -1, false, false, 2, 2), (1, -1, false, false, 0, 2), (0, -1, false, false, 1, 2), (-1, -1, true, false, 2, 2),
        (1, -1, true, false, 0, 2), (-1, 1, false, false, 2, 0), (1, 1, true, false, 0, 0), (-1, 0, false, false, 2, 1),
        (1, 0, true, false, 0, 1), (-1, -1, false, true, 2, 2), (1, -1, true, true, 0, 2), (-1, 1, false, true, 2, 0),
        (1, 1, false, true, 0, 0), (0, 1, false, true, 1, 0), (-1, 1, true, true, 2, 0), (1, 1, true, true, 0, 0),
    };

    private static readonly string[] FlagNames = { "weapon", "jello", "ai", "invis", "nosync", "keepparticles", "animation", "nojump" };

    private readonly LevelWorld _world;
    private readonly List<Insert> _inserts = new();
    private int _letterboxTicks;
    private bool _fading;
    private Vector3 _fadeColor;
    private float _fadeFrom, _fadeTo;
    private int _fadeStart, _fadeEnd;
    private bool _cinematicHolster;
    private int _spanStart;
    private bool _inSpan;
    private string? _stopEvent;

    public Cutscene(LevelWorld world) => _world = world;

    /// <summary>Between <c>begin_cutscene</c> and <c>end_cutscene</c>.</summary>
    public bool InCutscene { get; private set; }

    /// <summary>The flags of the last <c>begin_cutscene</c>.</summary>
    public CutsceneFlags Flags { get; private set; }

    /// <summary>The bars are told to be in (also <see cref="LevelWorld.Letterbox"/>).</summary>
    public bool LetterboxOn { get; private set; }

    /// <summary>How far the bars are in after the last tick, 0…1 (× <see cref="LetterboxHeight"/> of the screen height each).</summary>
    public float Letterbox => _letterboxTicks / (float)LetterboxTicks;

    /// <summary>The HUD is hidden: from the first tick of the bars until they are told to go.</summary>
    public bool HudHidden => LetterboxOn;

    /// <summary>A fade is on (out, held, or coming back in).</summary>
    public bool Fading => _fading;

    /// <summary>The fade after the last tick.</summary>
    public FadeState Fade => _fading ? new FadeState(_fadeColor, FadeAlpha(_world.Tick)) : new FadeState(_fadeColor, 0);

    /// <summary>The portrait inserts after the last tick, oldest first.</summary>
    public IReadOnlyList<PortraitInsert> Inserts => _inserts.Select(i => i.Snapshot()).ToList();

    /// <summary>R-SKIP-SCOPE: a skip can start now.</summary>
    public bool CanSkip => !Skipping && _world.Modal is null && _world.Outcome == LevelOutcome.Playing && _inSpan && InScope()
                           && _world.Tick - _spanStart >= SkipGuardTicks;

    /// <summary>Whole ticks are being run without being presented (<see cref="LevelWorld.RunSkip"/>).</summary>
    public bool Skipping { get; private set; }

    /// <summary>Why the last skip stopped: <c>end_cutscene</c>, <c>letterbox 0</c>, <c>input</c>, <c>camera</c>, <c>modal</c>, <c>win</c>, <c>lose</c> or <c>death</c>.</summary>
    public string? SkipStoppedBy { get; private set; }

    /// <summary>Starts a skip when one is offered: the sound cues go silent and the subtitle goes; false when none is offered.</summary>
    public bool RequestSkip()
    {
        if (!CanSkip) return false;
        Skipping = true;
        SkipStoppedBy = null;
        _stopEvent = null;
        _world.Sound.Silent = true;
        _world.Text.ClearSubtitle();
        return true;
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("begin_cutscene", "*", c =>
        {
            Begin(ParseFlags(c));
            return CommandResult.Done();
        });
        commands.Register("end_cutscene", "", _ =>
        {
            End();
            return CommandResult.Done();
        });
        commands.Register("letterbox", "start_stop:int{0 | 1}", c =>
        {
            SetLetterbox(c.Int(0) != 0);
            return CommandResult.Done();
        });
        commands.Register("fade_out", "[r:float | r:int] [g:float | g:int] [b:float | b:int] ticks:int", c =>
        {
            var color = new Vector3(Math.Clamp(c.Float(0), 0, 1), Math.Clamp(c.Float(1), 0, 1), Math.Clamp(c.Float(2), 0, 1));
            FadeOut(color, c.Int(3));
            return CommandResult.Done();
        });
        commands.Register("fade_in", "ticks:int", c =>
        {
            FadeIn(c.Int(0));
            return CommandResult.Done();
        });
        commands.Register("cinematic_start",
            "bitmap_name:string draw_width:int draw_height:int start:int end:int velocity:float mirror:bool", c =>
            {
                StartInsert(c.Str(0), c.Int(1), c.Int(2), c.Int(3), c.Int(4), c.Float(5), c.Bool(6));
                return CommandResult.Done();
            });
        commands.Register("cinematic_stop", "bitmap_name:string end:int velocity:float", c =>
        {
            StopInsert(c.Str(0), c.Int(1), c.Float(2));
            return CommandResult.Done();
        });
        commands.Register("cutscene_sync", "*", _ => CommandResult.Done());
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Presentation) return;
        if (LetterboxOn && _letterboxTicks < LetterboxTicks) _letterboxTicks++;
        else if (!LetterboxOn && _letterboxTicks > 0) _letterboxTicks--;
        // A fade-in is over once it has come back to nothing (what is left on screen after this tick).
        if (_fading && _fadeTo == 0 && FadeAlpha(_world.Tick + 1) <= 0) _fading = false;
        foreach (var insert in _inserts) insert.Step();
        _inserts.RemoveAll(i => i.Deleted);
        bool scope = InScope();
        if (scope && !_inSpan) _spanStart = _world.Tick;
        _inSpan = scope;
        if (Skipping && SkipStop() is { } reason) StopSkip(reason);
        _stopEvent = null;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((InCutscene ? 1 : 0) | (LetterboxOn ? 2 : 0) | (_cinematicHolster ? 8 : 0) | (_fading ? 16 : 0));
        hasher.Add((int)Flags);
        hasher.Add(_letterboxTicks);
        hasher.Add(_fadeColor);
        hasher.Add(_fadeFrom);
        hasher.Add(_fadeTo);
        hasher.Add(_fadeStart);
        hasher.Add(_fadeEnd);
        foreach (var insert in _inserts)
        {
            hasher.Add(insert.Texture);
            hasher.Add(insert.Position.X);
            hasher.Add(insert.Position.Y);
            hasher.Add(insert.Steps);
        }
    }

    /// <summary>Called by <see cref="LevelWorld.RunSkip"/> when the world cannot step (a modal screen is open).</summary>
    internal void StopSkipAtModal()
    {
        if (Skipping) StopSkip("modal");
    }

    private void Begin(CutsceneFlags flags)
    {
        Flags = flags;
        SetLetterbox(true);
        if (_world.Player is { } player)
        {
            player.ExitCombat();
            if ((flags & CutsceneFlags.Invis) == 0) player.Inventory.Cloaks = 0;   // cutscenes.md: invisibility ends
            string before = player.Controller.Animation.ShortName;
            if ((flags & CutsceneFlags.Animation) == 0)
            {
                player.StandForCutscene();
                _world.Combat.CancelIntent(player);
            }
            // The user's logs say what a cutscene found her doing and what it made of it (play-through 1, level 4's end).
            _world.Log.Note($"cutscene: begin_cutscene at tick {_world.Tick} ({flags}): player {before} -> " +
                            $"{player.Controller.Animation.ShortName}, state {player.Controller.State}, alive {player.Alive}, health {player.Health}");
            if ((flags & CutsceneFlags.Weapon) == 0 && player.Armed)
            {
                player.ForceHolster(true);
                _cinematicHolster = true;
            }
        }
        if ((flags & CutsceneFlags.Ai) == 0) _world.AllPassive = true;
        _world.InputLock.InputEnabled = false;
        InCutscene = true;
    }

    private void End()
    {
        _stopEvent ??= "end_cutscene";
        _world.InputLock.InputEnabled = true;
        _world.AllPassive = false;
        _inserts.Clear();
        SetLetterbox(false);
        InCutscene = false;
        if (_cinematicHolster)
        {
            _cinematicHolster = false;
            _world.Player?.ForceHolster(false, draw: true);
        }
    }

    private void SetLetterbox(bool on)
    {
        if (!on)
        {
            _world.Text.ClearSubtitle();
            if (LetterboxOn) _stopEvent ??= "letterbox 0";
        }
        LetterboxOn = on;
        _world.Letterbox = on;
    }

    private CutsceneFlags ParseFlags(CommandContext call)
    {
        var flags = CutsceneFlags.None;
        foreach (var arg in call.Args)
        {
            int i = Array.FindIndex(FlagNames, n => string.Equals(n, arg.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            if (arg.Type == BslType.String && i >= 0) flags |= (CutsceneFlags)(1 << i);
            else call.Warn($"unknown begin_cutscene flag {arg.Text}");
        }
        return flags;
    }

    private void FadeOut(Vector3 color, int ticks)
    {
        _fadeColor = color;
        _fadeFrom = 0;
        _fadeTo = 1;
        _fadeStart = _world.Tick;
        _fadeEnd = _world.Tick + Math.Max(0, ticks);
        _fading = true;
    }

    private void FadeIn(int ticks)
    {
        if (!_fading) return;
        _fadeFrom = _fadeTo;
        _fadeTo = 0;
        _fadeStart = _world.Tick;
        _fadeEnd = _world.Tick + Math.Max(0, ticks);
    }

    /// <summary>R-FADE: the opacity at game time <paramref name="now"/>: from → to by (elapsed / length)^1.9; the end value from the end on.</summary>
    private float FadeAlpha(int now)
    {
        if (now >= _fadeEnd || _fadeEnd <= _fadeStart) return _fadeTo;
        float w = MathF.Pow((now - _fadeStart) / (float)(_fadeEnd - _fadeStart), FadeExponent);
        return _fadeFrom * (1 - w) + _fadeTo * w;
    }

    private void StartInsert(string texture, int width, int height, int from, int to, float speed, bool mirror)
    {
        if (texture.Length == 0 || from is < 0 or > MaxInsertPosition || to is < 0 or > MaxInsertPosition || width < -1 || height < -1) return;
        if (from != to && speed <= 0) return;
        var insert = new Insert(texture, new Vector2(width, height), mirror);
        insert.Move(from, to, speed);
        _inserts.Add(insert);
    }

    private void StopInsert(string texture, int to, float speed)
    {
        var insert = _inserts.FirstOrDefault(i => string.Equals(i.Texture, texture, StringComparison.OrdinalIgnoreCase));
        if (insert is null || to is < 0 or > MaxInsertPosition) return;
        insert.Leaving = true;
        insert.Move(insert.To, to, speed);
    }

    /// <summary>The skip scope (R-SKIP-SCOPE): in a cutscene, or input off with the camera out of follow mode.</summary>
    private bool InScope() => InCutscene || !_world.InputLock.InputEnabled && _world.Camera.Mode != CameraMode.Follow;

    /// <summary>R-SKIP-RUN: why the skip stops after this tick, if it does.</summary>
    private string? SkipStop()
    {
        if (_stopEvent is not null) return _stopEvent;
        if (_world.Modal is not null) return "modal";
        if (_world.Outcome != LevelOutcome.Playing) return _world.Outcome == LevelOutcome.Won ? "win" : "lose";
        if (_world.Player is { Alive: false }) return "death";
        if (InCutscene) return null;
        if (_world.InputLock.InputEnabled) return "input";
        return _world.Camera.Mode == CameraMode.Follow ? "camera" : null;
    }

    private void StopSkip(string reason)
    {
        Skipping = false;
        SkipStoppedBy = reason;
        _world.Sound.Silent = false;
    }

    /// <summary>A position code's top-left corner for an insert of <paramref name="size"/> [L].</summary>
    internal static Vector2 Corner(int code, Vector2 size)
    {
        var c = Codes[code];
        float x = c.X * InsertMarginX + (c.Width ? InsertAreaWidth : 0);
        float y = c.Y * InsertMarginY + (c.Height ? InsertAreaHeight : 0);
        x = c.Col switch { 1 => (InsertAreaWidth - size.X) / 2, 2 => x - size.X, _ => x };
        y = c.Row switch { 1 => (InsertAreaHeight - size.Y) / 2, 2 => y - size.Y, _ => y };
        return new Vector2(x, y);
    }

    private sealed partial class Insert(string texture, Vector2 size, bool mirror)
    {
        public string Texture { get; } = texture;
        public Vector2 Position { get; private set; }
        public int Steps { get; private set; }
        public int From { get; private set; }
        public int To { get; private set; }
        public bool Leaving { get; set; }
        public bool Deleted { get; private set; }
        private Vector2 _delta;
        private float _speed;
        private bool _atEnd;

        /// <summary>From code <paramref name="from"/>'s corner towards <paramref name="to"/>'s at <paramref name="speed"/> a tick: whole steps, then a snap onto the end.</summary>
        public void Move(int from, int to, float speed)
        {
            From = from;
            To = to;
            _speed = speed;
            _atEnd = false;
            var start = Corner(from, Size);
            Position = start;
            _delta = Vector2.Zero;
            Steps = 0;
            if (from == to) return;
            var path = Corner(to, Size) - start;
            _delta = Vector2.Normalize(path) * speed;
            Steps = (int)(path.Length() / speed);
        }

        /// <summary>The drawn size: the script's 640×480 units are the virtual area's pixels (the original's integer scale is 1) [L].</summary>
        private Vector2 Size => new(Math.Max(0, size.X), Math.Max(0, size.Y));

        public void Step()
        {
            if (Steps > 0)
            {
                Steps--;
                Position += _delta;
            }
            else if (!_atEnd)
            {
                Position = Corner(To, Size);
                _atEnd = true;
                if (Leaving) Deleted = true;
            }
        }

        public PortraitInsert Snapshot() => new(Texture, size, From, To, _speed, mirror, Position, Leaving, _atEnd);
    }
}
