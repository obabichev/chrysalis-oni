using System;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' background (the ruling "Menu look and background"; ours, drawn by code, no level render): a dark blue
/// vertical gradient over the whole window, a faint grid drifting slowly up and to the left, fine scanlines, and a soft
/// bright band sweeping down every <see cref="SweepSeconds"/>. Redrawn every frame only while visible.
/// </summary>
public sealed partial class MenuBackground : Control
{
    public const float GridSpacing = 64, DriftPerSecond = 6, SweepSeconds = 9;

    private static readonly Color Top = new("01040b"), Bottom = new("0a1a36"), Grid = new Color("6699ee") with { A = 0.06f };

    private double _time;

    /// <summary>The canvas's scale (window pixels per virtual pixel): the grid and the band scale with the menus.</summary>
    public float UiScale { get; set; } = 1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        DrawPolygon(new[] { Vector2.Zero, new Vector2(size.X, 0), size, new Vector2(0, size.Y) }, new[] { Top, Top, Bottom, Bottom });

        float spacing = GridSpacing * UiScale, drift = (float)(_time * DriftPerSecond * UiScale % spacing);
        int columns = (int)(size.X / spacing) + 2, rows = (int)(size.Y / spacing) + 2;
        var grid = new Vector2[2 * (columns + rows)];
        int n = 0;
        for (int i = 0; i < columns; i++)
        {
            float x = MathF.Round(i * spacing - drift);
            grid[n++] = new Vector2(x, 0);
            grid[n++] = new Vector2(x, size.Y);
        }
        for (int j = 0; j < rows; j++)
        {
            float y = MathF.Round(j * spacing - drift);
            grid[n++] = new Vector2(0, y);
            grid[n++] = new Vector2(size.X, y);
        }
        DrawMultiline(grid, Grid, 1);

        // Scanlines: a dark line every third pixel row.
        int lines = (int)(size.Y / 3) + 1;
        var scan = new Vector2[2 * lines];
        for (int k = 0; k < lines; k++)
        {
            scan[2 * k] = new Vector2(0, k * 3 + 0.5f);
            scan[2 * k + 1] = new Vector2(size.X, k * 3 + 0.5f);
        }
        DrawMultiline(scan, new Color(0, 0, 0, 0.18f), 1);

        // The sweep: a soft band (transparent, faint blue, transparent) moving down the window.
        float band = 140 * UiScale, at = (float)(_time % SweepSeconds / SweepSeconds) * (size.Y + 2 * band) - band;
        var clear = new Color(0.4f, 0.6f, 0.93f, 0);
        var lit = clear with { A = 0.045f };
        DrawPolygon(new[] { new Vector2(0, at), new Vector2(size.X, at), new Vector2(size.X, at + band / 2), new Vector2(0, at + band / 2) },
            new[] { clear, clear, lit, lit });
        DrawPolygon(new[] { new Vector2(0, at + band / 2), new Vector2(size.X, at + band / 2), new Vector2(size.X, at + band), new Vector2(0, at + band) },
            new[] { lit, lit, clear, clear });
    }
}
