using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The level's 2-D presentation over the 3-D view (milestone 5a spec §7.19, §7.28, §7.31; sound.md §5; cutscenes.md
/// §4), drawn from the world after every rendered frame, bottom to top:
/// <list type="bullet">
/// <item>the HUD (hidden while <see cref="Cutscene.HudHidden"/>): Konoko's health and hypos on the left (switched by
/// <c>ui_show_element left</c>, flashing with <c>ui_flash_element health</c>/<c>hypo</c>), the countdown at the top right
/// (mm:ss; a blinking 00:00 after it ran out), the compass arrow at the top centre pointing at the objective target with
/// a marker on it where it is in view (unless closer than its distance; switchable in the settings), the use prompt
/// (<see cref="UseAction.Prompt"/>'s message), the objective page for <see cref="ObjectiveSeconds"/> after the O key
/// (its text and hint) and a reminder while a new objective waits to be read;</item>
/// <item>the message area (R-Message, colour spans, R-TextMarkup; hidden while the letterbox is up or a fade runs) and
/// the subtitle above the HUD (R-SubtitlesOn; switchable);</item>
/// <item>the letterbox bars (<see cref="Cutscene.Letterbox"/> × <see cref="Cutscene.LetterboxHeight"/> of the height,
/// top and bottom) with a subtitle of the console area in the lower bar;</item>
/// <item>the fade (R-FADE: over the bars and the HUD, under the portraits);</item>
/// <item>the portrait inserts (R-INSERTS: top-left position and size on the 1024 × 728 virtual area, −1 = the
/// texture's size, placed by <see cref="InsertLayout"/> (R-INSERTS-FIT: aspect kept, inside the window), mirrored by
/// drawing in a horizontally flipped frame).</item>
/// </list>
/// Nothing is drawn while a skip runs (the host shows black).
/// </summary>
public sealed partial class HudLayer : CanvasLayer
{
    /// <summary>How long the objective shows after the O key, in seconds of world ticks.</summary>
    public const int ObjectiveSeconds = 6;

    /// <summary>The text size at a window 768 pixels high (scaled with the height).</summary>
    public const int TextSize = 22;

    /// <summary>The colour letters of R-TextMarkup (sound.md §5.4).</summary>
    public static readonly IReadOnlyDictionary<char, Color> SpanColours = new Dictionary<char, Color>
    {
        ['r'] = new(1f, 0.25f, 0.2f), ['y'] = new(1f, 0.9f, 0.2f), ['b'] = new(0.5f, 0.75f, 1f), ['u'] = new(0.75f, 0.5f, 0.25f),
        ['g'] = new(0.5f, 1f, 0.5f), ['l'] = new(0.75f, 0.6f, 1f), ['o'] = new(1f, 0.6f, 0.15f), ['c'] = new(0.3f, 1f, 1f),
    };

    private readonly Dictionary<OniTexture, ImageTexture> _uploads = new();
    private readonly Canvas _canvas = new();
    private LevelWorld? _world;

    /// <summary>Subtitles and the target marker switches.</summary>
    public Settings Settings { get; set; } = new();

    public override void _Ready()
    {
        Layer = 5;
        _canvas.Hud = this;
        _canvas.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _canvas.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_canvas);
    }

    /// <summary>Draws <paramref name="world"/>'s presentation this frame (null: nothing).</summary>
    public void Sync(LevelWorld? world, float alpha)
    {
        if (!ReferenceEquals(world, _world)) Clear();
        _world = world;
        _canvas.QueueRedraw();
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

    private Texture2D Upload(OniTexture texture)
    {
        if (_uploads.TryGetValue(texture, out var uploaded)) return uploaded;
        var image = Image.CreateFromData(texture.Width, texture.Height, false, Image.Format.Rgba8, texture.Rgba);
        return _uploads[texture] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The font size scaled to the window height.</summary>
    public static int Scaled(float height, int size) => Math.Max(8, (int)MathF.Round(size * height / 768));

    /// <summary>The colour of a span (white without a colour letter).</summary>
    public static Color ColourOf(char? letter) => letter is { } c && SpanColours.TryGetValue(char.ToLowerInvariant(c), out var colour) ? colour : Colors.White;

    /// <summary>
    /// Draws coloured spans word-wrapped to <paramref name="width"/>, each line centred on <paramref name="centreX"/>,
    /// from <paramref name="top"/> down (or, with <paramref name="upward"/>, ending at it); returns the height used.
    /// </summary>
    public static float DrawSpans(CanvasItem item, IReadOnlyList<TextSpan> spans, float centreX, float top, float width, int size,
        float alpha, bool upward = false, Font? font = null)
    {
        font ??= UiFonts.Default;
        var lines = Wrap(spans, width, size, font);
        float lineHeight = font.GetHeight(size) * 1.1f;
        float y = upward ? top - lines.Count * lineHeight : top;
        foreach (var line in lines)
        {
            float lineWidth = line.Sum(r => font.GetStringSize(r.Text, HorizontalAlignment.Left, -1, size).X);
            float x = centreX - lineWidth / 2;
            foreach (var (text, colour) in line)
            {
                var at = new Vector2(x, y + font.GetAscent(size));
                item.DrawString(font, at + new Vector2(1.5f, 1.5f), text, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.8f * alpha));
                item.DrawString(font, at, text, HorizontalAlignment.Left, -1, size, colour with { A = colour.A * alpha });
                x += font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            }
            y += lineHeight;
        }
        return lines.Count * lineHeight;
    }

    /// <summary>Spans broken into lines of coloured runs no wider than <paramref name="width"/> (at spaces; a newline breaks).</summary>
    public static List<List<(string Text, Color Colour)>> Wrap(IReadOnlyList<TextSpan> spans, float width, int size, Font font)
    {
        var lines = new List<List<(string, Color)>> { new() };
        float x = 0;
        foreach (var span in spans)
        {
            var colour = ColourOf(span.Colour);
            var parts = span.Text.Replace("\r", "").Split('\n');
            for (int p = 0; p < parts.Length; p++)
            {
                if (p > 0)
                {
                    lines.Add(new List<(string, Color)>());
                    x = 0;
                }
                foreach (string word in SplitKeepingSpaces(parts[p]))
                {
                    float w = font.GetStringSize(word, HorizontalAlignment.Left, -1, size).X;
                    if (x > 0 && x + w > width && word.Trim().Length > 0)
                    {
                        lines.Add(new List<(string, Color)>());
                        x = 0;
                        if (word.Trim().Length == 0) continue;
                    }
                    if (x == 0 && word.Trim().Length == 0) continue;
                    lines[^1].Add((word, colour));
                    x += w;
                }
            }
        }
        return lines.Where(l => l.Count > 0).ToList();
    }

    private static IEnumerable<string> SplitKeepingSpaces(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
            if (text[i] == ' ')
            {
                if (i > start) yield return text[start..i];
                yield return " ";
                start = i + 1;
            }
        if (start < text.Length) yield return text[start..];
    }

    /// <summary>The control the layer draws on.</summary>
    private sealed partial class Canvas : Control
    {
        public HudLayer Hud { get; set; } = null!;

        public override void _Draw()
        {
            if (Hud._world is not { } world || world.Cutscene.Skipping) return;
            var size = GetViewportRect().Size;
            var cutscene = world.Cutscene;
            int tick = world.Tick;
            int textSize = Scaled(size.Y, TextSize);
            if (!cutscene.HudHidden)
            {
                DrawHealth(world, size, tick);
                DrawTimer(world, size, tick, textSize);
                DrawTarget(world, size);
                DrawUsePrompt(world, size, textSize);
                DrawObjective(world, size, tick, textSize);
            }
            DrawMessages(world, size, tick, textSize, hidden: cutscene.LetterboxOn || cutscene.Fading);
            float bar = cutscene.Letterbox * Cutscene.LetterboxHeight * size.Y;
            if (bar > 0)
            {
                DrawRect(new Rect2(0, 0, size.X, bar), Colors.Black);
                DrawRect(new Rect2(0, size.Y - bar, size.X, bar), Colors.Black);
            }
            DrawSubtitle(world, size, tick, textSize, bar);
            var fade = cutscene.Fade;
            if (fade.Alpha > 0)
                DrawRect(new Rect2(Vector2.Zero, size), new Color(fade.Color.X, fade.Color.Y, fade.Color.Z, Math.Clamp(fade.Alpha, 0, 1)));
            DrawInserts(world, size);
        }

        private void DrawHealth(LevelWorld world, Vector2 size, int tick)
        {
            if (world.Player is not { } player || !world.Text.UiShown.GetValueOrDefault("left", true)) return;
            bool Blink(string element) => world.Text.UiFlashing.GetValueOrDefault(element) && tick / 15 % 2 == 0;
            float scale = size.Y / 768;
            var frame = new Rect2(24 * scale, size.Y - 48 * scale, 200 * scale, 16 * scale);
            float fraction = Math.Clamp(player.Health / (float)Math.Max(1, player.MaxHealth), 0, 2);
            DrawRect(frame, new Color(0, 0, 0, 0.5f));
            var fill = fraction > 1 ? new Color(0.4f, 0.8f, 1f) : fraction > 0.25f ? new Color(0.3f, 0.9f, 0.4f) : new Color(1f, 0.3f, 0.2f);
            if (!Blink("health")) DrawRect(new Rect2(frame.Position, new Vector2(frame.Size.X * Math.Min(1, fraction), frame.Size.Y)), fill);
            DrawRect(frame, new Color(1, 1, 1, 0.6f), filled: false);
            if (!Blink("hypo"))
                DrawString(UiFonts.Default, new Vector2(frame.Position.X, frame.Position.Y - 6 * scale), $"{player.Health} · hypo {player.Inventory.Hypos}",
                    HorizontalAlignment.Left, -1, Scaled(size.Y, 16), Colors.White);
        }

        private void DrawTimer(LevelWorld world, Vector2 size, int tick, int textSize)
        {
            if (world.Flow.TimerTicksLeft is not { } left || left == 0 && tick / 20 % 2 == 1) return;
            int seconds = (left + 59) / 60;
            string text = $"{seconds / 60:00}:{seconds % 60:00}";
            var colour = left <= LevelFlow.CriticalTimerTicks ? new Color(1f, 0.3f, 0.2f) : Colors.White;
            int big = textSize * 2;
            float width = UiFonts.Bold.GetStringSize(text, HorizontalAlignment.Left, -1, big).X;
            DrawString(UiFonts.Bold, new Vector2(size.X - width - 32 * size.Y / 768, 24 * size.Y / 768 + UiFonts.Bold.GetAscent(big)), text,
                HorizontalAlignment.Left, -1, big, colour);
        }

        private void DrawTarget(LevelWorld world, Vector2 size)
        {
            if (!Hud.Settings.TargetMarker || world.Text.Target is not { } target || world.Player is not { } player) return;
            if (System.Numerics.Vector3.Distance(target, player.Position) < world.Text.TargetMinDistance) return;
            if (GetViewport().GetCamera3D() is not { } camera) return;
            var engine = OniSpace.ToEngine(target);
            var point = new Vector3(engine.X, engine.Y, engine.Z);
            var to = point - camera.GlobalPosition;
            var forward = -camera.GlobalBasis.Z;
            // The compass: the target's direction on the ground relative to where the camera looks.
            float angle = Mathf.Atan2(to.X, to.Z) - Mathf.Atan2(forward.X, forward.Z);
            var centre = new Vector2(size.X / 2, 40 * size.Y / 768);
            float r = 18 * size.Y / 768;
            var dir = new Vector2(-Mathf.Sin(angle), -Mathf.Cos(angle));
            var side = new Vector2(-dir.Y, dir.X);
            var colour = new Color(1f, 0.85f, 0.2f, world.Text.ObjectivePromptVisible ? 1 : 0.8f);
            DrawColoredPolygon(new[] { centre + dir * r, centre - dir * r * 0.6f + side * r * 0.6f, centre - dir * r * 0.3f,
                centre - dir * r * 0.6f - side * r * 0.6f }, colour);
            if (camera.IsPositionBehind(point)) return;
            var screen = camera.UnprojectPosition(point);
            if (screen.X < 0 || screen.Y < 0 || screen.X > size.X || screen.Y > size.Y) return;
            float m = 8 * size.Y / 768;
            DrawPolyline(new[] { screen + new Vector2(0, -m), screen + new Vector2(m, 0), screen + new Vector2(0, m), screen + new Vector2(-m, 0),
                screen + new Vector2(0, -m) }, colour, 2);
        }

        private void DrawUsePrompt(LevelWorld world, Vector2 size, int textSize)
        {
            var prompt = world.Use.Prompt;
            if (prompt.Kind == UseKind.None || world.Data.Text.Message(prompt.MessageKey) is not { } text) return;
            DrawSpans(this, TextMarkup.Parse(text), size.X / 2, size.Y * 0.70f, size.X * 0.6f, textSize, 1);
        }

        private void DrawObjective(LevelWorld world, Vector2 size, int tick, int textSize)
        {
            var text = world.Text;
            if (text.Objective is not { } page || text.Pages is not { } pages || page > pages.Pages.Count) return;
            bool shown = text.ObjectiveShownAt >= 0 && tick - text.ObjectiveShownAt < ObjectiveSeconds * 60;
            if (!shown)
            {
                if (text.ObjectivePromptVisible && tick / 30 % 2 == 0)
                    DrawString(UiFonts.Bold, new Vector2(24 * size.Y / 768, 40 * size.Y / 768), "[O]", HorizontalAlignment.Left, -1, textSize,
                        new Color(1f, 0.85f, 0.2f));
                return;
            }
            var p = pages.Pages[page - 1];
            float width = size.X * 0.5f, x = size.X / 2, y = size.Y * 0.2f;
            var panel = new Rect2(x - width / 2 - 16, y - 16, width + 32, size.Y * 0.45f);
            DrawRect(panel, new Color(0, 0, 0, 0.6f));
            foreach (var paragraph in p.Text)
                y += DrawSpans(this, TextMarkup.Parse(paragraph.Text), x, y, width, textSize, 1) + textSize * 0.4f;
            foreach (var paragraph in p.Hint)
                y += DrawSpans(this, TextMarkup.Parse(paragraph.Text), x, y, width, (int)(textSize * 0.85f), 0.8f);
        }

        private void DrawMessages(LevelWorld world, Vector2 size, int tick, int textSize, bool hidden)
        {
            float y = size.Y * 0.16f, bottom = size.Y * 0.78f;
            foreach (var message in world.Text.Messages)
            {
                float alpha = world.Text.Alpha(message, tick);
                if (alpha <= 0) continue;
                if (message.Area == TextArea.Message)
                {
                    if (hidden) continue;
                    y += DrawSpans(this, message.Spans, size.X / 2, y, size.X * 0.7f, textSize, alpha) + textSize * 0.3f;
                }
                else if (Hud.Settings.Subtitles)
                {
                    bottom -= DrawSpans(this, message.Spans, size.X / 2, bottom, size.X * 0.7f, textSize, alpha, upward: true);
                }
            }
        }

        private void DrawSubtitle(LevelWorld world, Vector2 size, int tick, int textSize, float bar)
        {
            if (!Hud.Settings.Subtitles || world.Text.Subtitle is not { } subtitle) return;
            float alpha = world.Text.Alpha(subtitle, tick);
            if (alpha <= 0) return;
            if (subtitle.Area == TextArea.Console && bar > 0)
                DrawSpans(this, subtitle.Spans, size.X / 2, size.Y - bar + bar * 0.15f, size.X * 0.8f, textSize, alpha);
            else
                DrawSpans(this, subtitle.Spans, size.X / 2, size.Y * 0.86f, size.X * 0.7f, textSize, alpha, upward: true);
        }

        private void DrawInserts(LevelWorld world, Vector2 size)
        {
            foreach (var insert in world.Cutscene.Inserts)
            {
                if (Hud.Named("TXMP" + insert.Texture) is not { } texture) continue;
                var drawSize = new System.Numerics.Vector2(insert.Size.X < 0 ? texture.GetWidth() : insert.Size.X,
                    insert.Size.Y < 0 ? texture.GetHeight() : insert.Size.Y);
                var (at, extent) = InsertLayout.Place(insert, drawSize, new System.Numerics.Vector2(size.X, size.Y));
                var rect = new Rect2(at.X, at.Y, extent.X, extent.Y);
                if (!insert.Mirror)
                {
                    DrawTextureRect(texture, rect, tile: false);
                    continue;
                }
                // Mirrored: drawn in a frame flipped about the rectangle's vertical centre line. (A negative rectangle
                // width flips the texture but draws it one width further right: half off the window at the right edge.)
                DrawSetTransform(new Vector2(rect.Position.X + rect.Size.X, rect.Position.Y), 0, new Vector2(-1, 1));
                DrawTextureRect(texture, new Rect2(Vector2.Zero, rect.Size), tile: false);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }
    }
}
