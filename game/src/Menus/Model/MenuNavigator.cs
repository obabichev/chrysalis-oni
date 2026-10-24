using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Menus;

/// <summary>What a menu input asks for (the fixed menu actions of <c>MenuInput</c>, the ruling "Menu navigation inputs").</summary>
public enum MenuCommand { Up, Down, Left, Right, Accept, Back, NextTab, PreviousTab }

/// <summary>
/// One focusable item of a page, placed on a grid: rows go down, columns across (a settings row is one item; a key
/// binding row has three columns). <paramref name="Adjustable"/> items take Left/Right as a value change.
/// </summary>
public sealed record MenuItem(string Id, int Row, int Column = 0, bool Enabled = true, bool Adjustable = false);

/// <summary>
/// A page of the menu stack: its items, the focused one (kept while other pages are pushed over it), its tabs.
/// <paramref name="wrap"/>: Up from the first row goes to the last and back. <paramref name="backCloses"/>: Back on this
/// page when it is the stack's root closes the menu (the pause menu: resume); the main menu's root never closes.
/// </summary>
public sealed class MenuPage
{
    public MenuPage(string id, IReadOnlyList<MenuItem> items, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true)
    {
        Id = id;
        Items = items;
        Wrap = wrap;
        Tabs = tabs ?? Array.Empty<string>();
        BackCloses = backCloses;
    }

    public string Id { get; }
    public IReadOnlyList<MenuItem> Items { get; internal set; }
    public string? Focus { get; internal set; }
    public int Tab { get; internal set; }
    public IReadOnlyList<string> Tabs { get; }
    public bool Wrap { get; }
    public bool BackCloses { get; }

    public MenuItem? Find(string itemId) => Items.FirstOrDefault(i => i.Id == itemId);
}

public enum NavResult { None, Moved, Activated, Adjusted, Popped, Closed, TabChanged }

/// <summary>
/// What a command did: the item moved to, activated or adjusted (with <paramref name="Delta"/> −1 or +1), the page popped,
/// or the tab now shown.
/// </summary>
public readonly record struct NavOutcome(NavResult Result, string? ItemId, int Delta = 0);

/// <summary>
/// The menu navigation model (milestone 6, spec §4): a stack of pages and the focus rules — Up/Down go to the nearest
/// enabled item of the previous/next row with an enabled item (keeping the column where it can, wrapping on a
/// wrapping page), Left/Right adjust an adjustable item or move along the row, Accept activates the focused item (never
/// a disabled one), Back pops to the page below with its focus as it was (or closes a root page that allows it), the tab
/// commands cycle the page's tabs. While a key capture runs (rebinding) every command is ignored: the capture reads the
/// raw input; a gamepad capture ends when the pad is unplugged (<see cref="DeviceLost"/>). Pure C# (no Godot types)
/// so the tests can compile it.
/// </summary>
public sealed class MenuNavigator
{
    private readonly List<MenuPage> _stack = new();

    public MenuPage? Top => _stack.Count > 0 ? _stack[^1] : null;

    public int Depth => _stack.Count;

    /// <summary>A key capture runs on <see cref="CaptureItem"/> (<see cref="BeginCapture"/>).</summary>
    public bool Capturing { get; private set; }

    public string? CaptureItem { get; private set; }

    /// <summary>The running capture waits for a gamepad input.</summary>
    public bool CapturingPad { get; private set; }

    /// <summary>Pushes <paramref name="page"/> focused on <paramref name="focus"/> (when it is an enabled item), else on its first enabled item.</summary>
    public void Push(MenuPage page, string? focus = null)
    {
        page.Focus = FirstFocus(page, focus);
        _stack.Add(page);
    }

    /// <summary>Replaces the top page (or pushes onto an empty stack).</summary>
    public void Replace(MenuPage page, string? focus = null)
    {
        if (_stack.Count > 0) _stack.RemoveAt(_stack.Count - 1);
        Push(page, focus);
    }

    /// <summary>Removes the top page; false when the stack was empty.</summary>
    public bool Pop()
    {
        if (_stack.Count == 0) return false;
        _stack.RemoveAt(_stack.Count - 1);
        EndCapture();
        return true;
    }

    public NavOutcome Handle(MenuCommand command)
    {
        if (Top is not { } page || Capturing) return default;
        var focus = page.Focus is { } id ? page.Find(id) : null;
        switch (command)
        {
            case MenuCommand.Up or MenuCommand.Down:
                return MoveTo(page, focus is null ? First(page) : Vertical(page, focus, command == MenuCommand.Down ? 1 : -1));
            case MenuCommand.Left or MenuCommand.Right:
            {
                int step = command == MenuCommand.Right ? 1 : -1;
                if (focus is null) return default;
                if (focus.Adjustable) return new NavOutcome(NavResult.Adjusted, focus.Id, step);
                var along = page.Items.Where(i => i.Enabled && i.Row == focus.Row && Math.Sign(i.Column - focus.Column) == step)
                    .OrderBy(i => Math.Abs(i.Column - focus.Column)).FirstOrDefault();
                return MoveTo(page, along);
            }
            case MenuCommand.Accept:
                return focus is { Enabled: true } ? new NavOutcome(NavResult.Activated, focus.Id) : default;
            case MenuCommand.Back:
                if (_stack.Count > 1)
                {
                    Pop();
                    return new NavOutcome(NavResult.Popped, page.Id);
                }
                if (!page.BackCloses) return default;
                Pop();
                return new NavOutcome(NavResult.Closed, page.Id);
            case MenuCommand.NextTab or MenuCommand.PreviousTab:
            {
                if (page.Tabs.Count < 2) return default;
                int step = command == MenuCommand.NextTab ? 1 : -1;
                page.Tab = (page.Tab + step + page.Tabs.Count) % page.Tabs.Count;
                return new NavOutcome(NavResult.TabChanged, page.Tabs[page.Tab]);
            }
            default:
                return default;
        }
    }

    /// <summary>The mouse is over <paramref name="itemId"/>: it takes the focus if it is enabled (nothing is activated).</summary>
    public void Hover(string itemId)
    {
        if (Top is not { } page || Capturing || page.Find(itemId) is not { Enabled: true }) return;
        page.Focus = itemId;
    }

    /// <summary>Enables or disables an item of the top page; disabling the focused item moves the focus to the next enabled one.</summary>
    public void SetEnabled(string itemId, bool enabled)
    {
        if (Top is not { } page) return;
        var items = page.Items.ToList();
        int index = items.FindIndex(i => i.Id == itemId);
        if (index < 0 || items[index].Enabled == enabled) return;
        items[index] = items[index] with { Enabled = enabled };
        page.Items = items;
        if (enabled && page.Focus is null) page.Focus = itemId;
        if (!enabled && page.Focus == itemId) page.Focus = NextEnabled(page, itemId);
    }

    /// <summary>Replaces the top page's items (a tab or a list changed); the focus stays on its item when it is still there and enabled.</summary>
    public void SetItems(IReadOnlyList<MenuItem> items)
    {
        if (Top is not { } page) return;
        string? focus = page.Focus;
        page.Items = items;
        page.Focus = FirstFocus(page, focus);
    }

    /// <summary>Starts a key capture on <paramref name="itemId"/> (a gamepad capture when <paramref name="pad"/>).</summary>
    public void BeginCapture(string itemId, bool pad = false)
    {
        Capturing = true;
        CaptureItem = itemId;
        CapturingPad = pad;
    }

    public void EndCapture()
    {
        Capturing = false;
        CaptureItem = null;
        CapturingPad = false;
    }

    /// <summary>
    /// A device went away (milestone 6, Review Focus 5): a capture waiting for that kind of input
    /// (<paramref name="pad"/>: a gamepad capture) is cancelled; true when one was. The pages and their focus stay as
    /// they are, so the keyboard and the mouse go on where the pad left off.
    /// </summary>
    public bool DeviceLost(bool pad)
    {
        if (!Capturing || CapturingPad != pad) return false;
        EndCapture();
        return true;
    }

    private static NavOutcome MoveTo(MenuPage page, MenuItem? item)
    {
        if (item is null || item.Id == page.Focus) return default;
        page.Focus = item.Id;
        return new NavOutcome(NavResult.Moved, item.Id);
    }

    private static IEnumerable<MenuItem> Ordered(MenuPage page) => page.Items.OrderBy(i => i.Row).ThenBy(i => i.Column);

    private static MenuItem? First(MenuPage page) => Ordered(page).FirstOrDefault(i => i.Enabled);

    private static string? FirstFocus(MenuPage page, string? wanted) =>
        wanted is not null && page.Find(wanted) is { Enabled: true } ? wanted : First(page)?.Id;

    /// <summary>The enabled item of the next (<paramref name="step"/> 1) or previous (−1) row with one, closest to the focused column.</summary>
    private static MenuItem? Vertical(MenuPage page, MenuItem focus, int step)
    {
        var rows = page.Items.Where(i => i.Enabled).Select(i => i.Row).Distinct().Order().ToList();
        if (rows.Count == 0) return null;
        int at = rows.FindIndex(r => r == focus.Row);
        int target;
        if (at < 0) target = step > 0 ? rows.FindIndex(r => r > focus.Row) : rows.FindLastIndex(r => r < focus.Row);
        else target = at + step;
        if (target < 0 || target >= rows.Count)
        {
            if (!page.Wrap) return null;
            target = step > 0 ? 0 : rows.Count - 1;
        }
        return page.Items.Where(i => i.Enabled && i.Row == rows[target])
            .OrderBy(i => Math.Abs(i.Column - focus.Column)).ThenBy(i => i.Column).First();
    }

    private static string? NextEnabled(MenuPage page, string itemId)
    {
        var ordered = Ordered(page).ToList();
        int at = ordered.FindIndex(i => i.Id == itemId);
        for (int k = 1; k <= ordered.Count; k++)
            if (ordered[(at + k) % ordered.Count] is { Enabled: true } next) return next.Id;
        return null;
    }
}
