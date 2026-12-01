using System.Numerics;
using System.Runtime.CompilerServices;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The shipped levels against the spec's table (challenge spec §3).</summary>
public class ChallengeFilesTests
{
    internal static ChallengeLevel Read(string name) =>
        ChallengeParser.Parse(File.ReadAllText(RepoPath("game", "challenges", name + ".level")), name + ".level");

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private static float Size(ChallengeLevel level, Func<Vector3, float> axis) =>
        level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Max(s => axis(s.Max)) - level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Min(s => axis(s.Min));

    [Fact]
    public void The_arena_is_40_m_square_with_ten_waves_up_to_Muro_and_starts_her_unarmed()
    {
        var arena = Read("arena");
        Assert.Equal(("arena", 90, 1), (arena.Name, arena.Number, arena.HostLevel));
        Assert.Equal((400f, 400f), (Size(arena, v => v.X), Size(arena, v => v.Z)));
        Assert.Equal(new[] { 1, 2, 2, 3, 3, 2, 2, 3, 3, 1 }, arena.Waves.Select(w => w.Enemies.Count));
        Assert.Equal("muro_generic", Assert.Single(arena.Waves[9].Enemies).ClassName);
        Assert.Empty(arena.Items);
        Assert.Empty(arena.Restock);
        Assert.Contains(arena.Shapes, s => s.Kind == ChallengeShapeKind.Pillar);
        Assert.Contains(arena.Shapes, s => s.Kind == ChallengeShapeKind.Box);
        Assert.InRange(arena.Waves.SelectMany(w => w.Enemies).Count(e => e.Weapon is not null), 1, 3);   // guns are rare
    }

    [Fact]
    public void The_range_is_a_20_by_80_m_hall_with_weapons_laid_out_and_enemies_30_to_60_m_away()
    {
        var range = Read("range");
        Assert.Equal(("range", 91), (range.Name, range.Number));
        Assert.Equal((200f, 800f), (Size(range, v => v.X), Size(range, v => v.Z)));
        Assert.Equal(new[] { 2, 3, 2, 3, 3, 2, 3, 4 }, range.Waves.Select(w => w.Enemies.Count));
        Assert.InRange(range.Items.Where(i => i.Kind == ChallengeItemKind.Weapon).Select(i => i.Weapon).Distinct().Count(), 4, 6);
        Assert.Contains(range.Items, i => i.Kind == ChallengeItemKind.Ammo);
        Assert.Contains(range.Items, i => i.Kind == ChallengeItemKind.Cell);
        Assert.Contains(range.Restock, r => r.Kind == ChallengeItemKind.Ammo);
        Assert.Contains(range.Restock, r => r.Kind == ChallengeItemKind.Cell);
        // Every gunman is armed; each wave's hypo carrier is not, so it runs in and brings the hypo to her (the user, 2026-12-01).
        Assert.All(range.Waves.SelectMany(w => w.Enemies), e => Assert.Equal(e.Hypo, e.Weapon is null));
        Assert.Equal(new[] { "comguy_1", "comguy_2" }, range.Waves[0].Enemies.Select(e => e.ClassName));
        Assert.Equal(2, range.Waves[7].Enemies.Count(e => e.ClassName == "sniper_generic"));
        Assert.Equal(2, range.Waves[7].Enemies.Count(e => e.ClassName.StartsWith("tanker_", StringComparison.Ordinal)));
        foreach (var e in range.Waves.SelectMany(w => w.Enemies))
            Assert.InRange(Vector3.Distance(range.SpawnPoint(e.SpawnPoint).At, range.PlayerStart.At), 300f, 600f);
    }

    [Theory]
    [InlineData("arena")]
    [InlineData("range")]
    public void Every_wave_has_one_hypo_carrier_and_spawn_points_stand_clear_of_the_boxes(string name)
    {
        var level = Read(name);
        Assert.All(level.Waves, w => Assert.Single(w.Enemies, e => e.Hypo));
        foreach (var p in level.SpawnPoints.Append(level.PlayerStart))
            Assert.DoesNotContain(level.Shapes, s => s.Obstacle && p.At.X > s.Min.X - 8 && p.At.X < s.Max.X + 8 && p.At.Z > s.Min.Z - 8 && p.At.Z < s.Max.Z + 8);
    }
}
