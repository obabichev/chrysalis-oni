using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// One screen of the menu stack (milestone 6): a full-window control whose widgets are laid out in the 1280 × 720 safe
/// area (<see cref="Add{T}"/> with a virtual rectangle) and placed in window pixels at the canvas's scale, so the skin
/// draws them crisp. Its page (<see cref="BuildPage"/>) is what the <see cref="MenuNavigator"/> moves over; an activated
/// or adjusted item goes to the widget that owns it unless the screen overrides <see cref="Activated"/> or
/// <see cref="Adjusted"/>. <see cref="Refresh"/> runs when the language changes. The screen's own <c>_Draw</c> (panels,
/// titles) is under its widgets.
/// </summary>
public abstract partial class MenuScreen : Control
{
    private readonly List<MenuWidget> _widgets = new();

    /// <summary>The canvas showing this screen (null until it is pushed).</summary>
    public MenuCanvas? Canvas { get; internal set; }

    /// <summary>Window pixels per virtual pixel, and where the safe area starts in the window.</summary>
    public float UiScale { get; private set; } = 1;

    public Vector2 Offset { get; private set; }

    /// <summary>Drawn over the screen below it (a dialog), which stays visible; other screens hide the ones below.</summary>
    public virtual bool Overlay => false;

    /// <summary>The animated menu background shows behind this screen (false over Play: the pause menu dims the game).</summary>
    public virtual bool ShowsBackground => true;

    /// <summary>The item focused when the screen is pushed (null: the first enabled one).</summary>
    public virtual string? InitialFocus => null;

    public IReadOnlyList<MenuWidget> Widgets => _widgets;

    public abstract MenuPage BuildPage();

    public virtual void Activated(string itemId) => WidgetOf(itemId)?.Activate(itemId);

    public virtual void Adjusted(string itemId, int delta) => WidgetOf(itemId)?.Adjust(itemId, delta);

    /// <summary>The page's tab changed (<see cref="MenuCommand.NextTab"/> / <see cref="MenuCommand.PreviousTab"/>).</summary>
    public virtual void TabChanged(int tab) { }

    /// <summary>The strings changed (another language): everything redraws with the new text.</summary>
    public virtual void Refresh() => Redraw();

    /// <summary>The screen was closed by Back (not by its own choice): a dialog answers "no".</summary>
    public virtual void Dismissed() { }

    /// <summary>
    /// While a key capture runs (<see cref="MenuNavigator.BeginCapture"/>) every input comes here instead of the menu
    /// commands; true when the screen took it (it is then handled: nothing else sees it).
    /// </summary>
    public virtual bool Capture(InputEvent e) => false;

    /// <summary>A device went away (<paramref name="pad"/>: a gamepad); <paramref name="captureCancelled"/>: it ended the screen's capture.</summary>
    public virtual void DeviceLost(bool pad, bool captureCancelled) { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
    }

    /// <summary>Adds <paramref name="widget"/> at <paramref name="virtualRect"/> (safe-area pixels).</summary>
    protected T Add<T>(T widget, Rect2 virtualRect) where T : MenuWidget
    {
        widget.Screen = this;
        widget.Virtual = virtualRect;
        _widgets.Add(widget);
        AddChild(widget);
        Place(widget);
        return widget;
    }

    /// <summary>A page of every widget's items, in the order the widgets were added.</summary>
    protected MenuPage Page(string id, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true) =>
        new(id, _widgets.Where(w => w.Visible).SelectMany(w => w.Items).ToList(), wrap, tabs, backCloses);

    /// <summary><paramref name="virtualRect"/> in window pixels.</summary>
    public Rect2 ToWindow(Rect2 virtualRect) => new(Offset + virtualRect.Position * UiScale, virtualRect.Size * UiScale);

    /// <summary><paramref name="itemId"/> has the focus on the top page and this screen is on top.</summary>
    public bool IsFocused(string itemId) => Canvas?.Top == this && Canvas.Navigator.Top?.Focus == itemId;

    public MenuWidget? WidgetOf(string itemId) => _widgets.FirstOrDefault(w => w.Owns(itemId));

    /// <summary>Enables or disables an item (and its widget's look); the navigator follows when this screen is on top.</summary>
    public void SetItemEnabled(string itemId, bool enabled)
    {
        if (WidgetOf(itemId) is { } widget) widget.SetEnabled(itemId, enabled);
        if (Canvas?.Top == this) Canvas.Navigator.SetEnabled(itemId, enabled);
        Redraw();
    }

    /// <summary>The widgets changed (shown, hidden, a list's rows): the navigator gets the new items, keeping the focus.</summary>
    protected void ItemsChanged()
    {
        if (Canvas?.Top == this) Canvas.Navigator.SetItems(BuildPage().Items);
        Redraw();
    }

    /// <summary>The mouse is over <paramref name="itemId"/> (from a widget).</summary>
    public void HoverItem(string itemId) => Canvas?.Hover(this, itemId);

    /// <summary>A click on <paramref name="itemId"/> (from a widget): it takes the focus and is activated.</summary>
    public void ClickItem(string itemId) => Canvas?.Click(this, itemId);

    internal void Layout(float scale, Vector2 offset)
    {
        UiScale = scale;
        Offset = offset;
        foreach (var widget in _widgets) Place(widget);
        Redraw();
    }

    public void Redraw()
    {
        QueueRedraw();
        foreach (var widget in _widgets) widget.QueueRedraw();
    }

    private void Place(MenuWidget widget)
    {
        var rect = ToWindow(widget.Virtual);
        widget.Position = rect.Position;
        widget.Size = rect.Size;
    }
}
