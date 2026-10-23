using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The BNV rooms, grids and ghost-quad connections of levels 1–4 against the survey oracles (ai.md §8).</summary>
public class NavigationRealDataTests(ITestOutputHelper output)
{
    private static readonly Dictionary<int, (int Bnvs, int Cells, int Adjacencies)> Oracles = new()
    {
        [1] = (240, 385_714, 528),
        [2] = (70, 97_792, 138),
        [3] = (286, 529_808, 691),
        [4] = (167, 481_231, 440),
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Levels_1_to_4_decode_to_the_survey_counts()
    {
        var ae = new Dictionary<int, LevelNavigation>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var (level, oracle) in Oracles)
            {
                var nav = Read(data, level);
                var kinds = nav.Connections.GroupBy(c => c.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
                output.WriteLine($"{set} level {level}: {nav.Rooms.Count} rooms ({nav.Rooms.Count(r => r.IsStairs)} stairs), " +
                                 $"{nav.CellCount} cells, {nav.Connections.Count} connections ({string.Join(", ", kinds)})");
                Assert.Equal(oracle.Bnvs, nav.Rooms.Count);
                Assert.Equal(oracle.Cells, nav.CellCount);
                Assert.Equal(oracle.Adjacencies, nav.Connections.Count);

                foreach (var room in nav.Rooms)
                {
                    Assert.True((room.Flags & BnvFlags.Room) != 0);
                    if (room.Grid is not { } grid)
                    {
                        // Only level 4 has a grid-less room: Room | SimplePathfinding.
                        Assert.Equal(4, level);
                        Assert.Equal(BnvFlags.Room | BnvFlags.SimplePathfinding, room.Flags);
                        continue;
                    }
                    Assert.Equal(4f, grid.CellSize);
                    // The grid covers the box with two cells to spare on each side: floor(extent / 4) + 1 + 2 × 2.
                    Assert.Equal((int)((room.Max.X - room.Min.X) / 4) + 5, grid.Width);
                    Assert.Equal((int)((room.Max.Z - room.Min.Z) / 4) + 5, grid.Depth);
                    Assert.Equal(room.Min.X - 8, grid.Origin.X);
                    Assert.Equal(room.Min.Z - 8, grid.Origin.Y);
                    Assert.All(grid.Cells, c => Assert.True((int)c < NavCells.TypeCount));
                    Assert.Equal(room.IsStairs, room.StairPlane != default);
                }
                Assert.Equal(level == 4 ? 1 : 0, nav.Rooms.Count(r => r.Grid is null));

                // Connections stay inside the level and almost all come in pairs through the same quad.
                var pairs = nav.Connections.Select(c => (c.From, c.To, c.Quad)).ToHashSet();
                int unpaired = nav.Connections.Count(c => !pairs.Contains((c.To, c.From, c.Quad)));
                output.WriteLine($"  {unpaired} connections without a reverse through the same quad");
                Assert.True(unpaired <= nav.Connections.Count / 50);
                Assert.All(nav.Connections, c => Assert.NotEqual(c.From, c.To));

                if (set == "ae") ae[level] = nav;
                else Assert.Equal(Fingerprint(ae[level]), Fingerprint(nav));    // AE = vanilla
            }
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Level_1_first_room_matches_the_dump()
    {
        var (_, folder) = RealData.DataSets().First(d => d.Set == "ae");
        using var data = GameData.Open(folder);
        var room = Read(data, 1).Rooms[0];
        var grid = room.Grid!;
        Assert.Equal((59, 61), (grid.Width, grid.Depth));
        Assert.Equal(new System.Numerics.Vector3(-502, 0, -675), room.Min);
        Assert.Equal(new System.Numerics.Vector2(-510, -683), grid.Origin);
        Assert.Equal(BnvFlags.Room, room.Flags);
    }

    private static LevelNavigation Read(GameData data, int level)
    {
        using var files = data.OpenLevel(level);
        return NavigationLoader.Read(files, LevelLoader.ReadEnvironment(files));
    }

    private static string Fingerprint(LevelNavigation nav)
    {
        var hash = new HashCode();
        foreach (var room in nav.Rooms)
        {
            hash.Add(room.Flags);
            hash.Add(room.Min);
            hash.Add(room.Max);
            foreach (var c in room.Grid?.Cells ?? Array.Empty<NavCellType>()) hash.Add(c);
        }
        foreach (var c in nav.Connections) hash.Add((c.From, c.To, c.Quad, c.Kind));
        return $"{nav.Rooms.Count}/{nav.Connections.Count}/{hash.ToHashCode()}";
    }
}
