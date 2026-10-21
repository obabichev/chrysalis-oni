using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Raw environment arrays as stored in the level.</summary>
public sealed record EnvironmentData(Vector3[] Points, Vector2[] TexCoords, GunkQuad[] Quads, ushort[] QuadTextures);

/// <summary>What makes two quads share a material: the TXMA slot and the quad's own render flags.</summary>
public readonly record struct MaterialKey(int TextureIndex, bool Transparent, bool TwoSided);

/// <summary>Triangles sharing one material. Positions are engine-space (see <see cref="OniSpace"/>); Colors is RGBA8 per vertex.</summary>
public sealed record SurfaceGroup(MaterialKey Material, Vector3[] Positions, Vector2[] Uvs, byte[] Colors, int[] Indices);

/// <summary>
/// SkippedInvisibleQuads counts quads not rendered (see <see cref="LevelGeometryBuilder.NotRendered"/>). <see cref="Groups"/>
/// is the static level; <see cref="Pieces"/> holds the drawn quads of each switchable piece (<see cref="LevelPieces"/>)
/// grouped the same way, for pieces with at least one drawn quad.
/// </summary>
public sealed record LevelGeometry(IReadOnlyList<SurfaceGroup> Groups, int SkippedInvisibleQuads)
{
    public IReadOnlyDictionary<PieceKey, IReadOnlyList<SurfaceGroup>> Pieces { get; init; } =
        new Dictionary<PieceKey, IReadOnlyList<SurfaceGroup>>();

    /// <summary>Triangles of the static level and of every piece.</summary>
    public int TriangleCount => (Groups.Sum(g => g.Indices.Length) + Pieces.Values.Sum(p => p.Sum(g => g.Indices.Length))) / 3;
}

/// <summary>
/// Everything read from a level's ONLV/AKEV chain, before textures are decoded. QuadGroups maps a quad index to its
/// script group id (the id <c>env_show</c> takes); quads without a group are absent.
/// </summary>
public sealed record EnvironmentSource(
    string Name, InstanceRef Environment, AkevRecord Akev, EnvironmentData Data,
    InstanceRef TextureList, int[] TextureLinks, IReadOnlyDictionary<int, int> QuadGroups);
