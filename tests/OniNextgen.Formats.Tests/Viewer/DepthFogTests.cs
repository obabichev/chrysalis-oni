using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>The original's depth fog in distances and Godot's fog fitted to it (docs/formats/environment.md "Fog and draw distance").</summary>
public class DepthFogTests(ITestOutputHelper output)
{
    /// <summary>The fog each vanilla level's <c>main</c> sets (start, end, far plane), plus the scripted changes of levels 2, 13 and 19.</summary>
    public static readonly (string Where, float Start, float End, float Far)[] LevelFogs =
    {
        ("L1 warehouse", 0.99f, 1, 5000), ("L2 manplant", 0.98f, 1, 5000), ("L2 outro", 0.92f, 0.999f, 5000),
        ("L3 lab", 0.99f, 1, 5000), ("L4 airport", 0.995f, 1, 4000), ("L6 airport III", 0.99f, 1, 5000),
        ("L8 tctf", 0.995f, 1, 5000), ("L9 power", 0.99f, 1, 3000), ("L10 power II", 0.99f, 1, 2500),
        ("L11 state", 0.99f, 1, 3000), ("L12 roof", 0.975f, 1, 900), ("L12 outro", 0.975f, 1, 500),
        ("L13 dream lab", 0.995f, 1, 2000), ("L13 closing in", 0.8f, 1, 2000), ("L13 at 75", 0.95f, 1, 75),
        ("L14 neuro", 0.985f, 1, 4000), ("L18 tctf II", 0.995f, 1, 5000), ("L19 compound", 0.985f, 1, 1000),
        ("L19 intro", 0.985f, 1, 10000), ("engine default", 0.975f, 1, 10000),
    };

    [Fact]
    public void The_screen_depth_runs_from_the_near_to_the_far_plane_and_back()
    {
        Assert.Equal(-1f, DepthFog.Depth(DepthFog.NearPlane, 5000), 5);
        Assert.Equal(1f, DepthFog.Depth(5000, 5000), 5);
        foreach (float d in new[] { 3f, 50, 370, 1234, 4999 })
            Assert.Equal(d, DepthFog.Distance(DepthFog.Depth(d, 5000), 5000), d * 1e-3f);
        Assert.Equal(DepthFog.NearPlane, DepthFog.Distance(-2, 5000));
        Assert.True(float.IsPositiveInfinity(DepthFog.Distance(1.01f, 5000)));
    }

    [Fact]
    public void Level_1s_fog_starts_37_metres_out_is_half_at_69_and_full_at_the_far_plane()
    {
        // gl_fog_start .99, end 1, gs_farclipplane_set 5000 (warehouse_main.bsl).
        Assert.Equal(370.5f, DepthFog.Distance(0.99f, 5000), 0.5f);
        Assert.Equal(0f, DepthFog.Amount(370, 0.99f, 1, 5000));
        Assert.Equal(0.5f, DepthFog.Amount(689.9f, 0.99f, 1, 5000), 2);
        Assert.Equal(1f, DepthFog.Amount(5000, 0.99f, 1, 5000), 4);
        // The engine's defaults before any script: 0.975 → 1 with the far plane at 10000.
        Assert.Equal(157.5f, DepthFog.Distance(0.975f, 10000), 0.5f);
    }

    [Fact]
    public void Godots_fitted_fog_stays_close_to_the_original_curve_for_every_level()
    {
        foreach (var (where, start, end, far) in LevelFogs)
        {
            var look = DepthFog.Look(new FogState(new Vector3(0.15f), start, end, far), FogMode.Original, 1);
            var modern = DepthFog.Look(new FogState(new Vector3(0.15f), start, end, far), FogMode.Modern, 1);
            float worst = 0, worstModern = 0, at = 0;
            for (int i = 0; i <= 400; i++)
            {
                float d = DepthFog.NearPlane + (far - DepthFog.NearPlane) * i / 400f;
                float difference = DepthFog.ScreenDifference(d, look, start, end);
                if (difference > worst) (worst, at) = (difference, d);
                worstModern = MathF.Max(worstModern, DepthFog.ScreenDifference(d, modern, start, end));
            }
            output.WriteLine($"| {where} | {start} | {end} | {far:0} | {look.Begin:0} | {DepthFog.Distance(start + (end - start) / 2, far):0} | " +
                             $"{(end >= 1 ? far : DepthFog.Distance(end, far)):0} | {look.End:0} | {look.Curve:0.000} | {worst:0.00} at {at:0} | {worstModern:0.00} |");
            Assert.True(look.Enabled);
            Assert.Equal(far, look.Far);
            Assert.Equal(DepthFog.Distance(start, far), look.Begin, look.Begin * 1e-4f);
            Assert.True(worst < 0.22f, $"{where}: {worst}");   // measured 0.10–0.21 (sampled every range/400, the onset by its own test)
            Assert.True(worst < worstModern, $"{where}: the fit {worst} is no better than Godot's own curve {worstModern}");
        }
    }

    /// <summary>How much darker than unfogged a surface at <paramref name="distance"/> shows toward black fog (0–1).</summary>
    private static float ShownDrop(float distance, FogLook look) => 1 - MathF.Pow(MathF.Max(0, 1 - DepthFog.GodotAmount(distance, look)), 1 / DepthFog.Gamma);

    [Fact]
    public void The_fog_sets_in_as_gently_as_the_originals_just_past_its_start()
    {
        // Review I1: a curve exponent far below 0.5 jumps in within centimetres of the start, a line that moves with the camera.
        foreach (var (where, start, end, far) in LevelFogs)
        {
            var look = DepthFog.Look(new FogState(Vector3.Zero, start, end, far), FogMode.Original, 1);
            foreach (float past in new[] { 0.01f, 0.1f, 1f, 10f })
            {
                float d = look.Begin + past, ours = ShownDrop(d, look), original = DepthFog.Amount(d, start, end, far);
                Assert.True(ours <= 2 * original + 0.005f, $"{where}, {past} units past the start: ours {ours:0.0000}, the original {original:0.0000}");
            }
        }
    }

    [Theory]
    [InlineData("L13 fadefog", 0.995f, 0.8f, 1f, 2000f, 45)]
    [InlineData("L13 murofog", 0.8f, 0.95f, 1f, 2000f, 12)]
    [InlineData("L13 laser_cutscene_fog", 0.95f, 0.995f, 1f, 2000f, 45)]
    [InlineData("L2 outro", 0.98f, 0.92f, 0.999f, 5000f, 60)]
    public void A_scripted_fog_ramp_moves_the_drawn_fog_as_smoothly_as_the_original(string where, float from, float to, float end, float far, int ticks)
    {
        // Review I2: the fit must be continuous in its inputs, or a ramp refitted each tick pops. A pop is a tick whose
        // change stands out from its neighbours' (a second difference), where the original's does not; ours may move at
        // another rate than the original (the curves differ), but smoothly. Ticks where ours is (nearly) full fog are
        // skipped: reaching full fog is a natural bend, not a pop.
        var distances = new[] { 30f, 50f, 100f, 200f, 300f, 500f, 1000f, 1500f }.Where(d => d < far).ToArray();
        var ours = new float[ticks + 1, distances.Length];
        var original = new float[ticks + 1, distances.Length];
        for (int t = 0; t <= ticks; t++)
        {
            float startNow = from + (to - from) * t / ticks;
            var look = DepthFog.Look(new FogState(Vector3.Zero, startNow, end, far), FogMode.Original, 1);
            for (int j = 0; j < distances.Length; j++)
            {
                ours[t, j] = ShownDrop(distances[j], look);
                original[t, j] = DepthFog.Amount(distances[j], startNow, end, far);
            }
        }
        float worst = 0;
        for (int t = 1; t < ticks; t++)
            for (int j = 0; j < distances.Length; j++)
            {
                if (ours[t - 1, j] > 0.99f || ours[t, j] > 0.99f || ours[t + 1, j] > 0.99f) continue;
                float bend = MathF.Abs(ours[t + 1, j] - 2 * ours[t, j] + ours[t - 1, j]);
                float originalBend = MathF.Abs(original[t + 1, j] - 2 * original[t, j] + original[t - 1, j]);
                worst = MathF.Max(worst, bend - originalBend);
                Assert.True(bend <= originalBend + 0.03f, $"{where} tick {t} at {distances[j]}: ours bends {bend:0.000}, the original {originalBend:0.000}");
            }
        output.WriteLine($"{where}: largest extra bend {worst:0.000}");
    }

    [Fact]
    public void An_end_short_of_one_stops_the_fog_there_and_an_end_past_it_never_fills()
    {
        // Level 2's outro: end .999 → full fog before the far plane.
        var outro = DepthFog.Look(new FogState(Vector3.Zero, 0.92f, 0.999f, 5000), FogMode.Modern, 1);
        Assert.Equal(DepthFog.Distance(0.999f, 5000), outro.End, 1);
        Assert.True(outro.End < 5000);
        Assert.Equal(1f, outro.Density, 4);
        var fitted = DepthFog.Look(new FogState(Vector3.Zero, 0.92f, 0.999f, 5000), FogMode.Original, 1);
        Assert.Equal(1f, fitted.Density, 4);
        Assert.True(DepthFog.ScreenDifference(3000, fitted, 0.92f, 0.999f) < 0.05f);   // past the end: (almost) all fog
        // An end above 1 is never reached this side of the far plane: the fog stops short of full there.
        var thin = DepthFog.Look(new FogState(Vector3.Zero, 0.99f, 1.01f, 5000), FogMode.Modern, 1);
        Assert.Equal(5000f, thin.End);
        Assert.Equal(0.5f, thin.Density, 3);
        // A start past the far plane's depth: no fog.
        Assert.Equal(0f, DepthFog.Look(new FogState(Vector3.Zero, 1.2f, 1.3f, 5000), FogMode.Original, 1).Density);
    }

    [Fact]
    public void Off_draws_no_fog_and_the_draw_distance_moves_everything_out()
    {
        var fog = new FogState(new Vector3(0.15f, 0.2f, 0.3f), 0.99f, 1, 5000);
        Assert.False(DepthFog.Look(fog, FogMode.Off, 1).Enabled);
        Assert.Equal(20000f, DepthFog.Look(fog, FogMode.Off, 1).Far);   // no fog hides the far plane: as far as the setting goes (review M5)
        var one = DepthFog.Look(fog, FogMode.Original, 1);
        var two = DepthFog.Look(fog, FogMode.Original, 2);
        Assert.Equal((0.15f, 0.2f, 0.3f), (one.Red, one.Green, one.Blue));
        Assert.Equal(10000f, two.Far);
        Assert.Equal(one.Begin * 2, two.Begin, 2);
        Assert.Equal(one.End * 2, two.End, 2);
        Assert.Equal(one.Curve, two.Curve);
        Assert.Equal(20000f, DepthFog.Look(fog, FogMode.Original, 9).Far);   // at most 4 ×
        Assert.Equal(5000f, DepthFog.Look(fog, FogMode.Original, float.NaN).Far);
    }

    [Fact]
    public void The_settings_and_developer_keys_cycle_and_parse()
    {
        Assert.Equal(FogMode.Original, DepthFog.ParseMode(null));
        Assert.Equal(FogMode.Original, DepthFog.ParseMode("rubbish"));
        Assert.Equal(FogMode.Modern, DepthFog.ParseMode(" Modern"));
        Assert.Equal(FogMode.Off, DepthFog.ParseMode("off"));
        foreach (var mode in new[] { FogMode.Original, FogMode.Modern, FogMode.Off })
            Assert.Equal(mode, DepthFog.ParseMode(DepthFog.ModeName(mode)));
        Assert.Equal(new[] { FogMode.Modern, FogMode.Off, FogMode.Original },
            new[] { DepthFog.Next(FogMode.Original), DepthFog.Next(FogMode.Modern), DepthFog.Next(FogMode.Off) });
        Assert.Equal(new[] { 2f, 4f, 1f }, new[] { DepthFog.NextDrawDistance(1), DepthFog.NextDrawDistance(2), DepthFog.NextDrawDistance(4) });
        Assert.Equal(1f, DepthFog.ClampDrawDistance(double.NaN));
        Assert.Equal(1f, DepthFog.ClampDrawDistance(0.5));
        Assert.Equal(4f, DepthFog.ClampDrawDistance(10));
    }

    [Fact]
    public void A_script_that_moves_the_far_plane_and_closes_the_fog_in_mid_level_moves_the_look()
    {
        // Level 13's dream (dream_lab_cutscene.bsl): far plane 2000, the fog closes in to .8 over 45 ticks, then the far plane drops to 75.
        var world = LevelWorlds.Box(
            "func void main(void) { gl_fog_red = 0; gl_fog_green = 0; gl_fog_blue = 0; gl_fog_start = .995; gs_farclipplane_set 2000\n" +
            "sleep 10\ngl_fog_start_changeto .8 45\nsleep 60\ngs_farclipplane_set 75\n}");
        world.Start();
        var before = DepthFog.Look(world.Fog, FogMode.Original, 1);
        Assert.Equal(2000f, before.Far);
        Assert.Equal(DepthFog.Distance(0.995f, 2000), before.Begin, 1);
        for (int i = 0; i < 10 + 45; i++) world.Step();
        var closed = DepthFog.Look(world.Fog, FogMode.Original, 1);
        Assert.Equal(0.8f, world.Fog.Start, 4);
        Assert.True(closed.Begin < 25, $"{closed.Begin}");   // the fog now starts 2 m out
        for (int i = 0; i < 20; i++) world.Step();
        Assert.Equal(75f, DepthFog.Look(world.Fog, FogMode.Original, 1).Far);
        Assert.Equal(0, world.Log.Errors);
    }
}
