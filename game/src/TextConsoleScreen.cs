using System;
using System.Text;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using TextParagraph = OniNextgen.Formats.Templates.TextParagraph;

namespace OniNextgen.Game;

/// <summary>
/// The text console (R-TextConsole, sound.md §5.5): a modal paged reader over the console's pages — the page's picture
/// (or the nearest earlier page's), its paragraphs (a heading's colour and size as stored, colour spans by
/// R-TextMarkup) and its hint — with Next and Close. Enter, Space or → turn the page (and close on the last); Esc closes.
/// The world stands still while it is open; <c>closed</c> lets the script go on.
/// </summary>
public sealed partial class TextConsoleScreen : Control
{
    private TextConsole _console = null!;
    private Action? _closed;
    private Func<string, Texture2D?> _pictures = _ => null;
    private int _page;
    private readonly TextureRect _picture = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        CustomMinimumSize = new Vector2(0, 160),
    };
    private readonly RichTextLabel _text = new() { BbcodeEnabled = true, FitContent = false, ScrollActive = true, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly RichTextLabel _hint = new() { BbcodeEnabled = true, FitContent = true };
    private readonly Button _next = new() { Text = "Next" }, _close = new() { Text = "Close" };
    private readonly Label _pageLabel = new();

    /// <summary>Where the pictures come from (the level's named textures: <c>TXMP</c> or <c>PSpc</c> + the picture's name).</summary>
    public void SetPictures(Func<string, Texture2D?> pictures) => _pictures = pictures;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.85f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        var margin = new MarginContainer { AnchorLeft = 0.15f, AnchorRight = 0.85f, AnchorTop = 0.08f, AnchorBottom = 0.92f };
        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        margin.AddChild(column);
        column.AddChild(_picture);
        column.AddChild(_text);
        column.AddChild(_hint);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddChild(_pageLabel);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        buttons.AddChild(_next);
        buttons.AddChild(_close);
        column.AddChild(buttons);
        foreach (var label in new[] { _text, _hint })
        {
            label.AddThemeFontOverride("normal_font", UiFonts.Default);
            label.AddThemeFontOverride("bold_font", UiFonts.Bold);
        }
        _next.Pressed += Next;
        _close.Pressed += Close;
        Hide();
    }

    /// <summary>Shows the console from its first page; <paramref name="closed"/> runs when it closes.</summary>
    public void Open(TextConsole console, Action closed)
    {
        _console = console;
        _closed = closed;
        _page = 0;
        Show();
        ShowPage();
        _next.GrabFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Enter or Key.KpEnter or Key.Space or Key.Right:
                Next();
                break;
            case Key.Left when _page > 0:
                _page--;
                ShowPage();
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void Next()
    {
        if (_page + 1 >= _console.Pages.Count)
        {
            Close();
            return;
        }
        _page++;
        ShowPage();
    }

    private void Close()
    {
        if (!Visible) return;
        Hide();
        var closed = _closed;
        _closed = null;
        closed?.Invoke();
    }

    private void ShowPage()
    {
        int height = (int)GetViewportRect().Size.Y;
        if (_console.Pages.Count == 0)
        {
            _text.Text = "";
            _hint.Text = "";
            _picture.Texture = null;
            return;
        }
        var page = _console.Pages[_page];
        var picture = page.Picture is { } name ? _pictures("TXMP" + name) ?? _pictures("PSpc" + name) : null;
        _picture.Texture = picture;
        _picture.Visible = picture is not null;
        _text.Text = Bbcode(page.Text, height);
        _hint.Text = Bbcode(page.Hint, height);
        _pageLabel.Text = $"{_page + 1} / {_console.Pages.Count}";
        _next.Visible = _page + 1 < _console.Pages.Count;
    }

    /// <summary>Paragraphs as BBCode: each in its stored colour (ARGB; 0 = white) and size (0 = the body size), headings (style 1) bold.</summary>
    public static string Bbcode(System.Collections.Generic.IReadOnlyList<TextParagraph> paragraphs, int windowHeight)
    {
        var b = new StringBuilder();
        foreach (var p in paragraphs)
        {
            int size = HudLayer.Scaled(windowHeight, p.Size >= 7 ? 30 : HudLayer.TextSize);
            var colour = p.Colour == 0 ? Colors.White : new Color(((p.Colour >> 16) & 0xFF) / 255f, ((p.Colour >> 8) & 0xFF) / 255f, (p.Colour & 0xFF) / 255f);
            b.Append($"[font_size={size}][color=#{colour.ToHtml(false)}]");
            if (p.Style == 1) b.Append("[b]");
            foreach (var span in TextMarkup.Parse(p.Text))
            {
                string text = span.Text.Replace("[", "[lb]");
                if (span.Colour is { } c) b.Append($"[color=#{HudLayer.ColourOf(c).ToHtml(false)}]{text}[/color]");
                else b.Append(text);
            }
            if (p.Style == 1) b.Append("[/b]");
            b.Append("[/color][/font_size]\n");
        }
        return b.ToString();
    }
}
