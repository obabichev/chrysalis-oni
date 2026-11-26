using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The switchable pieces of levels 1 and 2 against docs/formats/level-objects.md (§2.5, §5.1, §6, test oracles).</summary>
public class LevelPiecesRealDataTests
{
    private static IEnumerable<(string Set, int Number, Level Level, EnvironmentSource Env, LevelObjects Objects)> Levels(params int[] numbers)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in numbers)
            {
                var level = LevelLoader.Load(data, n, new LoadOptions { Strict = true });
                using var files = data.OpenLevel(n);
                yield return (set, n, level, LevelLoader.ReadEnvironment(files), LevelObjectsLoader.Load(files));
            }
        }
    }

    private static string TextureOf(Level level, EnvironmentSource env, int quad) =>
        level.TextureNames[env.Data.QuadTextures[quad]]!["TXMP".Length..];

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Door_pieces_hold_each_doors_quads()
    {
        foreach (var (_, n, level, _, objects) in Levels(1, 2))
        {
            var doors = level.Pieces.All.Where(p => p.Key.Kind == PieceKind.Door).ToList();
            Assert.Equal(n == 1 ? (97, 786) : (27, 218), (doors.Count, doors.Sum(d => d.Quads.Length)));
            Assert.Equal(objects.Doors.Select(d => (int)d.Object.ObjectId).OrderBy(i => i), doors.Select(d => d.Key.Id));
            var onoa = objects.ObjectQuads.Where(q => q.ObjectType == 3).ToDictionary(q => q.ObjectId, q => q.Quads.OrderBy(i => i).ToArray());
            Assert.All(doors, d => Assert.Equal(onoa[d.Key.Id], d.Quads));
            if (n == 1)
                Assert.All(objects.Doors, d => Assert.Equal(d.Object.Flags.HasFlag(DoorFlags.DoubleDoor) ? 12 : 6,
                    level.Pieces[new PieceKey(PieceKind.Door, (int)d.Object.ObjectId)]!.Quads.Length));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Groups_and_glass_panes()
    {
        foreach (var (_, n, level, env, _) in Levels(1, 2))
        {
            var pieces = level.Pieces;
            var groups = env.QuadGroups.Values.Distinct().ToList();
            if (n == 1)
            {
                Assert.Equal((37, 987), (groups.Count, env.QuadGroups.Count));
                foreach (int g in Enumerable.Range(3001, 18))
                {
                    var key = Assert.Single(pieces.InGroup(g));
                    Assert.Equal(PieceKind.Glass, key.Kind);
                    Assert.Equal("GLASS_TARGET_BREAK", TextureOf(level, env, key.Id));
                }
                Assert.Equal(18, pieces.Glass.Count);
                Assert.Equal(19, pieces.All.Count(p => p.Key.Kind == PieceKind.Group));
                Assert.False(pieces[new PieceKey(PieceKind.Group, 2010)]!.Drawn);
                Assert.Equal(new PieceKey(PieceKind.Group, 2010), pieces.Of(927));
            }
            else
            {
                Assert.Equal(new[] { 555, 556, 560, 561 }, groups.Order());
                var green = pieces.InGroup(555);
                Assert.Equal(12, green.Count);
                Assert.All(green, k => Assert.Equal("MPC_GREEN_BREAK_", TextureOf(level, env, k.Id)));
                Assert.Equal(12, pieces[new PieceKey(PieceKind.Group, 556)]!.Quads.Length);
                Assert.Equal((58, 58), (pieces[new PieceKey(PieceKind.Group, 560)]!.Quads.Length, pieces[new PieceKey(PieceKind.Group, 561)]!.Quads.Length));
                Assert.Equal(30, pieces.Glass.Count);
                var loose = pieces.Glass.Where(k => pieces[k]!.Group is null).ToList();
                Assert.Equal(18, loose.Count);
                Assert.All(loose, k => Assert.Equal("MPC_BLUE_BREAK", TextureOf(level, env, k.Id)));
            }
            Assert.All(pieces.Glass, k => Assert.True(pieces.IsBreakable(k)));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Door_frames_are_not_drawn_and_pieces_keep_every_triangle()
    {
        foreach (var (_, n, level, env, _) in Levels(1, 2))
        {
            int frames = env.Data.Quads.Count(q => (q.Flags & GunkFlags.DoorFrame) != 0
                && (q.Flags & (GunkFlags.Invisible | GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown)) == 0);
            Assert.Equal(n == 1 ? 101 : 26, frames);
            Assert.Equal(n == 1 ? 1534 : 2164, level.Geometry.SkippedInvisibleQuads);

            // Splitting moves triangles, never loses them.
            var whole = LevelGeometryBuilder.Build(env.Data, "test");
            Assert.Equal(whole.TriangleCount, level.Geometry.TriangleCount);
            Assert.Equal(n == 1 ? 54_555 : 35_719, level.Geometry.TriangleCount);

            var unsplit = LevelCollisionBuilder.Build(env.Data);
            int characterPieces = level.Collision.Pieces.Where(p => p.Key.Kind != PieceKind.Door).Sum(p => p.Value.TriangleCount);
            // The one-way walls (R-OneWayWall) are static quads only: a piece's invisible walls stay in the piece.
            Assert.Equal(unsplit.TriangleCount + unsplit.OneWayFaces.Length / 3,
                level.Collision.TriangleCount + level.Collision.OneWayFaces.Length / 3 + characterPieces);
            var unsplitShots = LevelCollisionBuilder.BuildShots(env.Data, level.TextureNames);
            int shotPieces = level.ShotCollision.Pieces.Where(p => p.Key.Kind != PieceKind.Door).Sum(p => p.Value.TriangleCount);
            Assert.Equal(unsplitShots.TriangleCount, level.ShotCollision.TriangleCount + shotPieces);

            // Doors: every quad stops shots; characters pass the NoCharacterCollision ones (level 2: 8).
            var doorShots = level.ShotCollision.Pieces.Where(p => p.Key.Kind == PieceKind.Door).Sum(p => p.Value.TriangleCount);
            var doorCharacter = level.Collision.Pieces.Where(p => p.Key.Kind == PieceKind.Door).Sum(p => p.Value.TriangleCount);
            Assert.Equal(n == 1 ? (1572, 1572) : (436, 420), (doorShots, doorCharacter));
        }
    }
}
