using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-PlacedVolumes as pure logic for the sound player (sound.md §4): how loud each placed sound volume (OBJC SNDG)
/// plays for a listener, one update per world tick. A box plays its ambient while the listener is inside the box
/// (position + min…max, axis-aligned; no shipped volume is rotated), fading in over 120 ticks as 1 − ((t − 120)/120)²
/// and out as 1 − (t/120)² (a fade that turns back starts from the current volume); a sphere plays while the listener
/// is within the outer radius, at the distance factor between its two radii (feet × 3), the volume easing toward it by
/// at most 0.05 per update. Each result is multiplied by the object's volume; Godot plays one voice per ambient name
/// (two boxes of one ambient hand over without a restart: take the loudest).
/// </summary>
public sealed class PlacedVolumeMixer
{
    /// <summary>A box's fade length in ticks [L].</summary>
    public const int FadeTicks = 120;

    /// <summary>A sphere's largest volume change per update [L].</summary>
    public const float SphereEase = 0.05f;

    private readonly IReadOnlyList<PlacedSound> _placed;
    private readonly float[] _level;

    public PlacedVolumeMixer(IReadOnlyList<PlacedSound> placed)
    {
        _placed = placed;
        _level = new float[placed.Count];
    }

    /// <summary>
    /// One update for a listener at <paramref name="listener"/> (world units) on <paramref name="tick"/>: every volume
    /// that is audible now, with its volume (0–1 times the object's volume).
    /// </summary>
    public IReadOnlyList<(PlacedSound Sound, float Volume)> Step(Vector3 listener, int tick)
    {
        var audible = new List<(PlacedSound, float)>();
        for (int i = 0; i < _placed.Count; i++)
        {
            var p = _placed[i];
            if (p.Shape == SoundVolumeShape.Box)
            {
                bool inside = Inside(p, listener);
                float v = _level[i];
                if (inside && v < 1)
                {
                    // Fade in: the tick on the curve that gives the current volume, one tick on.
                    float t = FadeTicks - FadeTicks * MathF.Sqrt(1 - v) + 1;
                    _level[i] = t >= FadeTicks ? 1 : 1 - MathF.Pow((t - FadeTicks) / FadeTicks, 2);
                }
                else if (!inside && v > 0)
                {
                    float t = FadeTicks * MathF.Sqrt(1 - v) + 1;
                    _level[i] = t >= FadeTicks ? 0 : 1 - MathF.Pow(t / FadeTicks, 2);
                }
            }
            else
            {
                float target = SoundMath.DistanceFactor(Vector3.Distance(listener, p.Position), p.InnerRadius, p.OuterRadius);
                _level[i] += Math.Clamp(target - _level[i], -SphereEase, SphereEase);
            }
            if (_level[i] > 0) audible.Add((p, _level[i] * p.Volume));
        }
        return audible;
    }

    /// <summary>Whether a box volume holds the point.</summary>
    public static bool Inside(PlacedSound p, Vector3 point)
    {
        var min = p.Position + p.BoxMin;
        var max = p.Position + p.BoxMax;
        return point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y && point.Z >= min.Z && point.Z <= max.Z;
    }
}
