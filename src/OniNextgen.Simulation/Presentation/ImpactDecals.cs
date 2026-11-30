using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// The decals impacts leave, ready to draw (particles.md §13, R-ImpactDecal), without Godot: each live decal of
/// <see cref="ParticleWorld.ImpactDecals"/> is projected once (<see cref="DecalProjector"/>; at most
/// <see cref="MaxProjectionsPerSync"/> a frame, the rest wait for the next, so a burst cannot spike a frame), and the
/// decals are merged into one mesh per look (texture and full brightness): one draw call each, however many decals. A
/// group's arrays are rebuilt only when a decal arrives or goes, or a fade has moved by a visible step
/// (<see cref="FadeSteps"/>), and <see cref="Group.Dirty"/> says the view must upload them.
/// </summary>
public sealed class ImpactDecals
{
    /// <summary>Projections per <see cref="Sync"/>.</summary>
    public const int MaxProjectionsPerSync = 8;

    /// <summary>A fading decal's alpha changes the mesh in this many steps: a 600-frame fade rebuilds every 10 ticks, not every frame.</summary>
    public const int FadeSteps = 64;

    private readonly ParticleWorld _world;
    private readonly DecalSurfaces _surfaces;
    private readonly Dictionary<Particle, Entry> _entries = new();
    private readonly Dictionary<(string Texture, bool FullBright), Group> _groups = new();
    private readonly List<Particle> _gone = new();
    private int _stamp;

    public ImpactDecals(ParticleWorld world, DecalSurfaces surfaces)
    {
        _world = world;
        _surfaces = surfaces;
    }

    public IEnumerable<Group> Groups => _groups.Values;

    /// <summary>Decals on the level in the last <see cref="Sync"/>.</summary>
    public int Shown { get; private set; }

    /// <summary>Triangles of those decals.</summary>
    public int Triangles { get; private set; }

    /// <summary>The look of a class's decals, created empty so its texture and material can be made before the first shot.</summary>
    public Group GroupOf(ParticleClass cls)
    {
        var key = (cls.Data.TexGeom, (cls.Data.Flags2 & ParticleFlags2.DecalFullBrightness) != 0);
        if (!_groups.TryGetValue(key, out var group)) _groups[key] = group = new Group(key.TexGeom, key.Item2);
        return group;
    }

    /// <summary>Follows the live decals: new ones projected, dead ones dropped, fades stepped; the changed groups rebuilt.</summary>
    public void Sync()
    {
        _stamp++;
        int projections = 0, shown = 0, triangles = 0;
        foreach (var p in _world.ImpactDecals)
        {
            if (!p.Alive) continue;
            if (!_entries.TryGetValue(p, out var entry))
            {
                if (projections >= MaxProjectionsPerSync) continue;
                projections++;
                _entries[p] = entry = Project(p);
                entry.Group.Dirty = entry.Group.Stale = true;
            }
            entry.Stamp = _stamp;
            int step = (int)MathF.Ceiling(_world.DecalLook(p).Alpha * FadeSteps);
            if (step != entry.Step)
            {
                entry.Step = step;
                entry.Group.Stale = true;
            }
            if (entry.Mesh.TriangleCount > 0)
            {
                shown++;
                triangles += entry.Mesh.TriangleCount;
            }
        }
        _gone.Clear();
        foreach (var (p, entry) in _entries)
            if (entry.Stamp != _stamp)
            {
                _gone.Add(p);
                entry.Group.Stale = true;
            }
        foreach (var p in _gone) _entries.Remove(p);
        Shown = shown;
        Triangles = triangles;
        foreach (var group in _groups.Values)
            if (group.Stale) Rebuild(group);
    }

    private Entry Project(Particle p)
    {
        var (half, _, _) = _world.DecalLook(p);
        var o = Matrix4x4.CreateFromQuaternion(p.Orientation);
        o.Translation = p.Position;
        var mesh = DecalProjector.Project(_surfaces, o, new Vector2(half), WrapAngle(p.Class.Data.DecalWrapAngle));
        return new Entry(p, GroupOf(p.Class), mesh);
    }

    private void Rebuild(Group group)
    {
        group.Stale = false;
        group.Dirty = true;
        group.Clear();
        // Oldest first, so a new hole draws over an old one.
        foreach (var p in _world.ImpactDecals)
            if (_entries.TryGetValue(p, out var entry) && entry.Group == group && entry.Mesh.TriangleCount > 0)
            {
                var (_, alpha, tint) = _world.DecalLook(p);
                group.Add(entry.Mesh, tint, alpha);
            }
    }

    /// <summary>The class's DecalWrapAngle in degrees (a variable or nothing reads as the usual 60).</summary>
    public static float WrapAngle(ParticleValue value) => value.Kind switch
    {
        ParticleValueKind.Float or ParticleValueKind.FloatBellCurve => value.A,
        ParticleValueKind.FloatRandom => (value.A + value.B) / 2,
        _ => 60,
    };

    private sealed class Entry(Particle particle, Group group, DecalMesh mesh)
    {
        public Particle Particle { get; } = particle;
        public Group Group { get; } = group;
        public DecalMesh Mesh { get; } = mesh;
        public int Stamp, Step = -1;
    }

    /// <summary>The merged mesh of one look; the lists are kept between rebuilds.</summary>
    public sealed class Group(string texture, bool fullBright)
    {
        public string Texture { get; } = texture;
        public bool FullBright { get; } = fullBright;

        /// <summary>The arrays changed since the view last took them; the view clears it.</summary>
        public bool Dirty { get; set; }

        internal bool Stale { get; set; }

        public List<Vector3> Positions { get; } = new();
        public List<Vector2> Uvs { get; } = new();

        /// <summary>RGBA, 0..1: the baked light (white with full brightness) × tint, alpha × fade.</summary>
        public List<Vector4> Colours { get; } = new();

        public List<int> Indices { get; } = new();

        internal void Clear()
        {
            Positions.Clear();
            Uvs.Clear();
            Colours.Clear();
            Indices.Clear();
        }

        internal void Add(DecalMesh mesh, uint tint, float alpha)
        {
            int first = Positions.Count;
            float r = ((tint >> 16) & 0xFF) / 255f, g = ((tint >> 8) & 0xFF) / 255f, b = (tint & 0xFF) / 255f;
            float a = Math.Clamp((tint >> 24) / 255f * alpha, 0, 1);
            for (int i = 0; i < mesh.Positions.Length; i++)
            {
                Positions.Add(mesh.Positions[i]);
                Uvs.Add(mesh.Uvs[i]);
                var light = FullBright ? Vector3.One : mesh.Light[i];
                Colours.Add(new Vector4(light.X * r, light.Y * g, light.Z * b, a));
            }
            foreach (int index in mesh.Indices) Indices.Add(first + index);
        }
    }
}

/// <summary>
/// R-Flare (particles.md §8): a lens-flare particle is drawn only while it can be seen. "A particle will fade out
/// gradually when sight of it is lost, then fade in as it's seen again" [W]: a sight ray from the eye toward the particle,
/// stopping LensFlareDistance units short of it (inferred: the data is 0 to 10 units, and lets a flare sit inside its
/// lamp), through <see cref="ICollisionWorld.CastSight"/> (glass lets it pass), starting at the view's near plane (what
/// the near plane clips is not in the picture: level 18's last-door shot stands 0.13 units in front of a closed door).
/// Visibility moves over the class's
/// LensFlareFadeIn/OutFrames (0: at once). Each flare is tested every <see cref="TestInterval"/> frames, none behind the
/// eye, and at most <see cref="MaxTestsPerFrame"/> rays go out in a frame (those left over are first in line the next
/// frame), so hundreds of lights cost a bounded number of rays.
/// </summary>
public sealed class LensFlares
{
    public const int TestInterval = 4, MaxTestsPerFrame = 32;

    private readonly ICollisionWorld _level;
    private int _frame, _tests, _wanted, _interval = TestInterval;

    public LensFlares(ICollisionWorld level) => _level = level;

    /// <summary>Rays cast in the frame since the last <see cref="BeginFrame"/>.</summary>
    public int Tests => _tests;

    public void BeginFrame()
    {
        _frame++;
        _tests = 0;
        // The cap must never starve anyone: with more flares in front than the cap serves in TestInterval frames, each waits
        // its turn for longer, so the rays reach the flares late in the list too (a level 3 door's lock lights: R-Flare).
        _interval = Math.Max(TestInterval, (_wanted + MaxTestsPerFrame - 1) / MaxTestsPerFrame);
        _wanted = 0;
    }

    /// <summary>
    /// The flare's visibility this frame (0..1), <paramref name="ticks"/> game ticks after the last frame; <paramref name="eye"/>
    /// and <paramref name="forward"/>, the way the eye looks (zero: every way), in Oni space; <paramref name="near"/>, the
    /// view's near-plane distance in units (0: none): surfaces nearer than it are clipped from the picture and hide nothing.
    /// </summary>
    public float Visibility(Particle p, Vector3 position, Vector3 eye, float ticks, Vector3 forward = default, float near = 0)
    {
        bool first = !p.FlareTested;
        bool inFront = Vector3.Dot(position - eye, forward) >= 0;
        if (inFront) _wanted++;
        if (_frame >= p.FlareNextTest && _tests < MaxTestsPerFrame && inFront)
        {
            _tests++;
            p.FlareNextTest = _frame + _interval;
            p.FlareSeen = Clear(eye, position, p.Class.LensFlareDistance.Peek(p), NearSkip(position - eye, forward, near));
            p.FlareTested = true;
            if (first)
            {
                p.FlareVisibility = p.FlareSeen ? 1 : 0;
                return p.FlareVisibility;
            }
        }
        int frames = p.FlareSeen ? p.Class.Data.LensFlareFadeInFrames : p.Class.Data.LensFlareFadeOutFrames;
        float step = frames > 0 ? ticks / frames : 1;
        p.FlareVisibility = Math.Clamp(p.FlareVisibility + (p.FlareSeen ? step : -step), 0, 1);
        return p.FlareVisibility;
    }

    /// <summary>
    /// How far along the ray to <paramref name="to"/> the view's near plane lies (<paramref name="near"/> units along
    /// <paramref name="forward"/>): what lies nearer is clipped, never drawn, so it hides no flare. 0 without a near plane
    /// or a view direction.
    /// </summary>
    private static float NearSkip(Vector3 to, Vector3 forward, float near)
    {
        if (near <= 0 || forward == Vector3.Zero) return 0;
        float length = to.Length();
        if (length < 1e-4f) return 0;
        float cos = Vector3.Dot(to / length, Vector3.Normalize(forward));
        return cos <= 1e-3f ? 0 : near / cos;
    }

    private bool Clear(Vector3 eye, Vector3 position, float shortBy, float skip = 0)
    {
        var to = position - eye;
        float length = to.Length();
        if (length <= shortBy + skip || length < 1e-4f) return true;
        return _level.CastView(eye + to * (skip / length), eye + to * ((length - shortBy) / length)) is null;
    }
}
