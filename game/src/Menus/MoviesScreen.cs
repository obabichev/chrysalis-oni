using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Movies (milestone 6, spec Done-when 6; the ruling "Movies"): the data's videos and the openings of the levels reached
/// (<see cref="MovieCatalog"/>), named with our own titles (the prologue and the epilogue; "Warehouse: the opening"),
/// the kind of each at the right. Choosing one raises <see cref="Chosen"/>; a level opening returns here when it is over
/// or on Esc, a video when it ends or on any key. Back returns to the main menu.
/// </summary>
public sealed partial class MoviesScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 7;

    private readonly IReadOnlyList<MovieEntry> _movies;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The id of the entry to focus (the one just played), or null for the first.</param>
    public MoviesScreen(IReadOnlyList<MovieEntry> movies, string? focus = null)
    {
        _movies = movies;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_movies[index]);
        Fill();
        int at = movies.ToList().FindIndex(m => m.Id == focus);
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The entry to play.</summary>
    public event Action<MovieEntry>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("movies");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Ready()
    {
        base._Ready();
        if (_focus is not null) _list.EnsureVisible(_focus);
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("movies.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string hint = Strings.Get(_movies.Count == 0 ? "movies.none" : "movies.hint");
        int size = UiSkin.FitSize(hint, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 68) * s, hint, size, UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _movies.Select(m => (Title(m), (string?)Detail(m), true)).ToList();

    /// <summary>Our title of an entry: the prologue, the epilogue, or the level's title with "the opening".</summary>
    public static string Title(MovieEntry movie) =>
        movie.Level is { } level ? Strings.Format(movie.TitleKey, SlotText.LevelTitle(level)) : Strings.Get(movie.TitleKey);

    private static string Detail(MovieEntry movie) =>
        movie.Level is { } level ? Strings.Format("movies.scene", level) : Strings.Get("movies.video");
}
