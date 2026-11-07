using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using TextParagraph = OniNextgen.Formats.Templates.TextParagraph;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The level's 2-D presentation over the 3-D view (milestone 5a spec §7.19, §7.28, §7.31; sound.md §5; cutscenes.md
/// §4; docs/formats/hud.md), drawn from the world after every rendered frame, bottom to top:
/// <list type="bullet">
/// <item>the enemies' awareness marks and the objective marker (<see cref="HudMarks"/>; hidden in
/// cutscenes and modal screens, switchable);</item>
/// <item>the original's two dials with the ammo number, the countdown and the H help (<see cref="HudDials"/>; hidden
/// while <see cref="Cutscene.HudHidden"/>), the use prompt (<see cref="UseAction.Prompt"/>'s message), the objective page
/// from the O key until O or Esc closes it (R-ObjectiveClose), in the pause screen's layout (R-ObjectiveLayout: its main area and
/// hint area in the skin's frames) and a reminder while a new objective waits to be read;</item>
/// <item>the message area (R-Messages: the original's rectangle between the dials, bottom-anchored, Tahoma 12, centred,
/// colour spans per R-TextMarkup; hidden while the letterbox is up or a fade runs) and the subtitles (modern: bottom
/// centre, above the messages; R-SubtitlesOn; switchable; their font × <see cref="Settings.SubtitleSize"/>, milestone 6);</item>
/// <item>the letterbox bars (<see cref="Cutscene.Letterbox"/> × <see cref="Cutscene.LetterboxHeight"/> of the height,
/// top and bottom) with a subtitle of the console area in the lower bar;</item>
/// <item>the fade (R-FADE: over the bars and the HUD, under the portraits);</item>
/// <item>the portrait inserts (R-INSERTS: top-left position and size on the 1024 × 728 virtual area, −1 = the
/// texture's size, placed by <see cref="InsertLayout"/> (R-INSERTS-FIT: aspect kept, inside the window), mirrored by
/// drawing in a horizontally flipped frame), each on the menus' dark backing in a thin frame of their style
/// (R-InsertFrame).</item>
/// </list>
/// Nothing is drawn while a skip runs (the host shows black).
/// </summary>
public sealed partial class HudLayer : CanvasLayer
{
    /// <summary>Text sizes beside the dials and in the message area are the original's at this fraction of height / 480.</summary>
    public const float TextScale = 0.75f;

    /// <summary>The message area's original point size and its line limit.</summary>
    public const int MessageSize = 12, MessageLines = 10;

    /// <summary>The colour letters of R-TextMarkup (sound.md §5.4).</summary>
    public static readonly IReadOnlyDictionary<char, Color> SpanColours = new Dictionary<char, Color>
    {
        ['r'] = new(1f, 0.25f, 0.2f), ['y'] = new(1f, 0.9f, 0.2f), ['b'] = new(0.5f, 0.75f, 1f), ['u'] = new(0.75f, 0.5f, 0.25f),
        ['g'] = new(0.5f, 1f, 0.5f), ['l'] = new(0.75f, 0.6f, 1f), ['o'] = new(1f, 0.6f, 0.15f), ['c'] = new(0.3f, 1f, 1f),
    };

    private readonly Dictionary<OniTexture, ImageTexture> _uploads = new();
    private readonly Pass _marks = new(), _dials = new(), _dialArt = new(), _canvas = new();
    private Pass[] _passes = Array.Empty<Pass>();
    private readonly HudDials _dialView = new();
    private readonly HudMarks _markView = new();
    private LevelWorld? _world;
    /// <summary>The physics space the level's bodies are in (Play's collision world's); null: the scene's.</summary>
    public Func<PhysicsDirectSpaceState3D?>? Space { get; set; }

    private HudFrame? _frame;
    private System.Numerics.Vector3? _target;
    private float _targetSetDistance;
    private ulong _pulseFromMs;
    private int _objectiveChangedAt = -1;
    private ulong? _checkpointFromMs;

    /// <summary>Subtitles, the target marker, the enemy bars, the awareness marks and the dials' size and sides.</summary>
    public Settings Settings { get; set; } = new();

    /// <summary>The weapons' HUD art (icons, Empty and Fill), uploaded once per data set.</summary>
    public Func<OniTexture?, Texture2D?> WeaponArt { get; set; } = _ => null;

    /// <summary>The head of a fighter's view (engine space), for the enemy bars.</summary>
    public Func<Fighter, Vector3?> HeadOf
    {
        get => _markView.HeadOf;
        set => _markView.HeadOf = value;
    }

    /// <summary>Show the original HUD help (H).</summary>
    public bool HelpShown
    {
        get => _dialView.HelpShown;
        set => _dialView.HelpShown = value;
    }

    /// <summary>The level's interface data (HUD art, dialogs, skin, health ramp); empty without a level.</summary>
    public InterfaceData Interface => _world?.Data.Interface ?? InterfaceData.Empty;

    /// <summary>The level text's code page (dialog titles, help labels).</summary>
    public Encoding TextEncoding => _world?.Data.Text.Encoding ?? Encoding.Latin1;

    public override void _Ready()
    {
        Layer = 5;
        _dialArt.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _marks.Paint = c => { if (_frame is { } f && MarksShown(f)) DrawMarks(c, f); };
        _dials.Paint = c => { if (_frame is { } f && DialsShown(f)) _dialView.Draw(c, f); };
        _dialArt.Paint = c => { if (_frame is { } f && DialsShown(f)) _dialView.DrawAdditive(c, f); };
        _canvas.Paint = DrawCanvas;
        _passes = new[] { _marks, _dials, _dialArt, _canvas };
        foreach (var pass in _passes)
        {
            pass.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            pass.MouseFilter = Control.MouseFilterEnum.Ignore;
            AddChild(pass);
        }
    }

    /// <summary>Draws <paramref name="world"/>'s presentation this frame (null: nothing).</summary>
    public void Sync(LevelWorld? world, float alpha)
    {
        if (!ReferenceEquals(world, _world))
        {
            Clear();
            _dialView.Reset();
            _markView.Reset();
            _target = null;
            _objectiveChangedAt = -1;
            if (world is not null) UiFonts.SetBitmapFamily(world.Data.Interface.Font, world.Data.Text.Encoding);
        }
        _world = world;
        _frame = world is null ? null : Frame(world);
        if (_frame is { } f)
        {
            TrackTarget(world!);
            _dialView.Update(f);
            _markView.UpdateAwareness(world!);
        }
        foreach (var pass in _passes) pass.QueueRedraw();
    }

    private HudFrame Frame(LevelWorld world) => new()
    {
        World = world, Player = world.Player, Camera = GetViewport().GetCamera3D(), Space = Space?.Invoke(), Size = GetViewport().GetVisibleRect().Size,
        Settings = Settings, Ui = world.Data.Interface, Upload = UploadOrArt, TargetSetDistance = _targetSetDistance,
    };

    /// <summary>The compass's d₀ (her distance when the target was set) and the marker's pulse on a new target or objective.</summary>
    private void TrackTarget(LevelWorld world)
    {
        var target = world.Text.Target;
        if (target != _target)
        {
            _target = target;
            if (target is { } t && world.Player is { } player)
            {
                _targetSetDistance = System.Numerics.Vector3.Distance(t, player.Position);
                _pulseFromMs = Time.GetTicksMsec();
            }
        }
        if (world.Text.ObjectiveChangedAt != _objectiveChangedAt)
        {
            if (_objectiveChangedAt != -1 || world.Text.ObjectiveChangedAt > 0) _pulseFromMs = Time.GetTicksMsec();
            _objectiveChangedAt = world.Text.ObjectiveChangedAt;
        }
    }

    private static bool DialsShown(HudFrame f) => Simulation.Presentation.HudVisibility.Dials(f.World.Cutscene) && f.Camera is not null;

    /// <summary>The marks: never in a cutscene (letterboxed or not), a skip or a modal screen.</summary>
    private static bool MarksShown(HudFrame f) =>
        Simulation.Presentation.HudVisibility.Marks(f.World.Cutscene, f.World.Modal is not null) && f.Camera is not null;

    private void DrawMarks(CanvasItem c, HudFrame f)
    {
        if (Settings.AwarenessIndicator) _markView.DrawAwareness(c, f);
        if (Settings.TargetMarker)
            _markView.DrawMarker(c, f, (Time.GetTicksMsec() - _pulseFromMs) / 1000.0, _dialView.TopY);
    }

    /// <summary>
    /// A retry point was saved (spec §5; <see cref="CheckpointNotice"/>): "Checkpoint saved" shows in the top-right corner for
    /// <see cref="CheckpointNotice.HoldSeconds"/>, on the wall clock, so it outlives a new world after a level start.
    /// </summary>
    public void ShowCheckpoint()
    {
        _checkpointFromMs = Time.GetTicksMsec();
        _canvas.QueueRedraw();
    }

    /// <summary>The checkpoint message is on screen (for the log and the menu runs).</summary>
    public bool CheckpointShown => _checkpointFromMs is { } from && CheckpointNotice.Shown((Time.GetTicksMsec() - from) / 1000.0);

    /// <summary>
    /// The checkpoint message, at the top right, out of the way of the dials, messages, subtitles and portraits: a dark
    /// plate with an orange edge, a ring that sweeps round in the skin's orange (its text colour) and then holds a tick (with one pulse), and
    /// the words in the HUD's bold font a third larger than the messages, outlined. It fades in and out
    /// (<see cref="CheckpointNotice.Alpha"/>). Never in a skip (the canvas draws nothing then) or a cutscene (letterbox, input off):
    /// its time runs on unseen.
    /// </summary>
    private void DrawCheckpoint(CanvasItem c, LevelWorld world, Vector2 size)
    {
        if (_checkpointFromMs is not { } from) return;
        double age = (Time.GetTicksMsec() - from) / 1000.0;
        if (!CheckpointNotice.Shown(age))
        {
            _checkpointFromMs = null;
            return;
        }
        if (world.Cutscene.InCutscene || world.Cutscene.LetterboxOn || !world.InputLock.InputEnabled) return;
        float alpha = CheckpointNotice.Alpha(age);
        var font = UiSkin.Hud.Get(16, true, TextScaleOf(size.Y));
        string label = Strings.Get(CheckpointNotice.MessageKey);
        float margin = size.Y * 0.03f, pad = font.Size * 0.45f, ring = font.Size * 1.1f, gap = font.Size * 0.5f;
        float height = Mathf.Max(ring, font.Height) + 2 * pad, width = pad + ring + gap + font.Width(label) + pad;
        var plate = new Rect2(size.X - margin - width, margin, width, height);
        c.DrawRect(plate, new Color(0, 0.01f, 0.03f, 0.55f * alpha));
        c.DrawRect(new Rect2(plate.Position, new Vector2(Mathf.Max(2, font.Size / 8f), height)), UiSkin.Text with { A = alpha });
        // The ring: a dim full circle, the orange arc sweeping round (and spinning) over it, then the tick.
        var centre = new Vector2(plate.Position.X + pad + ring / 2, plate.Position.Y + height / 2);
        float radius = ring / 2 * 0.82f * CheckpointNotice.Pulse(age), line = Mathf.Max(1.5f, ring * 0.12f);
        c.DrawArc(centre, radius, 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.22f * alpha), line, true);
        float start = -Mathf.Pi / 2 + CheckpointNotice.Spin(age) * Mathf.Tau, sweep = CheckpointNotice.Sweep(age) * Mathf.Tau;
        if (sweep > 0) c.DrawArc(centre, radius, start, start + sweep, 48, UiSkin.Text with { A = alpha }, line, true);
        if (CheckpointNotice.Ticked(age))
        {
            float r = radius * 0.55f;
            var tick = new[] { centre + new Vector2(-r * 0.9f, 0.05f * r), centre + new Vector2(-r * 0.25f, r * 0.65f), centre + new Vector2(r * 0.95f, -r * 0.6f) };
            c.DrawPolyline(tick, new Color(1, 1, 1, alpha), line, true);
        }
        var at = new Vector2(centre.X + ring / 2 + gap, plate.Position.Y + (height - font.Height) / 2 + font.Ascent);
        float outline = Mathf.Max(1, font.Size / 16f);
        c.DrawString(font.Font, at + new Vector2(outline, outline), label, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.8f * alpha));
        c.DrawString(font.Font, at, label, HorizontalAlignment.Left, -1, font.Size, new Color(1, 1, 1, 0.95f * alpha));
    }

    /// <summary>Forgets the level's uploads (a new level).</summary>
    public void Clear()
    {
        foreach (var texture in _uploads.Values) texture.Dispose();
        _uploads.Clear();
    }

    /// <summary>An uploaded texture of the level's named textures (portraits, pictures), null when the level has none of that name.</summary>
    public Texture2D? Named(string fullName) =>
        _world is not null && _world.Data.NamedTextures.TryGetValue(fullName, out var texture) ? Upload(texture) : null;

    /// <summary>An uploaded HUD texture of the interface data by exact name.</summary>
    public Texture2D? UploadArt(string name) => Interface.ArtOf(name) is { } texture ? Upload(texture) : null;

    private Texture2D? UploadOrArt(OniTexture? texture) => texture is null ? null : WeaponArt(texture) ?? Upload(texture);

    private Texture2D Upload(OniTexture texture)
    {
        if (_uploads.TryGetValue(texture, out var uploaded)) return uploaded;
        using var image = Image.CreateFromData(texture.Width, texture.Height, false, Image.Format.Rgba8, texture.Rgba);   // the texture keeps its own copy: let go of ours now, not at the garbage collector's leisure (a quit soon after a level start left them)
        image.GenerateMipmaps();
        return _uploads[texture] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The scale of HUD text: the original's pixels at <see cref="TextScale"/> × height / 480.</summary>
    public static float TextScaleOf(float height) => height / 480 * TextScale;

    /// <summary>The colour of a span (white without a colour letter).</summary>
    public static Color ColourOf(char? letter) => letter is { } c && SpanColours.TryGetValue(char.ToLowerInvariant(c), out var colour) ? colour : Colors.White;

    /// <summary>
    /// Draws coloured spans word-wrapped to <paramref name="width"/>, each line centred on <paramref name="centreX"/>,
    /// from <paramref name="top"/> down (or, with <paramref name="upward"/>, ending at it); returns the height used.
    /// </summary>
    public static float DrawSpans(CanvasItem item, IReadOnlyList<TextSpan> spans, float centreX, float top, float width, UiFont font,
        float alpha, bool upward = false) =>
        DrawLines(item, OniTextLayout.Wrap(spans, width, font, Colors.White), centreX, top, font, alpha, upward);

    /// <summary>Draws already wrapped lines as <see cref="DrawSpans"/> does; returns the height used.</summary>
    public static float DrawLines(CanvasItem item, List<List<(string Text, Color Colour, float X)>> lines, float centreX, float top, UiFont font,
        float alpha, bool upward = false)
    {
        float lineHeight = font.Height * 1.05f;
        float y = upward ? top - lines.Count * lineHeight : top;
        float outline = Mathf.Max(1, font.Size / 16f);
        foreach (var line in lines)
        {
            float lineWidth = line.Count == 0 ? 0 : line[^1].X + font.Width(line[^1].Text);
            float x = centreX - lineWidth / 2;
            foreach (var (text, colour, runX) in line)
            {
                var at = new Vector2(x + runX, y + font.Ascent);
                item.DrawString(font.Font, at + new Vector2(outline, outline), text, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.8f * alpha));
                item.DrawString(font.Font, at, text, HorizontalAlignment.Left, -1, font.Size, colour with { A = colour.A * alpha });
            }
            y += lineHeight;
        }
        return lines.Count * lineHeight;
    }


    // ---- the canvas: prompt, objective, messages, letterbox, subtitles, fade, inserts ----

    private void DrawCanvas(CanvasItem c)
    {
        if (_world is not { } world || world.Cutscene.Skipping) return;
        var size = c.GetViewportRect().Size;
        var cutscene = world.Cutscene;
        int tick = world.Tick;
        var text = UiSkin.Hud.Get(MessageSize, false, TextScaleOf(size.Y));
        if (!cutscene.HudHidden)
        {
            DrawUsePrompt(c, world, size, text);
            DrawObjective(c, world, size, tick);
        }
        float messagesTop = DrawMessages(c, world, size, tick, text, hidden: cutscene.LetterboxOn || cutscene.Fading);
        float bar = cutscene.Letterbox * Cutscene.LetterboxHeight * size.Y;
        if (bar > 0)
        {
            c.DrawRect(new Rect2(0, 0, size.X, bar), Colors.Black);
            c.DrawRect(new Rect2(0, size.Y - bar, size.X, bar), Colors.Black);
        }
        // The subtitle size (milestone 6) scales the subtitles only; messages keep the original's size.
        var subtitles = Settings.SubtitleSize == 1 ? text : UiSkin.Hud.Get(MessageSize, false, TextScaleOf(size.Y) * Settings.SubtitleSize);
        DrawSubtitle(c, world, size, tick, subtitles, bar, messagesTop);
        var fade = cutscene.Fade;
        if (fade.Alpha > 0)
            c.DrawRect(new Rect2(Vector2.Zero, size), new Color(fade.Color.X, fade.Color.Y, fade.Color.Z, Math.Clamp(fade.Alpha, 0, 1)));
        DrawInserts(c, world, size);
        DrawCheckpoint(c, world, size);
    }

    private static void DrawUsePrompt(CanvasItem c, LevelWorld world, Vector2 size, UiFont font)
    {
        var prompt = world.Use.Prompt;
        if (prompt.Kind == UseKind.None || world.Data.Text.Message(prompt.MessageKey) is not { } text) return;
        DrawSpans(c, TextMarkup.Parse(text), size.X / 2, size.Y * 0.70f, size.X * 0.6f, font, 1);
    }

    /// <summary>
    /// R-ObjectiveLayout: the O key shows the objective page in the pause screen's main area (and its hint in the hint
    /// area) until O or Esc closes it; a blinking reminder at the top left
    /// while a new objective waits to be read.
    /// </summary>
    private void DrawObjective(CanvasItem c, LevelWorld world, Vector2 size, int tick)
    {
        var text = world.Text;
        if (text.Objective is not { } number || text.Pages is not { } pages || number > pages.Pages.Count) return;
        if (!text.ObjectivePageOpen)
        {
            if (text.ObjectivePromptVisible && tick / 30 % 2 == 0)
            {
                var font = UiSkin.Hud.Get(10, true, TextScaleOf(size.Y));
                c.DrawString(font.Font, new Vector2(24 * size.Y / 768, 40 * size.Y / 768), "[O]", HorizontalAlignment.Left, -1, font.Size,
                    new Color(1f, 0.85f, 0.2f));
            }
            return;
        }
        const float alpha = 1;
        var page = pages.Pages[number - 1];
        var (k, origin) = OniTextLayout.Fit(size);
        var dialog = Interface.Dialog(Wmdd.PauseScreen);
        var full = new DialogRect(0, 0, 640, 480);
        DrawPage(c, page.Text, page.Font, dialog?.Named("main_area"), new DialogRect(175, 30, 310, 260), dialog?.Named("main_area_outline"),
            new DialogRect(165, 10, 330, 300), full, k, origin, alpha);
        if (page.Hint.Count > 0)
            DrawPage(c, page.Hint, page.Font, dialog?.Named("sub_area"), new DialogRect(175, 335, 310, 60), dialog?.Named("sub_area_outline"),
                new DialogRect(165, 315, 330, 100), full, k, origin, alpha);
    }

    private void DrawPage(CanvasItem c, IReadOnlyList<TextParagraph> paragraphs, FontInfo? pageFont, DialogItem? area, DialogRect areaRect,
        DialogItem? outline, DialogRect outlineRect, DialogRect dialog, float k, Vector2 origin, float alpha)
    {
        var frame = OniTextLayout.Place(dialog, outline?.Rect ?? outlineRect, k, origin, centred: false);
        var inner = OniTextLayout.Place(dialog, area?.Rect ?? areaRect, k, origin, centred: false);
        c.DrawRect(frame.Grow(-4 * k), new Color(0.02f, 0.03f, 0.06f, 0.85f * alpha));
        if (Interface.Part(Pspc.Outline) is { Texture: { } name } part && part.Slice() is { } slice && UploadArt(name) is { } texture)
            OniTextLayout.DrawNineSlice(c, texture, slice, frame, k, new Color(1, 1, 1, alpha));
        else
            c.DrawRect(frame, HudDials.Outline with { A = alpha }, filled: false, 2 * k);
        var lines = OniTextLayout.Layout(paragraphs, area?.Font ?? OniTextLayout.DefaultFont, pageFont, inner.Size.X, k);
        OniTextLayout.Draw(c, lines, inner.Position, alpha, inner.Position.Y, inner.End.Y);
    }

    /// <summary>The message area's screen rectangle: between the dials, bottom 2 original pixels above the window's bottom.</summary>
    private (float Left, float Right, float Bottom) MessageArea(Vector2 size)
    {
        float dial = size.Y / 480 * Settings.HudScale;
        float side = (Simulation.Presentation.HudDial.Margin * 2 + Simulation.Presentation.HudDial.Size) * dial;
        // A very narrow window: keep at least half its width for the text (it may overlap the dials).
        side = Math.Min(side, size.X / 4);
        return (side, size.X - side, size.Y - 2 * size.Y / 480);
    }

    private readonly List<(List<List<(string Text, Color Colour, float X)>> Lines, float Alpha, float Height)> _shownMessages = new();
    private readonly Dictionary<ShownText, (float Width, int Size, List<List<(string Text, Color Colour, float X)>> Lines)> _wrapped =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>A message's lines, wrapped once per message, width and font size (not every frame).</summary>
    private List<List<(string Text, Color Colour, float X)>> Wrapped(ShownText message, float width, UiFont font)
    {
        if (_wrapped.TryGetValue(message, out var cached) && cached.Width == width && cached.Size == font.Size) return cached.Lines;
        if (_wrapped.Count > 64) _wrapped.Clear();
        var lines = OniTextLayout.Wrap(message.Spans, width, font, Colors.White);
        _wrapped[message] = (width, font.Size, lines);
        return lines;
    }

    /// <summary>Draws the messages bottom-up in their area; returns the top of what was drawn (the area's bottom when nothing).</summary>
    private float DrawMessages(CanvasItem c, LevelWorld world, Vector2 size, int tick, UiFont font, bool hidden)
    {
        var (left, right, bottom) = MessageArea(size);
        float width = right - left;
        var shown = _shownMessages;
        shown.Clear();
        float lineHeight = font.Height * 1.05f;
        foreach (var message in world.Text.Messages)
        {
            float alpha = world.Text.Alpha(message, tick);
            if (alpha <= 0 || hidden || message.Area != TextArea.Message) continue;
            var lines = Wrapped(message, width, font);
            shown.Add((lines, alpha, lines.Count * lineHeight));
        }
        // At most the area's lines: the newest kept.
        float limit = MessageLines * lineHeight, total = 0;
        int first = shown.Count;
        while (first > 0 && total + shown[first - 1].Height <= limit + 0.5f) total += shown[--first].Height;
        float y = bottom - total;
        float top = bottom;
        for (int i = first; i < shown.Count; i++)
        {
            var (lines, alpha, height) = shown[i];
            DrawLines(c, lines, (left + right) / 2, y, font, alpha);
            top = Math.Min(top, y);
            y += height;
        }
        return top;
    }

    /// <summary>
    /// The subtitles (modern: bottom centre, above the message area's text): the dialogue line, and above it the
    /// <c>message</c> lines of the subtitle table, the earliest lowest.
    /// </summary>
    private void DrawSubtitle(CanvasItem c, LevelWorld world, Vector2 size, int tick, UiFont font, float bar, float messagesTop)
    {
        if (!Settings.Subtitles) return;
        float bottom = Math.Min(size.Y * 0.78f, messagesTop - font.Height * 2.6f);
        foreach (var message in world.Text.Messages)
        {
            if (message.Area == TextArea.Message) continue;
            float a = world.Text.Alpha(message, tick);
            if (a > 0) bottom -= DrawSpans(c, message.Spans, size.X / 2, bottom, size.X * 0.7f, font, a, upward: true);
        }
        if (world.Text.Subtitle is not { } subtitle) return;
        float alpha = world.Text.Alpha(subtitle, tick);
        if (alpha <= 0) return;
        if (subtitle.Area == TextArea.Console && bar > 0)
            DrawSpans(c, subtitle.Spans, size.X / 2, size.Y - bar + bar * 0.15f, size.X * 0.8f, font, alpha);
        else
            DrawSpans(c, subtitle.Spans, size.X / 2, Math.Min(size.Y * 0.86f, messagesTop - font.Height * 0.4f), size.X * 0.7f, font, alpha, upward: true);
    }

    private void DrawInserts(CanvasItem c, LevelWorld world, Vector2 size)
    {
        float scale = UiSkin.ScaleFor(size);
        foreach (var insert in world.Cutscene.Inserts)
        {
            if (Named("TXMP" + insert.Texture) is not { } texture) continue;
            var drawSize = new System.Numerics.Vector2(insert.Size.X < 0 ? texture.GetWidth() : insert.Size.X,
                insert.Size.Y < 0 ? texture.GetHeight() : insert.Size.Y);
            var (at, extent) = InsertLayout.Place(insert, drawSize, new System.Numerics.Vector2(size.X, size.Y), UiSkin.InsertFrameMargin(scale));
            var rect = new Rect2(at.X, at.Y, extent.X, extent.Y);
            UiSkin.DrawInsertBacking(c, rect, scale);
            if (!insert.Mirror) c.DrawTextureRect(texture, rect, tile: false);
            else
            {
                // Mirrored: drawn in a frame flipped about the rectangle's vertical centre line. (A negative rectangle
                // width flips the texture but draws it one width further right: half off the window at the right edge.)
                c.DrawSetTransform(new Vector2(rect.Position.X + rect.Size.X, rect.Position.Y), 0, new Vector2(-1, 1));
                c.DrawTextureRect(texture, new Rect2(Vector2.Zero, rect.Size), tile: false);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            UiSkin.DrawInsertFrame(c, rect, scale);
        }
    }

    /// <summary>One drawing pass of the layer (each is its own canvas item, so one can blend additively).</summary>
    private sealed partial class Pass : Control
    {
        public Action<CanvasItem>? Paint { get; set; }

        public override void _Draw() => Paint?.Invoke(this);
    }
}
