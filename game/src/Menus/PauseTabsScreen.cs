using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;
using TextParagraph = OniNextgen.Formats.Templates.TextParagraph;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The pause screen's pages (demo D7; hud.md §3.4): five tabs over the frozen, dimmed game. Items lists what she carries
/// and Weapons her gun; Diary lists the level's current objective and the story pages so far; Moves lists what she can do
/// with the keys of the player's bindings (hud.md §3.5; F1 opens the screen alone on this tab); a row's page (the data's own
/// picture and text, read at runtime from <see cref="PauseBook"/>) shows at the right, Help the current key bindings. Tabs:
/// a click on a header, Tab, Shift+Tab, LB, RB. Rows: Up/Down and the mouse; Left/Right or the wheel scroll a long page.
/// The menu's own art and our own strings frame it; nothing from the data is stored.
/// </summary>
public sealed partial class PauseTabsScreen : MenuScreen
{
    /// <summary>The tabs, in order: Items, Weapons, Diary, Moves, Help.</summary>
    public const int ItemsTab = 0, WeaponsTab = 1, DiaryTab = 2, MovesTab = 3, HelpTab = 4;

    /// <summary>The tabs' page names for <see cref="MenuPage.Tabs"/>.</summary>
    public static readonly string[] TabNames = { "items", "weapons", "diary", "moves", "help" };

    private static readonly string[] TabKeys = { "pause.items", "pause.weapons", "pause.diary", "pause.moves", "pause.help" };
    private static readonly Rect2 PanelRect = new(100, 30, 1080, 660), PageRect = new(470, 112, 680, 460);
    private static readonly Rect2 ListRect = new(130, 112, 320, 460), MovesListRect = new(130, 112, 600, 460), MovesPageRect = new(760, 112, 390, 460);
    private const float TabTop = 50, TabHeight = 44, ListTop = 112, ListWidth = 320, RowHeight = 46, ScrollStep = 40, MaxPictureHeight = 170;
    private const int VisibleRows = 10, MovesVisibleRows = 13, ListRowsFirst = 0, TitleLength = 28, WeaponTitleLength = 18;
    private const float MovesTextShare = 0.52f;

    // The list's key line on a move's page: the data's blue heading colour, size 7 bold, overriding style, shade and size.
    private const uint MoveKeysShade = 0xFF74D0FF;
    private const int MoveKeysFlags = 14;

    private readonly PauseBook _book;
    private readonly LevelWorld? _world;
    private readonly InputBindings _bindings;
    private readonly bool _padInUse;
    private readonly MenuList _list;
    private readonly Dictionary<OniTexture, ImageTexture> _uploads = new();
    private readonly List<PauseBookPage?> _pages = new();
    private readonly List<string?> _bodies = new();
    private int _tab;
    private string? _shownFocus;
    private PauseBookPage? _page;
    private string? _body;
    private List<TextLine> _lines = new();
    private float _textTop, _scroll, _layoutScale;

    public PauseTabsScreen(int tab, PauseBook book, LevelWorld? world, InputBindings bindings, bool padInUse = false, bool openedByInfoKey = false)
    {
        _padInUse = padInUse;
        OpenedByInfoKey = openedByInfoKey;
        _tab = tab;
        _book = book;
        _world = world;
        _bindings = bindings;
        _list = Add(new MenuList("row", ListRowsFirst, VisibleRows) { RowsAdjustable = true },
            new Rect2(130, ListTop, ListWidth, VisibleRows * RowHeight));
        Add(new MenuButton("back", "help.back", 100), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 60, 300, 44))
            .Pressed += () => Canvas?.Pop();
        Fill();
    }

    public override bool ShowsBackground => false;

    public override string? InitialFocus => FirstRow is var row and >= 0 ? _list.IdOf(row) : "back";

    /// <summary>The first row that can be chosen (the list of moves starts with a heading), or −1.</summary>
    private int FirstRow
    {
        get
        {
            for (int i = 0; i < _list.Rows.Count; i++)
                if (_list.Rows[i].Enabled) return i;
            return -1;
        }
    }

    /// <summary>F1 opened this screen alone over Play: F1 closes it too (Main).</summary>
    public bool OpenedByInfoKey { get; }

    /// <summary>The page's frame on this tab: the list of moves is wider, for the keys in its rows.</summary>
    private Rect2 PageArea => _tab == MovesTab ? MovesPageRect : PageRect;

    /// <summary>The tab shown (<see cref="ItemsTab"/>…).</summary>
    public int Tab => _tab;

    public override MenuPage BuildPage()
    {
        var page = Page("pause_tabs", tabs: TabNames);
        page.Tab = _tab;
        return page;
    }

    public override void TabChanged(int tab)
    {
        _tab = tab;
        Fill();
        ItemsChanged();
        if (Canvas?.Top == this && InitialFocus is { } first) Canvas.Navigator.Hover(first);
        _list.EnsureVisible(InitialFocus);
        _shownFocus = null;
    }

    /// <summary>Left/Right on a row: the page scrolls.</summary>
    public override void Adjusted(string itemId, int delta) => Scroll(delta * ScrollStep);

    public override void Refresh()
    {
        Fill();
        ItemsChanged();
        _shownFocus = null;
    }

    public override void _Process(double delta)
    {
        string? focus = Canvas?.Top == this ? Canvas.Navigator.Top?.Focus : null;
        if (focus == _shownFocus && _layoutScale == UiScale) return;
        if (focus is not null) _shownFocus = focus;
        int row = focus is null ? -1 : _list.IndexOf(focus);
        if (row >= 0 && row < _pages.Count) ShowRow(row);
        else if (_lines.Count == 0 && FirstRow >= 0) ShowRow(FirstRow);
    }

    /// <summary>A click on a tab's header selects it; the wheel over the page scrolls it.</summary>
    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } click) return;
        if (click.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (!ToWindow(PageArea).HasPoint(click.Position)) return;
            Scroll(click.ButtonIndex == MouseButton.WheelDown ? ScrollStep : -ScrollStep);
            AcceptEvent();
            return;
        }
        if (click.ButtonIndex != MouseButton.Left) return;
        for (int i = 0; i < TabKeys.Length; i++)
        {
            if (i == _tab || !ToWindow(TabRect(i)).HasPoint(click.Position)) continue;
            if (Canvas?.Top == this && Canvas.Navigator.Top is { } page) page.Tab = i;
            UiSounds.Focus();
            TabChanged(i);
            AcceptEvent();
            return;
        }
    }

    public override void _Draw()
    {
        float s = UiScale;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        UiSkin.DrawPanel(this, ToWindow(PanelRect), s);
        for (int i = 0; i < TabKeys.Length; i++)
        {
            var rect = ToWindow(TabRect(i));
            UiSkin.DrawButton(this, rect, Strings.Get(TabKeys[i]), i == _tab ? UiSkin.ButtonLook.Normal : UiSkin.ButtonLook.Pressed, s);
            if (i == _tab) DrawRect(new Rect2(rect.Position.X + 12 * s, rect.End.Y + 4 * s, rect.Size.X - 24 * s, 3 * s), UiSkin.Text);
        }
        string hint = _tab == MovesTab ? Strings.Format("pause.tabs.hint_moves", CloseKeys())
            : Strings.Get(_tab == HelpTab ? "pause.tabs.hint_help" : "pause.tabs.hint");
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 88, 0, 0)).Position, hint,
            UiSkin.FitSize(hint, UiSkin.FontSize(14, s), (PanelRect.Size.X - 60) * s), UiSkin.TextDisabled, HorizontalAlignment.Center);
        if (_tab == HelpTab)
        {
            HelpScreen.DrawRows(this, _bindings, 136, PanelRect.End.Y - 96);
            return;
        }
        if (_pages.Count == 0)
        {
            string empty = Strings.Get(_tab == ItemsTab ? "pause.tabs.no_items" : _tab == WeaponsTab ? "pause.tabs.no_weapon" : "pause.tabs.no_diary");
            UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, 300, 0, 0)).Position, empty, UiSkin.FontSize(20, s), UiSkin.Text,
                HorizontalAlignment.Center);
            return;
        }
        DrawPage(s);
    }

    /// <summary>The rows of the tab, each with its page or our own body text.</summary>
    private void Fill()
    {
        _pages.Clear();
        _bodies.Clear();
        _lines = new List<TextLine>();
        _page = null;
        _body = null;
        var rows = new List<(string Text, string? Detail, bool Enabled)>();
        void Row(string text, string? detail, PauseBookPage? page, string? body = null)
        {
            rows.Add((text, detail, true));
            _pages.Add(page);
            _bodies.Add(body);
        }
        var player = _world?.Player;
        switch (_tab)
        {
            case ItemsTab when player is not null:
            {
                var inv = player.Inventory;
                void Item(string key, string book, int count)
                {
                    if (count > 0) Row(Strings.Get(key), "× " + count, _book.Items.GetValueOrDefault(book));
                }
                Item("item.hypo", PauseBook.Hypo, inv.Hypos);
                Item("item.clips", PauseBook.Ballistic, inv.Clips);
                Item("item.cells", PauseBook.Energy, inv.Cells);
                Item("item.shield", PauseBook.Shield, inv.Shields);
                Item("item.cloak", PauseBook.Invisibility, inv.Cloaks);
                if (inv.Lsi) Row(Strings.Get("item.lsi"), null, null, Strings.Get("item.lsi.body"));
                break;
            }
            case WeaponsTab when player?.Weapon is { } weapon:
            {
                var page = _book.Weapons.GetValueOrDefault(weapon.Class.Name);
                int spares = player.Inventory.Spares(weapon.Class.UsesCells);
                Row(Title(page, WeaponTitleLength) ?? weapon.Class.Name, Strings.Format("pause.tabs.ammo", weapon.Magazine, weapon.Class.Data.MaxShots, spares), page);
                break;
            }
            case MovesTab:
            {
                MoveSection? section = null;
                foreach (var entry in MoveList.All)
                {
                    if (entry.Section != section)
                    {
                        section = entry.Section;
                        rows.Add((Strings.Get(MoveList.SectionKey(entry.Section)), null, false));
                        _pages.Add(null);
                        _bodies.Add(null);
                    }
                    string keys = MoveList.Keys(entry, _bindings, _padInUse, MoveKeyLabel, word => Strings.Get(MoveList.WordKey(word)));
                    Row(Strings.Get(MoveList.NameKey(entry)), keys, MovePage(entry, keys));
                }
                break;
            }
            case DiaryTab:
            {
                if (_world?.Text is { Objective: { } number, Pages: { } objectives } && number <= objectives.Pages.Count)
                    Row(Strings.Get("pause.objectives"), null, new PauseBookPage(objectives.Pages[number - 1], null));
                foreach (var page in _book.DiaryUpTo(_world?.Data.Number ?? 0))
                    Row(Title(page.Content) ?? Strings.Format("pause.tabs.diary_page", page.Level, page.Number), null, page.Content);
                break;
            }
        }
        bool moves = _tab == MovesTab;
        _list.VisibleRows = moves ? MovesVisibleRows : VisibleRows;
        _list.TextShare = moves ? MovesTextShare : 0;
        _list.Virtual = moves ? MovesListRect : ListRect;
        _list.Rows = rows;
        _list.Visible = _tab != HelpTab;
        _shownFocus = null;
        if (FirstRow >= 0) ShowRow(FirstRow);
        Layout(UiScale, Offset);   // the list's frame, for this tab
    }

    /// <summary>A move's page: its keys and our note, then the picture, title and text of the diary's page teaching it, if one does.</summary>
    private PauseBookPage MovePage(MoveEntry entry, string keys)
    {
        var data = entry.Picture is { } picture ? _book.MovePage(picture) : null;
        var text = new List<TextParagraph>
        {
            new(keys, MoveKeysShade, 7, 1, MoveKeysFlags),
            new(Strings.Get(MoveList.NoteKey(entry)), 0, 0, 0, 0),
        };
        if (data is not null)
        {
            text.Add(new TextParagraph(" ", 0, 0, 0, 0));
            text.AddRange(data.Page.Text);
        }
        return new PauseBookPage(new TextPage(data?.Page.Picture, text, data?.Page.Hint ?? System.Array.Empty<TextParagraph>()) { Font = data?.Page.Font }, data?.Picture);
    }

    /// <summary>An input in a row's short form: the three mouse buttons by their abbreviations, as a combo names one several times.</summary>
    private static string MoveKeyLabel(InputBinding input) => input switch
    {
        { Kind: BindingKind.MouseButton, Code: ActionCatalog.MouseLeft } => Strings.Get("input.short.mouse_left"),
        { Kind: BindingKind.MouseButton, Code: ActionCatalog.MouseRight } => Strings.Get("input.short.mouse_right"),
        { Kind: BindingKind.MouseButton, Code: ActionCatalog.MouseMiddle } => Strings.Get("input.short.mouse_middle"),
        _ => InputMapAdapter.Label(input),
    };

    /// <summary>What closes the page, for the hint: Esc, and the info action's key when that opened it.</summary>
    private string CloseKeys()
    {
        string esc = Strings.Get("input.esc");
        if (!OpenedByInfoKey) return esc;
        var key = _bindings.Get(PlayInput.Info, BindingColumn.Primary);
        if (key.IsNone) key = _bindings.Get(PlayInput.Info, BindingColumn.Secondary);
        return key.IsNone ? esc : InputMapAdapter.Label(key) + ", " + esc;
    }

    /// <summary>
    /// A page's first paragraph as a row's title, shortened to <paramref name="length"/>, or null without one. A weapon page's
    /// first paragraph is a "label-value" line: the value only.
    /// </summary>
    private static string? Title(PauseBookPage? page, int length = TitleLength)
    {
        string? text = page?.Page.Text.Select(p => p.Text.Trim()).FirstOrDefault(t => t.Length > 0);
        if (text is null) return null;
        int dash = length == WeaponTitleLength ? text.IndexOf('-') : -1;
        if (dash >= 0 && dash + 1 < text.Length) text = text[(dash + 1)..].Trim();
        return text.Length <= length ? text : text[..(length - 1)].TrimEnd() + "…";
    }

    private void ShowRow(int row)
    {
        _page = _pages[row];
        _body = _bodies[row];
        _scroll = 0;
        LayOut();
    }

    /// <summary>Lays the page out at the screen's scale: the picture, 10 original pixels, the text, a gap, the hint.</summary>
    private void LayOut()
    {
        _layoutScale = UiScale;
        // The pages are written for the original's 640 × 480 canvas; the safe area here is twice that size.
        float k = UiScale * 2, width = (PageArea.Size.X - 40) * UiScale;
        float picture = _page?.Picture is { } tex ? PictureSize(tex).Y * UiScale + 10 * k : 0;
        _textTop = picture;
        if (_page is { } page)
        {
            var lines = OniTextLayout.Layout(page.Page.Text, OniTextLayout.DefaultFont, page.Page.Font, width, k);
            float hintTop = lines.Count > 0 ? OniTextLayout.Height(lines) + 10 * k : 0;
            if (page.Page.Hint.Count > 0)
                lines.AddRange(OniTextLayout.Layout(page.Page.Hint, OniTextLayout.DefaultFont, page.Page.Font, width, k, hintTop));
            _lines = lines;
        }
        else if (_body is { } body)
            _lines = OniTextLayout.Layout(new[] { new TextParagraph(body, 0, 0, 0, 0) }, OniTextLayout.DefaultFont, null, width, k);
        else _lines = new List<TextLine>();
        Redraw();
    }

    private void DrawPage(float s)
    {
        var frame = ToWindow(PageArea);
        DrawRect(frame, new Color(0.02f, 0.03f, 0.06f, 0.6f));
        var inner = frame.Grow(-20 * s);
        if (_page?.Picture is { } tex && _scroll < _textTop)
        {
            var size = PictureSize(tex) * s;
            var at = new Vector2(inner.Position.X + (inner.Size.X - size.X) / 2, inner.Position.Y - _scroll);
            if (at.Y >= inner.Position.Y - 0.5f) DrawTextureRect(CharacterBuilder.Upload(_uploads, tex), new Rect2(at, size), false);
        }
        OniTextLayout.Draw(this, _lines, new Vector2(inner.Position.X, inner.Position.Y + _textTop - _scroll), 1, inner.Position.Y, inner.End.Y);
        float content = _textTop + OniTextLayout.Height(_lines), room = inner.Size.Y;
        if (content > room)
        {
            float bar = room * room / content, y = room * _scroll / content;
            DrawRect(new Rect2(frame.End.X - 8 * s, inner.Position.Y + y, 3 * s, bar), UiSkin.Frame);
        }
    }

    /// <summary>A picture's size in safe-area pixels: twice its texels (the original's canvas), held to a share of the page.</summary>
    private static Vector2 PictureSize(OniTexture picture)
    {
        var size = new Vector2(picture.Width, picture.Height) * 2;
        return size.Y > MaxPictureHeight ? size * (MaxPictureHeight / size.Y) : size;
    }

    private void Scroll(float by)
    {
        float room = (PageArea.Size.Y - 40) * UiScale, content = _textTop + OniTextLayout.Height(_lines);
        _scroll = Mathf.Clamp(_scroll + by * UiScale, 0, Mathf.Max(0, content - room));
        Redraw();
    }

    private static Rect2 TabRect(int i)
    {
        const float x = 130, total = 1020, gap = 12;
        float width = (total - (TabKeys.Length - 1) * gap) / TabKeys.Length;
        return new Rect2(x + i * (width + gap), TabTop, width, TabHeight);
    }
}
