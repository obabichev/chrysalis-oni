using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Menus;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using TextParagraph = OniNextgen.Formats.Templates.TextParagraph;

namespace OniNextgen.Game;

/// <summary>
/// The text console (R-TextConsole, sound.md §5.5; R-TextConsoleLayout, hud.md §3.2): a modal paged reader laid out as
/// the original's <c>WMDDdialog_text_console</c> on a virtual 640 × 480 canvas scaled uniformly into the window — the
/// 460 × 410 dialog in the UI skin's <c>ps_oniUI_outline</c> frame over a dark backdrop, the page's picture (or the
/// nearest earlier page's) centred at the top of the text area at its own size, 10 pixels, then the paragraphs in the
/// area's font (Tahoma 7 bold orange) with the page's and each paragraph's font fields over it, and one button at its
/// place: Next (the dialog's own title, from the data) or Close on the last page. A page longer than the area scrolls
/// (the wheel, Up/Down; the original clipped it). Enter, Space or → turn the page (and close on the last), ← goes back,
/// Esc closes. The world stands still while it is open; <c>closed</c> lets the script go on.
/// </summary>
public sealed partial class TextConsoleScreen : Control
{
    /// <summary>The dialog's item ids: the text area, Next and Close.</summary>
    public const int TextId = 110, NextId = 102, CloseId = 2;

    /// <summary>The layout when the data has no dialog (the values of both sets).</summary>
    private static readonly DialogRect DefaultDialog = new(0, 0, 460, 410), DefaultText = new(20, 30, 420, 315),
        DefaultButton = new(310, 355, 130, 40);

    private TextConsole _console = null!;
    private Action? _closed;
    private int _page;
    private float _scroll;
    private bool _hover;
    private List<TextLine> _lines = new();
    private Texture2D? _picture;
    private bool _pictureStretched;

    /// <summary>The HUD layer: the interface data, the level's named textures and the text encoding.</summary>
    public HudLayer Hud { get; set; } = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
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
    }

    private DialogLayout? Dialog => Hud.Interface.Dialog(Wmdd.TextConsole);
    private DialogRect DialogRect => Dialog?.Rect ?? DefaultDialog;
    private DialogItem? TextItem => Dialog?.Item(TextId);
    private bool LastPage => _page + 1 >= _console.Pages.Count;
    private DialogItem? ButtonItem => Dialog?.Item(LastPage ? CloseId : NextId);

    private (float Scale, Vector2 Origin) Fit => OniTextLayout.Fit(GetViewportRect().Size);

    private Rect2 Screen(DialogRect item)
    {
        var (k, origin) = Fit;
        return OniTextLayout.Place(DialogRect, item, k, origin);
    }

    private Rect2 TextArea => Screen(TextItem?.Rect ?? DefaultText);
    private Rect2 ButtonRect => Screen(ButtonItem?.Rect ?? DefaultButton);

    public override void _Notification(int what)
    {
        if (what == NotificationResized && Visible && _console is not null) ShowPage();
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion motion:
                bool hover = ButtonRect.HasPoint(motion.Position);
                if (hover != _hover)
                {
                    _hover = hover;
                    QueueRedraw();
                }
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click when ButtonRect.HasPoint(click.Position):
                Next();
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Scroll(-1);
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Scroll(1);
                AcceptEvent();
                break;
        }
    }

    public override void _Input(InputEvent e)
    {
        if (Visible && e is InputEventJoypadButton or InputEventJoypadMotion) PadInput(e);
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        switch (key.Keycode)
        {
            case Key.Escape when !key.Echo:
                Close();
                break;
            case Key.Enter or Key.KpEnter or Key.Space or Key.Right when !key.Echo:
                Next();
                break;
            case Key.Left when !key.Echo && _page > 0:
                _page--;
                ShowPage();
                break;
            case Key.Up:
                Scroll(-1);
                break;
            case Key.Down:
                Scroll(1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The pad (milestone 6 Task 9): A or the D-pad right turns the page, the D-pad left back, B closes, up and down scroll (the menu inputs).</summary>
    private void PadInput(InputEvent e)
    {
        switch (Menus.MenuInput.Read(e))
        {
            case Menus.MenuCommand.Back:
                Close();
                break;
            case Menus.MenuCommand.Accept or Menus.MenuCommand.Right:
                Next();
                break;
            case Menus.MenuCommand.Left when _page > 0:
                _page--;
                ShowPage();
                break;
            case Menus.MenuCommand.Up:
                Scroll(-1);
                break;
            case Menus.MenuCommand.Down:
                Scroll(1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void Scroll(int lines)
    {
        float max = Mathf.Max(0, ContentHeight - TextArea.Size.Y);
        _scroll = Mathf.Clamp(_scroll + lines * Mathf.Max(8, TextArea.Size.Y / 12), 0, max);
        QueueRedraw();
    }

    private void Next()
    {
        if (LastPage)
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

    private float _pictureHeight;
    private float ContentHeight => (_lines.Count == 0 ? 0 : OniTextLayout.Height(_lines)) + _pictureHeight;

    private void ShowPage()
    {
        _scroll = 0;
        _lines = new List<TextLine>();
        _picture = null;
        _pictureHeight = 0;
        if (_console.Pages.Count > 0)
        {
            var (k, _) = Fit;
            var page = _console.Pages[_page];
            var area = TextArea;
            // A page without a picture keeps the nearest earlier page's (sound.md §5.5; the reader already carries it over).
            string? name = null;
            for (int p = _page; p >= 0 && name is null; p--) name = _console.Pages[p].Picture;
            if (name is not null)
            {
                _picture = Hud.Named("TXMP" + name);
                _pictureStretched = _picture is null;
                _picture ??= Hud.Named("PSpc" + name);
                if (_picture is not null)
                {
                    float height = _picture.GetHeight() * k;
                    if (!_pictureStretched && _picture.GetWidth() * k > area.Size.X) height *= area.Size.X / (_picture.GetWidth() * k);
                    _pictureHeight = height + 10 * k;
                }
            }
            var paragraphs = new List<TextParagraph>(page.Text);
            paragraphs.AddRange(page.Hint);
            _lines = OniTextLayout.Layout(paragraphs, TextItem?.Font ?? OniTextLayout.DefaultFont, page.Font, area.Size.X, k, _pictureHeight);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_console is null) return;
        var (k, _) = Fit;
        DrawRect(new Rect2(Vector2.Zero, GetViewportRect().Size), new Color(0, 0, 0, 0.6f));
        var dialog = Screen(new DialogRect(0, 0, DialogRect.Width, DialogRect.Height));
        var ui = Hud.Interface;
        // The frame: the skin's outline nine-slice over a dark fill (a plain frame without the skin).
        DrawRect(dialog.Grow(-6 * k), new Color(0.02f, 0.03f, 0.06f, 0.92f));
        if (ui.Part(Pspc.Outline) is { Texture: { } outlineTexture } outline && outline.Slice() is { } slice
            && Hud.UploadArt(outlineTexture) is { } frame)
            OniTextLayout.DrawNineSlice(this, frame, slice, dialog, k, Colors.White);
        else
            DrawRect(dialog, HudDials.Outline, filled: false, 2 * k);

        // The text area: the picture at the top, the paragraphs under it, scrolled and clipped.
        var area = TextArea;
        var origin = area.Position - new Vector2(0, _scroll);
        if (_picture is not null)
        {
            float width = _pictureStretched ? area.Size.X : Mathf.Min(area.Size.X, _picture.GetWidth() * k);
            float height = _pictureHeight - 10 * k;
            var rect = new Rect2(area.Position.X + (area.Size.X - width) / 2, origin.Y, width, height);
            if (rect.End.Y > area.Position.Y && rect.Position.Y < area.End.Y)
            {
                var visible = rect.Intersection(area);
                var src = new Rect2((visible.Position - rect.Position) / rect.Size * _picture.GetSize(), visible.Size / rect.Size * _picture.GetSize());
                DrawTextureRectRegion(_picture, visible, src);
            }
        }
        OniTextLayout.Draw(this, _lines, origin, 1, area.Position.Y, area.End.Y);
        if (ContentHeight > area.Size.Y + 1)
        {
            // A thin scroll bar at the area's right edge.
            float fraction = area.Size.Y / ContentHeight;
            float top = _scroll / ContentHeight * area.Size.Y;
            DrawRect(new Rect2(area.End.X + 4 * k, area.Position.Y + top, 2 * k, area.Size.Y * fraction), HudDials.Outline);
        }

        // The button: Next, or Close on the last page.
        var button = ButtonRect;
        var part = ui.Part(_hover ? Pspc.ButtonOn : Pspc.ButtonOff);
        if (part is { Texture: { } buttonTexture } && part.Slice() is { } buttonSlice && Hud.UploadArt(buttonTexture) is { } skin)
            OniTextLayout.DrawNineSlice(this, skin, buttonSlice, button, k, Colors.White);
        else
            DrawRect(button, _hover ? new Color(0.3f, 0.35f, 0.7f, 0.9f) : new Color(0.15f, 0.18f, 0.4f, 0.9f));
        var item = ButtonItem;
        string title = item?.TitleText(Hud.TextEncoding) ?? (LastPage ? "Close" : "Next");
        var info = item?.Font ?? OniTextLayout.DefaultFont with { Size = 10 };
        var font = UiSkin.Hud.Get(info.Size, info.Style == 1, k);
        var colour = HudDials.Argb(info.Shade);
        var at = new Vector2(button.Position.X + (button.Size.X - font.Width(title)) / 2, button.Position.Y + (button.Size.Y + font.Ascent) / 2 - 1);
        DrawString(font.Font, at + Vector2.One, title, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.7f));
        DrawString(font.Font, at, title, HorizontalAlignment.Left, -1, font.Size, colour);

        // The page count (modern), small at the bottom left.
        if (_console.Pages.Count > 1)
        {
            var small = UiSkin.Hud.Get(7, false, k);
            string count = $"{_page + 1} / {_console.Pages.Count}";
            DrawString(small.Font, new Vector2(area.Position.X, button.Position.Y + (button.Size.Y + small.Ascent) / 2), count,
                HorizontalAlignment.Left, -1, small.Size, new Color(0.6f, 0.6f, 0.7f));
        }
    }
}
