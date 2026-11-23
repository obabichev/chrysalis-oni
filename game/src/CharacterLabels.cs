using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// L in Play (spec §3.3 Debug; the ruling "Labels"): above every character of the level world, its
/// <see cref="CharacterLabel"/> (name and team, what drives it, the script tasks stalled on it), drawn through walls on a canvas layer (never fogged; PinnedLabel),
/// following the character's interpolated position at a fixed size on screen. The texts change once per world tick.
/// </summary>
public sealed partial class CharacterLabels : Node3D
{
    /// <summary>How high above the feet a label floats (metres).</summary>
    public const float Height = 2.1f;

    private readonly Dictionary<Fighter, PinnedLabel> _labels = new();
    private readonly CanvasLayer _layer = new() { Name = GodotNames.Of("Labels"), Layer = 1 };
    private int _tick = -1;

    public override void _Ready() => AddChild(_layer);

    /// <summary>Places a label over every fighter of <paramref name="world"/> (null: none), with the frame's <paramref name="alpha"/>.</summary>
    public void Sync(LevelWorld? world, float alpha)
    {
        var fighters = world is not null && Visible ? world.Combat.Fighters : (IReadOnlyList<Fighter>)System.Array.Empty<Fighter>();
        foreach (var gone in _labels.Keys.Where(f => !fighters.Contains(f)).ToList())
        {
            _labels[gone].QueueFree();
            _labels.Remove(gone);
        }
        if (world is null || !Visible) return;
        bool newTick = world.Tick != _tick;
        _tick = world.Tick;
        foreach (var fighter in fighters)
        {
            if (!_labels.TryGetValue(fighter, out var label))
            {
                _labels[fighter] = label = new PinnedLabel(21, fighter == world.Player ? new Color(1, 0.85f, 0.2f) : Colors.White) { Above = true };
                _layer.AddChild(label);
                newTick = true;
            }
            if (newTick) label.Text = CharacterLabel.Text(world, fighter);
            var feet = OniSpace.ToEngine(fighter.Controller.InterpolatedPosition(alpha));
            label.Place(new Vector3(feet.X, feet.Y + Height, feet.Z));
        }
    }
}
