using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Templates;

/// <summary>OBOA object flags (docs/formats/level-objects.md §2.4).</summary>
[Flags]
public enum SceneryFlags : uint
{
    None = 0,
    InUse = 0x200, NoCollision = 0x400, NoGravity = 0x800, FaceCollision = 0x1000,
}

/// <summary>One mesh of an object with its texture (null = no texture link, unresolved or undecodable).</summary>
public sealed record SceneryMesh(PartMesh Mesh, Texture? Texture);

/// <summary>An environment particle (ENVP element, level-objects.md §5.2): class, script tag, transform, decal scale, flags (0x2 = not created at start).</summary>
public sealed record EnvParticle(string ClassName, string Tag, Matrix4x4 Transform, Vector2 DecalScale, ushort Flags);

/// <summary>
/// One slot of the level's object array OBOA (level-objects.md §2.4): door panels (physics 0, door id; the second panel
/// of a double door has id + 4096), animated scenery (physics 3, script id) and unused slots (flags 0).
/// <see cref="Transform"/> places the object in the level (it includes the turn from the Z-up modelling frame).
/// </summary>
public sealed record SceneryObject(int Index, string Name, SceneryFlags Flags, int DoorFrameQuad, int DoorId, int Physics,
    int ScriptId, Matrix4x4 Transform, IReadOnlyList<SceneryMesh> Geometry, ObjectAnimation? Animation,
    IReadOnlyList<EnvParticle> Particles)
{
    public const int AnimatedPhysics = 3;

    /// <summary>
    /// A door panel's script id. Every other in-use slot is scenery the scripts can create and animate, physics 3 or not
    /// (level 14's scanner, ids 51–59, and level 4's bridges, 991–992, have physics 0 and no animation of their own).
    /// </summary>
    public const int DoorPanelScriptId = 65535;

    /// <summary>Added to a double door's id to name its second panel.</summary>
    public const int SecondPanelId = 4096;

    public bool InUse => (Flags & SceneryFlags.InUse) != 0;
}

/// <summary>One ONOA entry (level-objects.md §5.3): object type (3 door, 5 furniture, 13 trigger, 14 turret, 15 console), object id and its AKEV quads.</summary>
public readonly record struct ObjectQuads(int ObjectType, int ObjectId, int[] Quads);

public static class Oboa
{
    public static readonly Tag Id = Tag.Parse("OBOA");
    public const int ElementSize = 240;

    /// <summary>
    /// Every slot of the object array, in order. A mesh, texture, animation or particle list that fails to load is an
    /// issue and is left out; the slot is kept.
    /// </summary>
    public static IReadOnlyList<SceneryObject> Read(InstanceRef oboa, LevelFiles files, ICollection<LoadIssue> issues)
    {
        var slots = new List<(int Geometry, int Animation, int Particles, SceneryFlags Flags, int FrameQuad, int DoorId,
            int Physics, int ScriptId, Matrix4x4 Transform, string Name)>();
        {
            var r = new InstanceReader(oboa, Id);
            int count = r.ReadArrayCount16(0x1E, 0x20, ElementSize);
            for (int i = 0; i < count; i++)
            {
                int at = 0x20 + i * ElementSize;
                slots.Add((r.ReadInt32(at), r.ReadInt32(at + 0x04), r.ReadInt32(at + 0x08), (SceneryFlags)r.ReadUInt32(at + 0x0C),
                    r.ReadInt32(at + 0x10), r.ReadInt32(at + 0x14), r.ReadInt32(at + 0x18), r.ReadInt32(at + 0x1C),
                    Oban.ReadMatrix4x3(r, at + 0x40), r.ReadFixedString(at + 0x70, 64)));
            }
        }

        var textures = new Dictionary<(string, int), Texture?>();
        var result = new List<SceneryObject>(slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            string context = $"{oboa.File.FileName} #{oboa.Index} OBOA[{i}] {s.Name}";
            var geometry = new List<SceneryMesh>();
            ObjectAnimation? animation = null;
            IReadOnlyList<EnvParticle> particles = Array.Empty<EnvParticle>();
            try
            {
                var meshes = files.Resolve(oboa, s.Geometry) is { } m3ga ? M3ga.Read(m3ga, files) : Array.Empty<InstanceRef>();
                foreach (var m3gm in meshes)
                {
                    try
                    {
                        geometry.Add(LoadMesh(files, m3gm, textures, issues));
                    }
                    catch (OniFormatException ex)
                    {
                        issues.Add(new LoadIssue($"{context}: {ex.Message}"));
                    }
                }
                if (files.Resolve(oboa, s.Animation) is { } oban) animation = new ObjectAnimation(Oban.Read(oban));
                if (files.Resolve(oboa, s.Particles) is { } envp) particles = Envp.Read(envp);
            }
            catch (Exception ex) when (ex is OniFormatException or ArgumentException)
            {
                issues.Add(new LoadIssue($"{context}: {ex.Message}"));
            }
            result.Add(new SceneryObject(i, s.Name, s.Flags, s.FrameQuad, s.DoorId, s.Physics, s.ScriptId, s.Transform,
                geometry, animation, particles));
        }
        return result;
    }

    /// <summary>An M3GM with its texture (cached per texture instance); a texture that fails to decode is an issue.</summary>
    public static SceneryMesh LoadMesh(LevelFiles files, InstanceRef m3gm, Dictionary<(string, int), Texture?> textures,
        ICollection<LoadIssue> issues)
    {
        var mesh = PartMeshLoader.Load(files, m3gm);
        Texture? texture = null;
        if (files.Resolve(m3gm, M3gm.Read(m3gm).Texture) is { } txmp)
        {
            var key = (txmp.File.FileName, txmp.Index);
            if (!textures.TryGetValue(key, out texture))
            {
                try
                {
                    texture = TextureLoader.Load(txmp);
                }
                catch (OniFormatException ex)
                {
                    issues.Add(new LoadIssue(ex.Message));
                }
                textures[key] = texture;
            }
        }
        return new SceneryMesh(mesh, texture);
    }
}

/// <summary>Geometry array: int32 count at 0x1C, M3GM links from 0x20.</summary>
public static class M3ga
{
    public static readonly Tag Id = Tag.Parse("M3GA");

    public static IReadOnlyList<InstanceRef> Read(InstanceRef instance, LevelFiles files)
    {
        var links = new List<int>();
        {
            var r = new InstanceReader(instance, Id);
            int count = r.ReadArrayCount(0x1C, 0x20, 4);
            for (int i = 0; i < count; i++) links.Add(r.ReadInt32(0x20 + i * 4));
        }
        return links.Select(link => files.Resolve(instance, link)).OfType<InstanceRef>().ToList();
    }
}

/// <summary>Environment particle array: uint16 count at 0x1E, 208-byte elements from 0x20 (level-objects.md §5.2).</summary>
public static class Envp
{
    public static readonly Tag Id = Tag.Parse("ENVP");
    public const int ElementSize = 208;

    public static IReadOnlyList<EnvParticle> Read(InstanceRef envp)
    {
        var r = new InstanceReader(envp, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, ElementSize);
        var result = new EnvParticle[count];
        for (int i = 0; i < count; i++)
        {
            int at = 0x20 + i * ElementSize;
            result[i] = new EnvParticle(r.ReadFixedString(at, 64), r.ReadFixedString(at + 0x40, 48),
                Oban.ReadMatrix4x3(r, at + 0x70), r.ReadVector2(at + 0xA0), r.ReadUInt16(at + 0xA8));
        }
        return result;
    }
}

/// <summary>Object → quads map: int32 count at 0x1C, 8-byte elements (type &lt;&lt; 24 | id, IDXA link) from 0x20 (level-objects.md §5.3).</summary>
public static class Onoa
{
    public static readonly Tag Id = Tag.Parse("ONOA");

    public static IReadOnlyList<ObjectQuads> Read(InstanceRef onoa, LevelFiles files)
    {
        var entries = new List<(int Tag, int Link)>();
        {
            var r = new InstanceReader(onoa, Id);
            int count = r.ReadArrayCount(0x1C, 0x20, 8);
            for (int i = 0; i < count; i++) entries.Add((r.ReadInt32(0x20 + i * 8), r.ReadInt32(0x24 + i * 8)));
        }
        return entries.Select(e => new ObjectQuads((int)((uint)e.Tag >> 24), e.Tag & 0xFFFFFF,
            files.Resolve(onoa, e.Link) is { } idxa ? Idxa.Read(idxa).Select(q => (int)q).ToArray() : Array.Empty<int>())).ToList();
    }
}
