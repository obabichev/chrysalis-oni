using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' layer (milestone 6): above the HUD and Play's screens (layer 50), under the intro video. It holds the
/// stack of <see cref="MenuScreen"/>s with the <see cref="Navigator"/>'s pages beside them, the animated
/// <see cref="MenuBackground"/> (behind screens that want it), fits the 1280 × 720 safe area into the window at once
/// when it is resized, reads the fixed menu inputs (<see cref="MenuInput"/>) before anything else while it is open, and
/// plays the menu sounds. Hidden and not processing while closed, so Play pays nothing for it.
/// Milestone 6 Task 9: while a key capture runs (rebinding) every input goes to the top screen's
/// <see cref="MenuScreen.Capture"/> instead; an unplugged pad cancels a pad capture (<see cref="MenuNavigator.DeviceLost"/>)
/// and changes nothing else, so the keyboard and the mouse go on with the same focus.
/// </summary>
public sealed partial class MenuCanvas : CanvasLayer
{
    private readonly List<MenuScreen> _screens = new();
    private MenuBackground _background = null!;
    private Control _root = null!;

    public MenuNavigator Navigator { get; } = new();

    public bool Open => _screens.Count > 0;

    public MenuScreen? Top => _screens.Count > 0 ? _screens[^1] : null;

    /// <summary>Raised when the last screen closes (Back on a root page that allows it, <see cref="Pop"/> of the last screen, or <see cref="CloseAll"/>).</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        Layer = 50;
        _background = new MenuBackground { Name = GodotNames.Of("Background") };
        AddChild(_background);
        _root = new Control { Name = GodotNames.Of("Screens"), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        GetViewport().SizeChanged += Relayout;
        Strings.Changed += Refresh;
        Input.JoyConnectionChanged += OnJoyConnectionChanged;
        SetOpen(false);
    }

    public override void _ExitTree()
    {
        Strings.Changed -= Refresh;
        Input.JoyConnectionChanged -= OnJoyConnectionChanged;
    }

    /// <summary>Shows <paramref name="screen"/> alone (every other screen closes without raising <see cref="Closed"/>).</summary>
    public void Show(MenuScreen screen)
    {
        while (_screens.Count > 0) RemoveTop(navigatorToo: true);
        Push(screen);
    }

    /// <summary>Opens <paramref name="screen"/> over the current one.</summary>
    public void Push(MenuScreen screen)
    {
        screen.Canvas = this;
        _screens.Add(screen);
        _root.AddChild(screen);
        Navigator.Push(screen.BuildPage(), screen.InitialFocus);
        SetOpen(true);
        Relayout();
    }

    /// <summary>Closes the top screen (by the program, not by Back: no <see cref="MenuScreen.Dismissed"/>).</summary>
    public void Pop()
    {
        if (_screens.Count == 0) return;
        RemoveTop(navigatorToo: true);
        AfterRemove();
    }

    /// <summary>Closes every screen.</summary>
    public void CloseAll()
    {
        if (_screens.Count == 0) return;
        while (_screens.Count > 0) RemoveTop(navigatorToo: true);
        AfterRemove();
    }

    /// <summary>Runs <paramref name="command"/> as if its input arrived (the scripted menu runs use it too).</summary>
    public void Command(MenuCommand command)
    {
        if (Top is not { } screen) return;
        var outcome = Navigator.Handle(command);
        switch (outcome.Result)
        {
            case NavResult.Moved:
                UiSounds.Focus();
                FocusMoved();
                break;
            case NavResult.Activated:
                UiSounds.Accept();
                screen.Activated(outcome.ItemId!);
                break;
            case NavResult.Adjusted:
                UiSounds.Focus();
                screen.Adjusted(outcome.ItemId!, outcome.Delta);
                break;
            case NavResult.TabChanged:
                UiSounds.Focus();
                screen.TabChanged(Navigator.Top!.Tab);
                screen.Redraw();
                break;
            case NavResult.Popped or NavResult.Closed:
                UiSounds.Back();
                RemoveTop(navigatorToo: false);   // the navigator popped its page already
                screen.Dismissed();
                AfterRemove();
                break;
        }
    }

    /// <summary>The mouse is over <paramref name="itemId"/> of <paramref name="screen"/>: it takes the focus when that screen is on top.</summary>
    public void Hover(MenuScreen screen, string itemId)
    {
        if (screen != Top || Navigator.Top is not { } page) return;
        string? before = page.Focus;
        Navigator.Hover(itemId);
        if (page.Focus == before) return;
        UiSounds.Focus();
        FocusMoved();
    }

    /// <summary>A click on <paramref name="itemId"/>: focus, then accept.</summary>
    public void Click(MenuScreen screen, string itemId)
    {
        if (screen != Top) return;
        Hover(screen, itemId);
        if (Navigator.Top?.Focus == itemId) Command(MenuCommand.Accept);
    }

    public override void _Input(InputEvent e)
    {
        if (!Open) return;
        if (Navigator.Capturing)
        {
            // The stick's push state follows even now, so the stick just bound does not also move the focus afterwards.
            MenuInput.Read(e);
            if (Top?.Capture(e) == true) GetViewport().SetInputAsHandled();
            return;
        }
        if (MenuInput.Read(e) is not { } command) return;
        GetViewport().SetInputAsHandled();
        Command(command);
    }

    /// <summary>A pad was unplugged (Review Focus 5): a pad capture is cancelled and the top screen told; nothing else changes.</summary>
    private void OnJoyConnectionChanged(long device, bool connected)
    {
        if (connected || !Open) return;
        bool cancelled = Navigator.DeviceLost(pad: true);
        Top?.DeviceLost(pad: true, cancelled);
        Top?.Redraw();
    }

    private void FocusMoved()
    {
        if (Top is not { } screen) return;
        if (Navigator.Top?.Focus is { } focus) screen.WidgetOf(focus)?.Reveal(focus);
        screen.Redraw();
    }

    private void RemoveTop(bool navigatorToo)
    {
        var screen = _screens[^1];
        _screens.RemoveAt(_screens.Count - 1);
        if (navigatorToo) Navigator.Pop();
        screen.Canvas = null;
        _root.RemoveChild(screen);
        screen.QueueFree();
    }

    private void AfterRemove()
    {
        if (_screens.Count == 0)
        {
            SetOpen(false);
            Closed?.Invoke();
            return;
        }
        Relayout();
    }

    private void SetOpen(bool open)
    {
        Visible = open;
        ProcessMode = open ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    /// <summary>Fits the safe area into the window; shows only the top screen and the screens under its overlays.</summary>
    private void Relayout()
    {
        if (_screens.Count == 0) return;
        var window = GetViewport().GetVisibleRect().Size;
        var (scale, offset) = MenuLayout.Fit(new System.Numerics.Vector2(window.X, window.Y));
        int lowest = _screens.Count - 1;
        while (lowest > 0 && _screens[lowest].Overlay) lowest--;
        for (int i = 0; i < _screens.Count; i++)
        {
            _screens[i].Visible = i >= lowest;
            if (i >= lowest) _screens[i].Layout(scale, new Vector2(offset.X, offset.Y));
        }
        _background.Visible = _screens[lowest].ShowsBackground;
        _background.UiScale = scale;
    }

    private void Refresh()
    {
        foreach (var screen in _screens) screen.Refresh();
    }
}
