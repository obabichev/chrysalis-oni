using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Container;

namespace OniNextgen.Game;

public sealed record LevelEntry(int Number, string Name);

/// <summary>The start screen: a Levels / Characters mode switch and the levels of the open data folder.</summary>
public partial class LevelPicker : PanelContainer
{
    private readonly Label _title = new() { Text = "Reading levels…" };
    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill };

    public event Action<int>? LevelChosen;

    /// <summary>Play: load the level and control Konoko from its player start (milestone 3).</summary>
    public event Action<int>? PlayChosen;
    public event Action? ChangeFolderRequested;
    public event Action? CharactersRequested;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(560, 600);
        SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.Minsize);

        var box = new VBoxContainer();
        AddChild(box);
        var modes = new HBoxContainer();
        box.AddChild(modes);
        modes.AddChild(new Button { Text = "Levels", ToggleMode = true, ButtonPressed = true, Disabled = true });
        var characters = new Button { Text = "Characters" };
        characters.Pressed += () => CharactersRequested?.Invoke();
        modes.AddChild(characters);
        box.AddChild(_title);
        box.AddChild(_list);
        _list.ItemActivated += index => Choose((int)index);

        var buttons = new HBoxContainer();
        box.AddChild(buttons);
        var open = new Button { Text = "Open level" };
        open.Pressed += () =>
        {
            var selected = _list.GetSelectedItems();
            if (selected.Length > 0) Choose(selected[0]);
        };
        buttons.AddChild(open);
        var play = new Button { Text = "Play" };
        play.Pressed += () =>
        {
            var selected = _list.GetSelectedItems();
            if (selected.Length > 0) PlayChosen?.Invoke(_list.GetItemMetadata(selected[0]).AsInt32());
        };
        buttons.AddChild(play);
        var folder = new Button { Text = "Change data folder…" };
        folder.Pressed += () => ChangeFolderRequested?.Invoke();
        buttons.AddChild(folder);
    }

    public void ShowReading(DataEdition edition)
    {
        _title.Text = $"Reading levels ({edition})…";
        _list.Clear();
        Show();
    }

    public void ShowNoFolder()
    {
        _title.Text = "No data folder chosen — use “Change data folder…”";
        _list.Clear();
        Show();
    }

    public void SetLevels(IReadOnlyList<LevelEntry> levels, DataEdition edition)
    {
        _title.Text = $"Choose a level ({edition}): Enter or double-click flies through it, Play controls Konoko";
        _list.Clear();
        foreach (var level in levels)
        {
            int index = _list.AddItem($"Level {level.Number,2}   {level.Name}");
            _list.SetItemMetadata(index, level.Number);
        }
        if (levels.Count > 0)
        {
            _list.Select(0);
            _list.GrabFocus();
        }
    }

    private void Choose(int index) => LevelChosen?.Invoke(_list.GetItemMetadata(index).AsInt32());
}
