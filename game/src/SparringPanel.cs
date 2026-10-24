using System;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The sparring settings panel (spec §3.2, F10 in Play): the partner class, its weapon (milestone 4b: the class's own
/// starting weapon in the level, none, or one of the real weapons), passive mode, aggression, spawn and clear. It edits
/// <see cref="PlayMode.Roster"/> and follows it when the keys change it. Milestone 6 Task 10: only in the Training Room
/// and developer runs (<see cref="PlayMode.SandboxKeys"/>; Main's F10), in our own words and font
/// (<c>sparring.*</c>); <see cref="TrainingHint"/> names the sandbox keys in the Training Room.
/// </summary>
public partial class SparringPanel : PanelContainer
{
    /// <summary>The weapon choice that gives a partner its class's own starting weapon (<see cref="SparringSettings.Weapon"/> null): our words for it.</summary>
    public static string OwnWeapon => Strings.Get("sparring.own_weapon");

    private readonly OptionButton _classes = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly OptionButton _weapons = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly CheckBox _passive = new();
    private readonly HSlider _aggression = new() { MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(200, 0) };
    private readonly Label _aggressionValue = new();
    private readonly Label _title = new(), _weaponLabel = new(), _aggressionLabel = new(), _close = new();
    private readonly Button _spawn = new(), _clear = new();
    private PlayMode? _play;
    private bool _syncing;

    public override void _Ready()
    {
        Visible = false;
        // Pinned to the top-right corner, 12 px in, growing leftward and downward with its content.
        AnchorLeft = AnchorRight = 1;
        AnchorTop = AnchorBottom = 0;
        OffsetRight = -12;
        OffsetTop = 12;
        GrowHorizontal = GrowDirection.Begin;
        // PT Sans (Latin and Cyrillic) for every label, button and list in the panel.
        Theme = new Theme { DefaultFont = UiSkin.Regular };
        var box = new VBoxContainer();
        AddChild(box);
        box.AddChild(_title);
        box.AddChild(_classes);
        var weaponRow = new HBoxContainer();
        weaponRow.AddChild(_weaponLabel);
        weaponRow.AddChild(_weapons);
        box.AddChild(weaponRow);
        box.AddChild(_passive);
        var row = new HBoxContainer();
        row.AddChild(_aggressionLabel);
        row.AddChild(_aggression);
        row.AddChild(_aggressionValue);
        box.AddChild(row);
        var buttons = new HBoxContainer();
        buttons.AddChild(_spawn);
        buttons.AddChild(_clear);
        box.AddChild(buttons);
        box.AddChild(_close);
        Relabel();
        Strings.Changed += Relabel;

        // Mouse only: a focused control would also react to Play's Space (jump) and arrow keys (movement).
        foreach (var control in new Control[] { _classes, _weapons, _passive, _aggression, _spawn, _clear })
            control.FocusMode = Control.FocusModeEnum.None;

        _classes.ItemSelected += index =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.Select(_classes.GetItemText((int)index));
            _play.UpdatePartners();
        };
        _weapons.ItemSelected += index =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetWeapon(index == 0 ? null : _weapons.GetItemText((int)index));
            _play.UpdatePartners();
        };
        _passive.Toggled += on =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetPassive(on);
            _play.UpdatePartners();
        };
        _aggression.ValueChanged += value =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetAggression((float)value);
            _play.UpdatePartners();
        };
        _spawn.Pressed += () => _play?.SpawnPartner();
        _clear.Pressed += () => _play?.ClearPartners();
    }

    public override void _ExitTree() => Strings.Changed -= Relabel;

    /// <summary>Our words in the current language (and the weapon list's first entry with them).</summary>
    private void Relabel()
    {
        _title.Text = Strings.Get("sparring.title");
        _weaponLabel.Text = Strings.Get("sparring.weapon");
        _passive.Text = Strings.Get("sparring.passive");
        _aggressionLabel.Text = Strings.Get("sparring.aggression");
        _spawn.Text = Strings.Get("sparring.spawn");
        _clear.Text = Strings.Get("sparring.clear");
        _close.Text = Strings.Get("sparring.close");
        Sync();
    }

    public void Bind(PlayMode play)
    {
        _play = play;
        play.RosterChanged += Sync;
        Sync();
    }

    /// <summary>Shows the roster's current state.</summary>
    public void Sync()
    {
        if (_play is null) return;
        _syncing = true;
        var roster = _play.Roster;
        _classes.Clear();
        foreach (var name in roster.ClassNames) _classes.AddItem(name);
        if (roster.ClassNames.Count > 0) _classes.Select(roster.Index);
        _weapons.Clear();
        _weapons.AddItem(OwnWeapon);
        foreach (var name in roster.Weapons) _weapons.AddItem(name);
        _weapons.Select(roster.Settings.Weapon is { } weapon ? roster.Weapons.ToList().IndexOf(weapon) + 1 : 0);
        _passive.ButtonPressed = roster.Settings.Passive;
        _aggression.Value = roster.Settings.Aggression;
        _aggressionValue.Text = $"{roster.Settings.Aggression:0.00}";
        _syncing = false;
    }
}

/// <summary>
/// The Training Room's help line (milestone 6 Task 10; the ruling "Training Room"): the sandbox keys in our own words,
/// at the bottom of the window while a level is trained in (Main shows it when Play runs a Training session and no menu
/// is open).
/// </summary>
public partial class TrainingHint : Label
{
    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 0;
        AnchorRight = 1;
        AnchorTop = AnchorBottom = 1;
        OffsetTop = -58;
        OffsetBottom = -10;
        HorizontalAlignment = HorizontalAlignment.Center;
        AddThemeFontOverride("font", UiSkin.Regular);
        AddThemeFontSizeOverride("font_size", 15);
        AddThemeColorOverride("font_color", UiSkin.Accent);
        AddThemeColorOverride("font_outline_color", Colors.Black);
        AddThemeConstantOverride("outline_size", 4);
        Relabel();
        Strings.Changed += Relabel;
    }

    public override void _ExitTree() => Strings.Changed -= Relabel;

    private void Relabel() => Text = Strings.Get("training.help_1") + "\n" + Strings.Get("training.help_2");
}
