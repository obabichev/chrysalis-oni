using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The menu navigation model (milestone 6, spec §4): focus order, grids, adjusting, the back stack, tabs, capture.</summary>
public class MenuNavigatorTests
{
    private static MenuPage Column(string id, bool wrap = true, bool backCloses = true, params MenuItem[] items) =>
        new(id, items, wrap, backCloses: backCloses);

    private static MenuPage MainPage(bool continueEnabled = true) => Column("main", backCloses: false,
        items: new[] { new MenuItem("continue", 0, Enabled: continueEnabled), new MenuItem("new", 1), new MenuItem("load", 2, Enabled: false),
            new MenuItem("quit", 3) });

    [Fact]
    public void Down_moves_to_the_next_enabled_item_and_wraps()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        Assert.Equal("continue", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "new"), nav.Handle(MenuCommand.Down));
        nav.Handle(MenuCommand.Down);
        Assert.Equal("quit", nav.Top.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "continue"), nav.Handle(MenuCommand.Down));
        Assert.Equal(new NavOutcome(NavResult.Moved, "quit"), nav.Handle(MenuCommand.Up));
    }

    [Fact]
    public void Disabled_items_are_skipped()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage(continueEnabled: false));
        Assert.Equal("new", nav.Top!.Focus);   // the first enabled item
        nav.Handle(MenuCommand.Down);
        Assert.Equal("quit", nav.Top.Focus);   // past the disabled "load"
        nav.Handle(MenuCommand.Down);
        Assert.Equal("new", nav.Top.Focus);    // wrapping past the disabled "continue"
    }

    [Fact]
    public void No_wrap_stops_at_the_ends()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("list", wrap: false, items: new[] { new MenuItem("a", 0), new MenuItem("b", 1) }));
        Assert.Equal(default, nav.Handle(MenuCommand.Up));
        nav.Handle(MenuCommand.Down);
        Assert.Equal(default, nav.Handle(MenuCommand.Down));
        Assert.Equal("b", nav.Top!.Focus);
    }

    [Fact]
    public void Grid_moves_by_row_and_keeps_the_column()
    {
        // A controls grid: label-less rows of three cells (primary, secondary, pad); row 1 has no secondary.
        var items = new List<MenuItem>();
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
                items.Add(new MenuItem($"r{row}c{column}", row, column, Enabled: !(row == 1 && column == 1)));
        items.Add(new MenuItem("reset", 3));
        var nav = new MenuNavigator();
        nav.Push(new MenuPage("controls", items, wrap: false));
        Assert.Equal("r0c0", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "r0c1"), nav.Handle(MenuCommand.Right));
        nav.Handle(MenuCommand.Right);
        Assert.Equal(default, nav.Handle(MenuCommand.Right));   // no wrap along a row
        Assert.Equal("r0c2", nav.Top.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("r1c2", nav.Top.Focus);
        nav.Handle(MenuCommand.Left);
        Assert.Equal("r1c0", nav.Top.Focus);   // past the disabled middle cell
        nav.Handle(MenuCommand.Down);
        Assert.Equal("r2c0", nav.Top.Focus);
        nav.Handle(MenuCommand.Right);
        nav.Handle(MenuCommand.Up);
        Assert.Equal("r1c0", nav.Top.Focus);   // column 1 is disabled there: the nearest column, the lower one first
        nav.Handle(MenuCommand.Down);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("reset", nav.Top.Focus);
    }

    [Fact]
    public void Left_right_adjust_an_adjustable_item()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("audio", items: new[] { new MenuItem("master", 0, Adjustable: true), new MenuItem("back", 1) }));
        Assert.Equal(new NavOutcome(NavResult.Adjusted, "master", -1), nav.Handle(MenuCommand.Left));
        Assert.Equal(new NavOutcome(NavResult.Adjusted, "master", 1), nav.Handle(MenuCommand.Right));
        Assert.Equal("master", nav.Top!.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal(default, nav.Handle(MenuCommand.Right));
    }

    [Fact]
    public void Accept_activates_the_focused_item_and_never_a_disabled_one()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        Assert.Equal(new NavOutcome(NavResult.Activated, "continue"), nav.Handle(MenuCommand.Accept));
        nav.Hover("load");   // disabled: hovering does not take the focus
        Assert.Equal(new NavOutcome(NavResult.Activated, "continue"), nav.Handle(MenuCommand.Accept));
        var empty = new MenuNavigator();
        empty.Push(Column("none", items: new[] { new MenuItem("a", 0, Enabled: false) }));
        Assert.Null(empty.Top!.Focus);
        Assert.Equal(default, empty.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Back_pops_to_the_previous_page_restoring_its_focus()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Handle(MenuCommand.Down);
        nav.Push(Column("new-game", items: new[] { new MenuItem("slot1", 0), new MenuItem("slot2", 1) }), focus: "slot2");
        Assert.Equal(2, nav.Depth);
        Assert.Equal("slot2", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Popped, "new-game"), nav.Handle(MenuCommand.Back));
        Assert.Equal(1, nav.Depth);
        Assert.Equal("main", nav.Top!.Id);
        Assert.Equal("new", nav.Top.Focus);
    }

    [Fact]
    public void Back_on_a_root_page_closes_only_when_allowed()
    {
        var main = new MenuNavigator();
        main.Push(MainPage());
        Assert.Equal(default, main.Handle(MenuCommand.Back));   // the main menu's root never closes
        Assert.Equal(1, main.Depth);
        var pause = new MenuNavigator();
        pause.Push(Column("pause", items: new[] { new MenuItem("resume", 0) }));
        Assert.Equal(new NavOutcome(NavResult.Closed, "pause"), pause.Handle(MenuCommand.Back));   // = resume
        Assert.Equal(0, pause.Depth);
        Assert.Null(pause.Top);
        Assert.Equal(default, pause.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Tabs_cycle_with_next_and_previous()
    {
        var nav = new MenuNavigator();
        nav.Push(new MenuPage("settings", new[] { new MenuItem("a", 0) }, tabs: new[] { "controls", "audio", "gameplay", "video" }));
        Assert.Equal(0, nav.Top!.Tab);
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "audio"), nav.Handle(MenuCommand.NextTab));
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "controls"), nav.Handle(MenuCommand.PreviousTab));
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "video"), nav.Handle(MenuCommand.PreviousTab));
        Assert.Equal(3, nav.Top.Tab);
        var plain = new MenuNavigator();
        plain.Push(MainPage());
        Assert.Equal(default, plain.Handle(MenuCommand.NextTab));
    }

    [Fact]
    public void Hover_moves_focus_without_activating()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Hover("quit");
        Assert.Equal("quit", nav.Top!.Focus);
        nav.Hover("nothing");
        Assert.Equal("quit", nav.Top.Focus);
        Assert.Equal(new NavOutcome(NavResult.Activated, "quit"), nav.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Disabling_the_focused_item_moves_focus_to_the_next_enabled()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.SetEnabled("continue", false);
        Assert.Equal("new", nav.Top!.Focus);
        Assert.False(nav.Top.Find("continue")!.Enabled);
        nav.Hover("quit");
        nav.SetEnabled("quit", false);
        Assert.Equal("new", nav.Top.Focus);   // wraps to the first enabled
        nav.SetEnabled("load", true);
        Assert.Equal("new", nav.Top.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("load", nav.Top.Focus);
    }

    [Fact]
    public void Replacing_items_keeps_focus_by_id()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("load", items: new[] { new MenuItem("level1", 0), new MenuItem("level2", 1), new MenuItem("level3", 2) }));
        nav.Hover("level2");
        nav.SetItems(new[] { new MenuItem("level0", 0), new MenuItem("level2", 1), new MenuItem("level4", 2) });
        Assert.Equal("level2", nav.Top!.Focus);
        nav.SetItems(new[] { new MenuItem("level5", 0), new MenuItem("level6", 1) });
        Assert.Equal("level5", nav.Top.Focus);
        nav.Replace(Column("other", items: new[] { new MenuItem("x", 0), new MenuItem("y", 1) }), focus: "y");
        Assert.Equal(1, nav.Depth);
        Assert.Equal("y", nav.Top!.Focus);
    }

    [Fact]
    public void While_capturing_navigation_commands_are_ignored()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.BeginCapture("continue", pad: true);
        Assert.True(nav.Capturing);
        Assert.True(nav.CapturingPad);
        Assert.Equal("continue", nav.CaptureItem);
        foreach (var command in Enum.GetValues<MenuCommand>()) Assert.Equal(default, nav.Handle(command));
        nav.Hover("quit");
        Assert.Equal("continue", nav.Top!.Focus);
        nav.EndCapture();
        Assert.False(nav.Capturing);
        Assert.Equal(new NavOutcome(NavResult.Moved, "new"), nav.Handle(MenuCommand.Down));
    }

    [Fact]
    public void A_lost_pad_during_capture_cancels_it()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Hover("new");
        nav.BeginCapture("new", pad: true);
        Assert.True(nav.DeviceLost(pad: true));
        Assert.False(nav.Capturing);
        Assert.False(nav.CapturingPad);
        Assert.Null(nav.CaptureItem);
        Assert.Equal(new NavOutcome(NavResult.Moved, "quit"), nav.Handle(MenuCommand.Down));   // the keys work again at once
        // A keyboard capture is not the pad's: it goes on (the player is at the keyboard).
        nav.BeginCapture("quit");
        Assert.False(nav.DeviceLost(pad: true));
        Assert.True(nav.Capturing);
        Assert.Equal("quit", nav.CaptureItem);
        // Losing a pad with no capture running changes nothing.
        nav.EndCapture();
        Assert.False(nav.DeviceLost(pad: true));
        Assert.False(nav.Capturing);
    }

    [Fact]
    public void A_lost_pad_keeps_the_focus()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Handle(MenuCommand.Down);
        nav.Push(Column("settings", items: new[] { new MenuItem("a", 0), new MenuItem("b", 1), new MenuItem("back", 2) }), focus: "b");
        nav.BeginCapture("b", pad: true);
        nav.DeviceLost(pad: true);
        Assert.Equal(2, nav.Depth);
        Assert.Equal("b", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Popped, "settings"), nav.Handle(MenuCommand.Back));
        Assert.Equal("new", nav.Top!.Focus);   // the page below kept its focus too
    }
}
