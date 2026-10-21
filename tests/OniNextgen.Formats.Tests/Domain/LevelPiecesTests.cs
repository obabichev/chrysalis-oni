using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelPiecesTests
{
    private static readonly Vector3[] Points = { new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0) };
    private static readonly Vector2[] Uvs = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };

    /// <summary>TXMA slots: 0 a wall, 1 breakable glass (Clear_Glass), 2 unbreakable glass (Unbreak_Glass).</summary>
    public static readonly string?[] TextureNames = { "TXMPWALL", "TXMPGLASS_A", "TXMPGLASS02" };

    public static readonly ImpactData Impacts = new(ImpactData.Empty.Table, new Dictionary<string, string?>(),
        new Dictionary<string, string?> { ["Default"] = null, ["Glass"] = "Default", ["Clear_Glass"] = "Glass", ["Unbreak_Glass"] = "Glass" },
        new Dictionary<string, string> { ["GLASS_A"] = "Clear_Glass", ["GLASS02"] = "Unbreak_Glass" });

    public static GunkQuad Quad(GunkFlags flags = GunkFlags.None, int objectId = -1) =>
        new(0, 1, 2, 3, 0, 1, 2, 3, 0, 0, 0, 0, flags, objectId);

    /// <summary>
    /// 0 wall; 1, 2 door 7233 (NoCollision like the data, 2 also NoCharacterCollision); 3 wall in group 101; 4 glass in
    /// group 101; 5 glass without a group; 6 unbreakable glass; 7 a door-frame marker; 8 invisible blocker in group 2010.
    /// </summary>
    public static EnvironmentData Env() => new(Points, Uvs, new[]
    {
        Quad(),
        Quad(GunkFlags.NoCollision | GunkFlags.NoDecals, 3 << 24 | 7233),
        Quad(GunkFlags.NoCollision | GunkFlags.NoDecals | GunkFlags.NoCharacterCollision, 3 << 24 | 7233),
        Quad(),
        Quad(GunkFlags.Transparent | GunkFlags.TwoSided),
        Quad(GunkFlags.Transparent | GunkFlags.TwoSided),
        Quad(GunkFlags.Transparent),
        Quad(GunkFlags.DoorFrame | GunkFlags.Transparent | GunkFlags.TwoSided | GunkFlags.NoCollision),
        Quad(GunkFlags.Invisible),
    }, new ushort[] { 0, 0, 0, 0, 1, 1, 2, 0, 0 });

    public static readonly IReadOnlyDictionary<int, int> Groups = new Dictionary<int, int> { [3] = 101, [4] = 101, [8] = 2010 };

    public static LevelPieces Build() => LevelPiecesBuilder.Build(Env(), Groups, TextureNames, Impacts);

    [Fact]
    public void Doors_groups_and_glass_panes_become_pieces()
    {
        var pieces = Build();

        var door = new PieceKey(PieceKind.Door, 7233);
        var group = new PieceKey(PieceKind.Group, 101);
        var groupGlass = new PieceKey(PieceKind.Glass, 4);
        var looseGlass = new PieceKey(PieceKind.Glass, 5);
        var blocker = new PieceKey(PieceKind.Group, 2010);
        Assert.Equal(new[] { door, group, blocker, groupGlass, looseGlass }, pieces.All.Select(p => p.Key));
        Assert.Equal(new[] { 1, 2 }, pieces[door]!.Quads);
        Assert.Equal(new[] { 3 }, pieces[group]!.Quads);
        Assert.Equal((101, true), (pieces[group]!.Group, pieces[group]!.Drawn));
        Assert.Equal((101, true), (pieces[groupGlass]!.Group, pieces[groupGlass]!.Drawn));
        Assert.Null(pieces[looseGlass]!.Group);
        Assert.False(pieces[blocker]!.Drawn);
        Assert.Null(pieces[door]!.Group);

        Assert.Equal(door, pieces.Of(2));
        Assert.Equal(groupGlass, pieces.Of(4));
        Assert.Null(pieces.Of(0));
        Assert.Null(pieces.Of(6));    // unbreakable glass stays in the static level
        Assert.Null(pieces.Of(7));
        Assert.Equal(new[] { group, groupGlass }, pieces.InGroup(101));
        Assert.Empty(pieces.InGroup(555));
        Assert.Equal(new[] { groupGlass, looseGlass }, pieces.Glass);
        Assert.True(pieces.IsBreakable(looseGlass));
        Assert.False(pieces.IsBreakable(door));
        Assert.False(pieces.IsBreakable(new PieceKey(PieceKind.Glass, 6)));
        Assert.Empty(LevelPieces.Empty.All);
    }

    [Theory]
    [InlineData("TXMPGLASS_A", true)]
    [InlineData("GLASS_A", true)]
    [InlineData("TXMPGLASS02", false)]   // Unbreak_Glass is a Glass child but never breaks
    [InlineData("TXMPglass_a", false)]   // names match exactly
    [InlineData("TXMPWALL", false)]
    [InlineData(null, false)]
    public void Breakable_means_the_glass_family_without_unbreakable_glass(string? texture, bool breakable) =>
        Assert.Equal(breakable, LevelPiecesBuilder.IsBreakable(texture, Impacts));

    [Fact]
    public void A_group_of_glass_only_has_no_group_piece()
    {
        var env = new EnvironmentData(Points, Uvs, new[] { Quad(GunkFlags.Transparent) }, new ushort[] { 1 });

        var pieces = LevelPiecesBuilder.Build(env, new Dictionary<int, int> { [0] = 3001 }, TextureNames, Impacts);

        Assert.Equal(new[] { new PieceKey(PieceKind.Glass, 0) }, pieces.InGroup(3001));
        Assert.Single(pieces.All);
    }
}
