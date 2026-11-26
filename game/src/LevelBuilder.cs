using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>One material per surface group. Texture is what Normal mode shows (a checkerboard when Missing).</summary>
public sealed record MaterialSlot(StandardMaterial3D Material, Texture2D Texture, bool Missing);

/// <summary>
/// A built level. Its switchable pieces (doors, script groups, glass panes) are separate meshes and separate collision
/// shapes on the character, shot and sight bodies; <see cref="SetPiece"/> shows, hides, enables and disables them, and
/// <see cref="Pieces"/> drives it as the level starts (doors drawn and passable, the start script's invisible blockers off).
/// </summary>
public sealed class BuiltLevel : ILevelPieces
{
    public required Node3D Root { get; init; }
    public required Aabb Bounds { get; init; }
    public required IReadOnlyList<MaterialSlot> Slots { get; init; }

    /// <summary>The materials whose texture is animated (<c>Apply</c> each frame in Play, with the game's tick).</summary>
    public required MaterialFrames AnimatedTextures { get; init; }

    /// <summary>The static body characters collide with (spec M3 §3.2); its shape holds the level's collision triangles.</summary>
    public required StaticBody3D Collision { get; init; }
    public required LevelCollision CollisionSource { get; init; }

    /// <summary>The static body shots collide with (<see cref="LevelBuilder.ShotLayer"/>) and its triangles' textures.</summary>
    public required StaticBody3D ShotCollision { get; init; }
    public required ShotCollision ShotSource { get; init; }

    /// <summary>The static body AI sight collides with (<see cref="LevelBuilder.SightLayer"/>, R-SightGeometry).</summary>
    public required StaticBody3D SightCollision { get; init; }
    public required SightCollision SightSource { get; init; }

    /// <summary>Each drawn piece's mesh (pieces whose quads are all undrawn have none).</summary>
    public required IReadOnlyDictionary<PieceKey, MeshInstance3D> PieceMeshes { get; init; }

    /// <summary>Each piece's shape on the character, shot and sight bodies (any may be missing).</summary>
    public required IReadOnlyDictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot, CollisionShape3D? Sight)> PieceShapes { get; init; }

    /// <summary>The shot body's shapes: the static one (no piece) and each piece's, with their triangles' textures.</summary>
    public required IReadOnlyDictionary<CollisionShape3D, (PieceKey? Piece, string?[] Textures)> ShotShapes { get; init; }

    /// <summary>The sight body's piece shapes (its static shape names no piece).</summary>
    public required IReadOnlyDictionary<CollisionShape3D, PieceKey> SightShapes { get; init; }

    /// <summary>The pieces' state for the free viewer and Play without a level world (doors passable, start groups applied).</summary>
    public PieceSwitch Pieces { get; private set; } = null!;

    /// <summary>The rooms, grids and connections the Shift+F9 view draws (ai.md §5).</summary>
    public LevelNavigation NavigationSource { get; init; } = LevelNavigation.Empty;

    private MeshInstance3D? _collisionView;
    private Node3D? _navigationView;

    internal void StartPieces(LevelPieces pieces, IReadOnlySet<int> hiddenGroups)
    {
        Pieces = new PieceSwitch(pieces, this);
        Pieces.ApplyStartGroups(hiddenGroups);
        Pieces.DrainChanged();
    }

    /// <summary>Whether the piece's mesh shows and its shapes collide as <paramref name="visible"/> and <paramref name="solid"/> say (a piece without a mesh or a shape agrees on that part).</summary>
    public bool Shows(PieceKey key, bool visible, bool solid) =>
        (!PieceMeshes.TryGetValue(key, out var mesh) || mesh.Visible == visible)
        && (!PieceShapes.TryGetValue(key, out var shapes) || System.Linq.Enumerable.All(new[] { shapes.Character, shapes.Shot, shapes.Sight }, s => s is null || s.Disabled == !solid));

    /// <summary>Shows or hides a piece's mesh and enables or disables its collision shapes.</summary>
    public void SetPiece(PieceKey key, bool visible, bool solid)
    {
        if (PieceMeshes.TryGetValue(key, out var mesh)) mesh.Visible = visible;
        SetSolid(key, solid);
    }

    /// <summary>
    /// R-Shade (<c>env_shade</c>): the piece's surfaces drawn with the flat <paramref name="shade"/> in place of their baked
    /// vertex light (texture × shade), or with their own materials again for null.
    /// </summary>
    public void SetPieceShade(PieceKey key, Color? shade)
    {
        if (!PieceMeshes.TryGetValue(key, out var instance) || instance.Mesh is not ArrayMesh mesh) return;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            if (shade is not { } colour || mesh.SurfaceGetMaterial(i) is not StandardMaterial3D own)
            {
                instance.SetSurfaceOverrideMaterial(i, null);
                continue;
            }
            var shaded = (StandardMaterial3D)own.Duplicate();
            shaded.VertexColorUseAsAlbedo = false;
            shaded.AlbedoColor = new Color(colour.R, colour.G, colour.B, own.AlbedoColor.A);
            instance.SetSurfaceOverrideMaterial(i, shaded);
        }
    }

    /// <summary>Enables or disables a piece's collision shapes only (<see cref="GodotCollisionWorld"/>).</summary>
    public void SetSolid(PieceKey key, bool solid)
    {
        if (!PieceShapes.TryGetValue(key, out var shapes)) return;
        if (shapes.Character is { } character) character.Disabled = !solid;
        if (shapes.Shot is { } shot) shot.Disabled = !solid;
        if (shapes.Sight is { } sight) sight.Disabled = !solid;
    }

    public bool CollisionVisible => _collisionView?.Visible == true;

    /// <summary>The F9 view: every colliding triangle's edges in green, built on first use.</summary>
    public void SetCollisionVisible(bool visible)
    {
        if (visible && _collisionView is null)
        {
            _collisionView = LevelBuilder.CollisionView(CollisionSource);
            Root.AddChild(_collisionView);
        }
        if (_collisionView is not null) _collisionView.Visible = visible;
    }

    public bool NavigationVisible => _navigationView?.Visible == true;

    /// <summary>The Shift+F9 view: the pathfinding grids and room connections (<see cref="NavGridView"/>), built on first use.</summary>
    public void SetNavigationVisible(bool visible)
    {
        if (visible && _navigationView is null)
        {
            _navigationView = NavGridView.Build(NavigationSource);
            Root.AddChild(_navigationView);
        }
        if (_navigationView is not null) _navigationView.Visible = visible;
    }

    /// <summary>Play feeds the Shift+F9 view's live overlay (<see cref="NavLiveView"/>) once per frame; null clears it.</summary>
    public void SyncNavigation(NavSystem? nav, int tick)
    {
        if (_navigationView?.GetNodeOrNull<NavLiveView>("Live") is not { } live) return;
        live.Sync(_navigationView.Visible ? nav : null, tick);
    }
}

/// <summary>Turns a decoded level into Godot meshes and unshaded materials showing texture × baked vertex light.</summary>
public static class LevelBuilder
{
    /// <summary>Multiplier for Oni's baked vertex light. 1: the light values already span the full range (see docs/formats/environment.md).</summary>
    public const float VertexLightScale = 1f;

    private const int SurfacesPerMesh = 200; // Godot allows at most 256 surfaces per mesh

    /// <summary>Render layers of what a character's shadow falls on: the default one plus <see cref="FighterShadow.ReceiverLayer"/>.</summary>
    public const uint ShadowReceivers = 1 | FighterShadow.ReceiverLayer;

    public static BuiltLevel Build(Level level)
    {
        var root = new Node3D { Name = GodotNames.Of($"Level{level.Number}") };
        var textures = new Dictionary<int, ImageTexture>();
        var checker = Checkerboard();
        var slots = new List<MaterialSlot>();
        var animated = new MaterialFrames();
        Aabb? bounds = null;
        ArrayMesh? mesh = null;

        foreach (var group in level.Geometry.Groups)
        {
            if (mesh is null || mesh.GetSurfaceCount() >= SurfacesPerMesh)
            {
                mesh = new ArrayMesh();
                root.AddChild(new MeshInstance3D { Mesh = mesh, Name = GodotNames.Of($"Environment{root.GetChildCount()}"), Layers = ShadowReceivers });
            }
            AddSurface(level, mesh, group, textures, checker, slots, animated, ref bounds);
        }

        // R-DoorQuads, R-EnvShow, R-Glass: every piece is its own mesh so it can be shown and hidden.
        var pieceMeshes = new Dictionary<PieceKey, MeshInstance3D>();
        foreach (var (key, groups) in level.Geometry.Pieces)
        {
            var pieceMesh = new ArrayMesh();
            foreach (var group in groups) AddSurface(level, pieceMesh, group, textures, checker, slots, animated, ref bounds);
            var instance = new MeshInstance3D { Mesh = pieceMesh, Name = GodotNames.Of($"Piece {key}"), Layers = ShadowReceivers };
            root.AddChild(instance);
            pieceMeshes[key] = instance;
        }

        var collision = CollisionBody(level.Collision);
        root.AddChild(collision);
        var shots = TriangleBody("ShotCollision", ShotLayer, level.ShotCollision.Faces);
        root.AddChild(shots);
        var shotShapes = new Dictionary<CollisionShape3D, (PieceKey? Piece, string?[] Textures)>();
        if (shots.GetNodeOrNull<CollisionShape3D>("Triangles") is { } shotTriangles)
            shotShapes[shotTriangles] = (null, level.ShotCollision.FaceTextures);
        var sight = TriangleBody("SightCollision", SightLayer, level.SightCollision.Faces);
        root.AddChild(sight);
        var sightShapes = new Dictionary<CollisionShape3D, PieceKey>();
        var pieceShapes = new Dictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot, CollisionShape3D? Sight)>();
        foreach (var piece in level.Pieces.All)
        {
            var character = level.Collision.Pieces.TryGetValue(piece.Key, out var c) ? AddShape(collision, $"Piece {piece.Key}", c.Faces) : null;
            CollisionShape3D? shot = null;
            if (level.ShotCollision.Pieces.TryGetValue(piece.Key, out var sp) && AddShape(shots, $"Piece {piece.Key}", sp.Faces) is { } added)
            {
                shot = added;
                shotShapes[added] = (piece.Key, sp.Textures);
            }
            var seen = level.SightCollision.Pieces.TryGetValue(piece.Key, out var sg) ? AddShape(sight, $"Piece {piece.Key}", sg.Faces) : null;
            if (seen is not null) sightShapes[seen] = piece.Key;
            if (character is not null || shot is not null || seen is not null) pieceShapes[piece.Key] = (character, shot, seen);
        }

        var built = new BuiltLevel
        {
            Root = root, Bounds = bounds ?? new Aabb(), Slots = slots, AnimatedTextures = animated, Collision = collision, CollisionSource = level.Collision,
            ShotCollision = shots, ShotSource = level.ShotCollision, SightCollision = sight, SightSource = level.SightCollision,
            PieceMeshes = pieceMeshes, PieceShapes = pieceShapes, ShotShapes = shotShapes, SightShapes = sightShapes,
            NavigationSource = level.Navigation,
        };
        built.StartPieces(level.Pieces, level.StartScript.HiddenGroups);
        return built;
    }

    /// <summary>Adds one surface group to <paramref name="mesh"/> with its own material slot.</summary>
    private static void AddSurface(Level level, ArrayMesh mesh, SurfaceGroup group, Dictionary<int, ImageTexture> textures,
        ImageTexture checker, List<MaterialSlot> slots, MaterialFrames animated, ref Aabb? bounds)
    {
        var vertices = new Vector3[group.Positions.Length];
        var uvs = new Vector2[group.Positions.Length];
        var colors = new Color[group.Positions.Length];
        var normals = new Vector3[group.Positions.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = group.Positions[i];
            vertices[i] = new Vector3(p.X, p.Y, p.Z);
            uvs[i] = new Vector2(group.Uvs[i].X, group.Uvs[i].Y);
            colors[i] = Color.Color8(group.Colors[i * 4], group.Colors[i * 4 + 1], group.Colors[i * 4 + 2], group.Colors[i * 4 + 3]);
            bounds = bounds is { } b ? b.Expand(vertices[i]) : new Aabb(vertices[i], Vector3.Zero);
        }

        // Flat normals: the materials are unshaded, but a shadow decal reads them to stay off walls (FighterShadow). A
        // quad's corners are its own vertices; Godot's front faces are clockwise, hence the order of the cross product. A
        // degenerate triangle leaves its corners to its quad's other one. A decal does not flip a back face's normal,
        // so a two-sided face points up, whichever side the data built it from.
        for (int i = 0; i + 2 < group.Indices.Length; i += 3)
        {
            int a = group.Indices[i], b = group.Indices[i + 1], c = group.Indices[i + 2];
            var normal = (vertices[c] - vertices[a]).Cross(vertices[b] - vertices[a]);
            if (normal.LengthSquared() < 1e-12f) continue;
            normal = normal.Normalized();
            if (group.Material.TwoSided && normal.Y < 0) normal = -normal;
            normals[a] = normals[b] = normals[c] = normal;
        }

        for (int i = 0; i < normals.Length; i++)
            if (normals[i] == Vector3.Zero) normals[i] = Vector3.Up;   // a degenerate quad draws nothing; Godot wants a unit normal

        using var arrays = new SurfaceArrays();
        arrays.Set(Mesh.ArrayType.Vertex, vertices);
        arrays.Set(Mesh.ArrayType.Normal, normals);
        arrays.Set(Mesh.ArrayType.TexUV, uvs);
        arrays.Set(Mesh.ArrayType.Color, colors);
        arrays.Set(Mesh.ArrayType.Index, group.Indices);
        arrays.AddTo(mesh, Mesh.PrimitiveType.Triangles);

        var source = level.TextureFor(group.Material.TextureIndex);
        Texture2D albedo = source is null ? checker : GetTexture(textures, group.Material.TextureIndex, source);
        var material = CreateMaterial(group.Material, source, albedo);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        slots.Add(new MaterialSlot(material, albedo, source is null));
        if (source is not null)
            animated.Add(material, source, frame => frame == source ? albedo : Upload(frame));
    }

    /// <summary>Physics layer of level geometry; characters collide with it.</summary>
    public const uint LevelLayer = 1;

    /// <summary>
    /// Physics layer of the shot geometry (R-ShotGeometry): only <see cref="GodotCollisionWorld.Cast"/> queries it, so it
    /// never blocks characters or the camera.
    /// </summary>
    public const uint ShotLayer = 4;

    /// <summary>
    /// Physics layer of the sight geometry (R-SightGeometry): only <see cref="GodotCollisionWorld.CastSight"/> queries it,
    /// so it never blocks characters, shots or the camera.
    /// </summary>
    public const uint SightLayer = 8;

    /// <summary>
    /// One static body with one concave shape of all colliding triangles. Back faces collide: blocker boxes are two-sided
    /// and one-sided shells must not be passable from behind (docs/formats/collision.md §4). The invisible one-sided walls
    /// (R-OneWayWall, collision.md §4.4) are a second shape whose back faces do not collide: she passes them from behind.
    /// </summary>
    public static StaticBody3D CollisionBody(LevelCollision collision)
    {
        var body = TriangleBody("Collision", LevelLayer, collision.Faces);
        AddShape(body, "OneWay", collision.OneWayFaces, backfaces: false);
        return body;
    }

    /// <summary>
    /// A static body on <paramref name="layer"/> with one two-sided concave shape of <paramref name="triangles"/> (engine
    /// space, three corners each); a ray's face index is the triangle's index.
    /// </summary>
    private static StaticBody3D TriangleBody(string name, uint layer, System.Numerics.Vector3[] triangles)
    {
        var body = new StaticBody3D { Name = GodotNames.Of(name), CollisionLayer = layer, CollisionMask = 0 };
        AddShape(body, "Triangles", triangles);
        return body;
    }

    /// <summary>
    /// Adds a concave shape of <paramref name="triangles"/> (engine space, three corners each; two-sided unless <paramref name="backfaces"/> is false) to the body; a
    /// ray's face index counts this shape's triangles. Null (nothing added) for fewer than one triangle.
    /// </summary>
    private static CollisionShape3D? AddShape(StaticBody3D body, string name, System.Numerics.Vector3[] triangles, bool backfaces = true)
    {
        if (triangles.Length < 3) return null;
        var faces = new Vector3[triangles.Length];
        for (int i = 0; i < faces.Length; i++) faces[i] = new Vector3(triangles[i].X, triangles[i].Y, triangles[i].Z);
        var shape = new ConcavePolygonShape3D { BackfaceCollision = backfaces };
        shape.SetFaces(faces);
        var node = new CollisionShape3D { Shape = shape, Name = GodotNames.Of(name) };
        body.AddChild(node);
        return node;
    }

    /// <summary>The collision triangles' edges as green lines (unshaded; invisible blockers show as outlines).</summary>
    public static MeshInstance3D CollisionView(LevelCollision collision)
    {
        var all = collision.OneWayFaces.Length == 0 ? collision.Faces : System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Concat(collision.Faces, collision.OneWayFaces));
        var lines = new Vector3[all.Length * 2];
        for (int t = 0; t < all.Length; t += 3)
        for (int e = 0; e < 3; e++)
        {
            var a = all[t + e];
            var b = all[t + (e + 1) % 3];
            lines[(t + e) * 2] = new Vector3(a.X, a.Y, a.Z);
            lines[(t + e) * 2 + 1] = new Vector3(b.X, b.Y, b.Z);
        }
        var mesh = new ArrayMesh();
        if (lines.Length > 0)
        {
            using var arrays = new SurfaceArrays();
            arrays.Set(Mesh.ArrayType.Vertex, lines);
            arrays.AddTo(mesh, Mesh.PrimitiveType.Lines);
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.2f, 1f, 0.3f),
                DisableFog = true,   // a debug view: never fogged
            });
        }
        return new MeshInstance3D { Mesh = mesh, Name = GodotNames.Of("CollisionView"), Visible = false };
    }

    private static ImageTexture GetTexture(Dictionary<int, ImageTexture> cache, int index, OniTexture source)
    {
        if (cache.TryGetValue(index, out var existing)) return existing;
        return cache[index] = Upload(source);
    }

    private static ImageTexture Upload(OniTexture source)
    {
        using var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);   // the texture keeps its own copy: let go of ours now, not at the garbage collector's leisure (a quit soon after a level start left them)
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D CreateMaterial(MaterialKey key, OniTexture? source, Texture2D albedo)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            AlbedoTexture = albedo,
            AlbedoColor = new Color(VertexLightScale, VertexLightScale, VertexLightScale),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            CullMode = key.TwoSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
            TextureRepeat = Repeats(source),
        };

        bool additive = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0;
        if (additive)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        }
        else if (key.Transparent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (source?.AlphaIsOpacity == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }

    /// <summary>
    /// TXMP wrap flags (docs/formats/textures.md). StandardMaterial3D can only repeat or clamp both axes together, so a
    /// texture clamps only when both DisableUWrap and DisableVWrap are set. Single-axis clamping (under 100 textures,
    /// all in level geometry) keeps repeating; exact per-axis wrap needs a custom shader (milestone 7).
    /// </summary>
    public static bool Repeats(OniTexture? source) => source is null || source.RepeatU || source.RepeatV;

    public static ImageTexture Checkerboard()
    {
        using var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
            image.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? new Color(1, 0, 1) : new Color(0, 0, 0));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
