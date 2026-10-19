using System;
using System.Linq;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The sparring settings panel (spec §3.2, F10 in Play): the partner class, its weapon (milestone 4b: the class's own
/// starting weapon in the level, none, or one of the real weapons), passive mode, aggression, spawn and clear. It edits
/// <see cref="PlayMode.Roster"/> and follows it when the keys change it.
/// </summary>
public partial class SparringPanel : PanelContainer
{
    /// <summary>The weapon choice that gives a partner its class's own starting weapon (<see cref="SparringSettings.Weapon"/> null).</summary>
    public const string OwnWeapon = "its own weapon";

    private readonly OptionButton _classes = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly OptionButton _weapons = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly CheckBox _passive = new() { Text = "Passive (stands and blocks, never attacks)" };
    private readonly HSlider _aggression = new() { MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(200, 0) };
    private readonly Label _aggressionValue = new();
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
        var box = new VBoxContainer();
        AddChild(box);
        box.AddChild(new Label { Text = "Sparring partners" });
        box.AddChild(_classes);
        var weaponRow = new HBoxContainer();
        weaponRow.AddChild(new Label { Text = "Weapon" });
        weaponRow.AddChild(_weapons);
        box.AddChild(weaponRow);
        box.AddChild(_passive);
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = "Aggression" });
        row.AddChild(_aggression);
        row.AddChild(_aggressionValue);
        box.AddChild(row);
        var buttons = new HBoxContainer();
        var spawn = new Button { Text = "Spawn (G)" };
        var clear = new Button { Text = "Clear (X)" };
        buttons.AddChild(spawn);
        buttons.AddChild(clear);
        box.AddChild(buttons);
        box.AddChild(new Label { Text = "F10 closes" });

        // Mouse only: a focused control would also react to Play's Space (jump) and arrow keys (movement).
        foreach (var control in new Control[] { _classes, _weapons, _passive, _aggression, spawn, clear })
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
        spawn.Pressed += () => _play?.SpawnPartner();
        clear.Pressed += () => _play?.ClearPartners();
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
