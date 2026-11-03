namespace OniNextgen.Simulation.Presentation;

/// <summary>An arc of a dial from <see cref="Start"/> to <see cref="End"/> degrees (screen angles: 0° right, 90° down).</summary>
public readonly record struct ArcSpan(float Start, float End)
{
    public float Sweep => End - Start;
    public bool Empty => MathF.Abs(End - Start) < 1e-3f;
}

/// <summary>
/// The geometry and timing of the original's two HUD dials (docs/formats/hud.md §2), as pure functions on the 128 × 128
/// reference dial (radii in reference pixels around its centre, angles in screen degrees: 0° = right, 90° = down, so
/// increasing angles run clockwise). The presentation scales the reference by R-HudScale.
/// </summary>
public static class HudDial
{
    /// <summary>The reference dial's size and the margin from the screen's side edge (reference pixels).</summary>
    public const float Size = 128, Margin = 10;

    // Weapon dial (bottom-left in the original).
    public const float RoundsInner = 30, RoundsOuter = 44, RoundsStart = 15, RoundsSweep = 330;
    public const float SparesInner = 51.5f, SparesOuter = 64, SpareSweep = 15;
    public const float CompassInner = 46, CompassOuter = 50;
    public const float ArrowOffset = 36.5f, ArrowSize = 12, IconSize = 54;

    /// <summary>The spare clips (cells) marks shown at most.</summary>
    public const int SpareMarks = 6;

    // Health dial (bottom-right).
    public const float HealthInner = 40, HealthOuter = 50, OverhealthOuter = 55, HealthStart = 180, HealthSweep = 270;
    public const float OverhealthStart = -90, OverhealthSweep = 80;
    public const float PowerInner = 51, PowerOuter = 63;
    public const float HitInner = 30, HitOuter = 37;

    /// <summary>The hypo marks shown at most.</summary>
    public const int HypoMarks = 6;

    /// <summary>The six hypo segments (lower left), first to last.</summary>
    public static readonly IReadOnlyList<ArcSpan> HypoSegments = new ArcSpan[]
    {
        new(92, 103), new(107, 118), new(123, 133), new(137, 148), new(152, 163), new(167, 179),
    };

    public static readonly ArcSpan Shield = new(2, 89), Invisibility = new(-2, -89);

    /// <summary>The shield's arc for shield / full: from just below 3 o'clock clockwise toward 6 o'clock.</summary>
    public static ArcSpan ShieldArc(float fraction) => new(Shield.Start, Shield.Start + (Shield.End - Shield.Start) * Math.Clamp(fraction, 0, 1));

    /// <summary>The cloak's arc for remaining / full: from just above 3 o'clock counter-clockwise toward 12 o'clock.</summary>
    public static ArcSpan InvisibilityArc(float fraction) =>
        new(Invisibility.Start, Invisibility.Start + (Invisibility.End - Invisibility.Start) * Math.Clamp(fraction, 0, 1));

    /// <summary>The hit quadrants around the dial's centre: right, below, left, above (index = <see cref="HitQuadrant"/>).</summary>
    public static readonly IReadOnlyList<ArcSpan> HitQuadrants = new ArcSpan[] { new(-45, 45), new(45, 135), new(135, 225), new(225, 315) };

    /// <summary>The compass arc's half-width far away (degrees) and the distance difference that shows the up/down arrow (units).</summary>
    public const float CompassMinHalfWidth = 20, ArrowHeight = 10;

    /// <summary>The fraction of maximum health below which the health arc pulses.</summary>
    public const float LowHealth = 0.3f;

    /// <summary>The magazine arc: clockwise from 15° (just below 3 o'clock) over 330° × rounds / magazine.</summary>
    public static ArcSpan Rounds(int rounds, int magazine) =>
        new(RoundsStart, RoundsStart + RoundsSweep * Math.Clamp(magazine > 0 ? rounds / (float)magazine : 0, 0, 1));

    /// <summary>The <paramref name="index"/>th spare mark (0–5): ballistic clips from 9 o'clock up, energy cells from 9 o'clock down.</summary>
    public static ArcSpan Spare(int index, bool cells) => cells
        ? new(180 - SpareSweep * index, 180 - SpareSweep * (index + 1))
        : new(180 + SpareSweep * index, 180 + SpareSweep * (index + 1));

    /// <summary>The health arc for health / maximum: from 9 o'clock counter-clockwise (down, right, up) over 270°.</summary>
    public static ArcSpan Health(float fraction) => new(HealthStart, HealthStart - HealthSweep * Math.Clamp(fraction, 0, 1));

    /// <summary>Over-health (health / maximum above 1, at most 2): from 12 o'clock counter-clockwise over 80° × the excess.</summary>
    public static ArcSpan Overhealth(float fraction) =>
        new(OverhealthStart, OverhealthStart - OverhealthSweep * Math.Clamp(fraction - 1, 0, 1));

    /// <summary>
    /// The part of the health arcs between two health fractions (the fore- and after-shadows): on the main arc for the part
    /// below 1, on the over-health arc for the part above; empty spans where none.
    /// </summary>
    public static (ArcSpan Main, ArcSpan Over) Between(float from, float to)
    {
        float lo = MathF.Min(from, to), hi = MathF.Max(from, to);
        var main = lo < 1 ? new ArcSpan(Health(lo).End, Health(MathF.Min(hi, 1)).End) : default;
        var over = hi > 1 ? new ArcSpan(Overhealth(MathF.Max(lo, 1)).End, Overhealth(hi).End) : default;
        return (main, over);
    }

    /// <summary>
    /// The compass arc's half-width (degrees) at <paramref name="distance"/> from the target: 20° from
    /// <paramref name="setDistance"/> (her distance when the target was set) on, widening as 90° × (1 − d² / d₀²) as she
    /// nears, the full circle within <paramref name="minDistance"/> (the target's own distance).
    /// </summary>
    public static float CompassHalfWidth(float distance, float setDistance, float minDistance)
    {
        if (distance <= minDistance) return 180;
        if (setDistance <= 0 || distance >= setDistance) return CompassMinHalfWidth;
        float ratio = distance / setDistance;
        return MathF.Max(CompassMinHalfWidth, 90 * (1 - ratio * ratio));
    }

    /// <summary>The screen angle of a bearing relative to the view (degrees, positive = to the right): ahead is up (−90°).</summary>
    public static float ScreenAngle(float relativeDegrees) => -90 + relativeDegrees;

    /// <summary>The hit quadrant (index into <see cref="HitQuadrants"/>) of an attacker at a bearing relative to the view (ahead = up).</summary>
    public static int HitQuadrant(float relativeDegrees)
    {
        float angle = ((ScreenAngle(relativeDegrees) + 45) % 360 + 360) % 360;
        return (int)(angle / 90) % 4;
    }

    /// <summary>A hit quadrant's alpha (0–255) after it lit: 255, falling by 3 every tick (gone after 85 ticks).</summary>
    public static int HitAlpha(int ticksSince) => ticksSince < 0 ? 0 : Math.Max(0, 255 - 3 * ticksSince);

    /// <summary>A flashing element's alpha (0–1): e^(−0.03 · (ticks mod 60)), a one-second sawtooth.</summary>
    public static float FlashAlpha(int tick) => MathF.Exp(-0.03f * (((tick % 60) + 60) % 60));

    /// <summary>
    /// The health arc's brightness (0–1) below <see cref="LowHealth"/>: it dims rhythmically, the period (40–140 ticks),
    /// the dip (40–75 ticks) and its depth (0.5–0.3) lerped by (health / maximum) / 0.3; 1 above.
    /// </summary>
    public static float LowHealthAlpha(float fraction, int tick)
    {
        if (fraction >= LowHealth || fraction <= 0) return 1;
        float k = fraction / LowHealth;
        int period = (int)MathF.Round(40 + 100 * k), dip = (int)MathF.Round(40 + 35 * k);
        float depth = 0.5f - 0.2f * k;
        int t = ((tick % period) + period) % period;
        return t >= dip ? 1 : 1 - depth * MathF.Sin(MathF.PI * t / dip);
    }

    /// <summary>The countdown at the health dial's centre: m:ss, m:ss.t under 10 s (ticks at 60 per second, rounded up).</summary>
    public static string Timer(int ticksLeft)
    {
        ticksLeft = Math.Max(0, ticksLeft);
        int tenths = (ticksLeft + 5) / 6;
        if (tenths < 100) return $"0:{tenths / 10:00}.{tenths % 10}";
        int seconds = (ticksLeft + 59) / 60;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>Whether the countdown shows this tick: blinking every 15 ticks under 20 s, 8 under 10 s, 4 under 5 s and at 0 (failed).</summary>
    public static bool TimerShown(int ticksLeft, int tick)
    {
        int every = ticksLeft <= 300 ? 4 : ticksLeft < 600 ? 8 : ticksLeft < 1200 ? 15 : 0;
        return every == 0 || tick / every % 2 == 0;
    }
}

/// <summary>
/// The health meter's moving parts (hud.md §2.2), stepped once per world tick: the after-shadow (the health just lost,
/// draining by maximum / 180 per tick, a full bar in 3 s) and the fore-shadow (the health a used hypo is still giving).
/// </summary>
public sealed class HealthMeter
{
    /// <summary>Ticks the after-shadow takes to drain a full bar.</summary>
    public const int DrainTicks = 180;

    private int _tick = int.MinValue;

    /// <summary>The health fraction shown (health / maximum, up to 2).</summary>
    public float Value { get; private set; }

    /// <summary>The after-shadow's fraction (≥ <see cref="Value"/>; equal when nothing drains).</summary>
    public float Shadow { get; private set; }

    /// <summary>The fore-shadow's fraction: <see cref="Value"/> + the pending hypo (≥ <see cref="Value"/>).</summary>
    public float Fore { get; private set; }

    /// <summary>Takes the fighter's state at world tick <paramref name="tick"/>; the shadow drains once for every tick since the last call (at most a full drain).</summary>
    public void Update(int tick, int health, int maxHealth, int pendingHypo, float maxFraction = 2)
    {
        float max = Math.Max(1, maxHealth);
        float value = Math.Clamp(health / max, 0, maxFraction);
        int steps = _tick == int.MinValue || tick < _tick ? 0 : Math.Min(tick - _tick, DrainTicks * 2);
        float shadow = _tick == int.MinValue || tick < _tick ? value : Shadow - steps / (float)DrainTicks;
        _tick = tick;
        Shadow = MathF.Max(value, shadow);
        Value = value;
        Fore = Math.Clamp((health + Math.Max(0, pendingHypo)) / max, value, maxFraction);
    }
}
