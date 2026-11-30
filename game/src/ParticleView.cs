using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using NVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// Placeholder drawing of every live particle (milestone 4b spec §3.4, particles.md §8, Rulings: Placeholder visuals),
/// batched: one <see cref="MultiMesh"/> of unit quads per texture (sprites, rotated sprites, lens flares, flats, discs,
/// beams, arrows and contrail segments, tint × alpha, additive or alpha-blended as the texture says: R-Blend) and one per
/// geometry (its M3GM, or a small box).
/// An animated texture stays one batch and one draw call: its frames are the layers of one texture array and each
/// particle carries its layer as instance data (R-TextureFrame). An animated geometry's material changes frame as a whole.
/// Positions are interpolated between the last two ticks; the quads' transforms are computed on the CPU each frame
/// (camera-facing ones from the camera's basis). Lens flares show only while seen (R-Flare). Decals, Vector particles, the Invisible flag and hidden particles are
/// not drawn. Sizes (units): a sprite is 2·Scale wide and 2·YScale high; a beam or arrow is 2·YScale wide and
/// <see cref="BeamLength"/> long; a contrail segment runs from the particle to its link, 2·Scale wide; a geometry is its
/// mesh × Scale.
/// </summary>
public sealed class ParticleView
{
    /// <summary>Floats per instance in a multimesh buffer: a 3×4 transform, then the colour.</summary>
    private const int Stride = 16;

    /// <summary>The same with an animated texture: then the instance's custom data, whose X is its frame.</summary>
    private const int AnimatedStride = 20;

    /// <summary>
    /// A quad of an animated texture: what the plain material of <see cref="BatchOf"/> does (unshaded, blended as the texture
    /// says, tint × alpha, mipmapped and repeating), reading the frame's layer. One program per blend and depth mode, each
    /// texture its own parameter.
    /// </summary>
    private static Shader AnimatedShader(ParticleBlendMode blend, bool overWalls) => new()
    {
        Code = $$"""
            shader_type spatial;
            render_mode unshaded, {{(blend == ParticleBlendMode.Additive ? "blend_add" : "blend_mix")}}, cull_disabled{{(overWalls ? ", depth_test_disabled, fog_disabled" : "")}};
            uniform sampler2DArray frames : source_color, filter_linear_mipmap, repeat_enable;
            varying flat float layer;
            void vertex() { layer = INSTANCE_CUSTOM.x; }
            void fragment()
            {
                vec4 texel = texture(frames, vec3(UV, layer));
                ALBEDO = texel.rgb * COLOR.rgb;
                ALPHA = texel.a * COLOR.a;
            }
            """,
    };

    private static readonly Dictionary<(ParticleBlendMode, bool), Shader> AnimatedShaders = new();

    private static readonly QuadMesh UnitQuad = new() { Size = Vector2.One };
    private static readonly BoxMesh Box = new() { Size = Vector3.One * 0.2f };

    private readonly ParticleWorld _particles;
    private readonly WeaponAssets _assets;
    private readonly Node3D _root = new() { Name = GodotNames.Of("Particles") };
    private readonly Dictionary<(bool Geometry, string TexGeom, bool Flare), Batch> _batches = new();
    private readonly LensFlares? _flares;
    private readonly MaterialFrames _geometryFrames = new();

    /// <param name="level">What a lens flare's sight test runs against (R-Flare); null: every flare is seen.</param>
    public ParticleView(ParticleWorld particles, WeaponAssets assets, Node parent, ICollisionWorld? level = null)
    {
        _particles = particles;
        _assets = assets;
        _flares = level is null ? null : new LensFlares(level);
        parent.AddChild(_root);
    }

    /// <summary>
    /// Creates the batch (texture upload, material, multimesh, instance, geometry mesh) of every particle class that has
    /// art, with no instances, so no GPU resource is created in the middle of a fight. An empty batch is invisible and
    /// does not draw. (The material's shader pipeline is still compiled by Godot on its first draw.)
    /// </summary>
    public void Prewarm(IEnumerable<ParticleClass> classes)
    {
        foreach (var c in classes)
        {
            if (c.Data.TexGeom.Length == 0 || c.Display is ParticleDisplayType.Decal or ParticleDisplayType.Vector) continue;
            BatchOf(c.Display == ParticleDisplayType.Geometry, c.Data.TexGeom, OverWalls(c));
        }
    }

    /// <summary>Batches drawn in the last frame (one draw call each).</summary>
    public int DrawCalls { get; private set; }

    /// <summary>Particles drawn in the last frame.</summary>
    public int Drawn { get; private set; }

    /// <summary>Lens-flare sight rays cast in the last frame (R-Flare).</summary>
    public int FlareTests => _flares?.Tests ?? 0;

    /// <summary>
    /// A camera-facing lens flare is not cut by the surfaces around it: its sight test decides (R-Flare, inferred). Flares
    /// fixed in space (rotating light beams, 21 of 122 classes) keep the depth test, or they would show through walls.
    /// </summary>
    private static bool OverWalls(ParticleClass c) =>
        c.IsLensFlare && c.Display is ParticleDisplayType.Sprite or ParticleDisplayType.RotatedSprite;

    /// <summary>
    /// A beam's or arrow's length in units (particles.md §8): with ScaleToVelocity, Scale × the speed in units per tick
    /// ÷ <see cref="BeamSpeedDivisor"/> (judged by eye: w1_tap's bolt, Scale 20 at 15 u/tick, is a 30-unit tracer),
    /// otherwise 2·Scale.
    /// </summary>
    public static float BeamLength(ParticleLook look, bool scaleToVelocity) =>
        scaleToVelocity ? look.Scale * look.Velocity.Length() / BeamSpeedDivisor : 2 * look.Scale;

    /// <summary>See <see cref="BeamLength"/>.</summary>
    public const float BeamSpeedDivisor = 10;

    /// <summary>Fills the batches with every visible particle between the previous tick (0) and the last one (1).</summary>
    /// <param name="delta">Seconds since the last frame (the lens flares' fades).</param>
    public void Render(float alpha, Camera3D camera, double delta = 0)
    {
        foreach (var batch in _batches.Values) batch.Count = 0;
        _geometryFrames.Apply(_particles.Ticks);
        alpha = Math.Clamp(alpha, 0, 1);
        var eye = camera.GlobalPosition;
        var camera3 = camera.GlobalBasis;
        int drawn = 0;
        _flares?.BeginFrame();
        var oniEye = new NVector3(eye.X, eye.Y, OniSpace.MirrorZ ? -eye.Z : eye.Z) / OniSpace.Scale;
        float frameTicks = (float)(delta * 60);
        float nearUnits = camera.Near / OniSpace.Scale;   // R-Flare: what the near plane clips hides no flare
        var look3 = -camera3.Z;
        var oniForward = new NVector3(look3.X, look3.Y, OniSpace.MirrorZ ? -look3.Z : look3.Z);
        foreach (var p in _particles.Particles)
        {
            var c = p.Class;
            if (!p.Alive || p.Hidden || (c.Data.Flags2 & ParticleFlags2.Invisible) != 0) continue;
            if (c.Display is ParticleDisplayType.Decal or ParticleDisplayType.Vector) continue;
            var look = _particles.Look(p);
            var at = Engine(look.Position - (p.Position - p.PreviousPosition) * (1 - alpha));
            var colour = Colour(look.Tint, look.Alpha);
            if (c.Display == ParticleDisplayType.Geometry)
            {
                var basis = new Basis(ToGodot(look.Orientation)).Scaled(Vector3.One * look.Scale);
                BatchOf(true, look.TexGeom, false).Add(basis, at, Colors.White);
                drawn++;
                continue;
            }
            if (colour.A <= 0) continue;
            if (c.IsLensFlare && _flares is not null)
            {
                colour.A *= _flares.Visibility(p, look.Position, oniEye, frameTicks, oniForward, nearUnits);
                if (colour.A <= 0) continue;
            }
            if (QuadOf(c, look, at, eye, camera3) is not { } quad) continue;
            var quads = BatchOf(false, look.TexGeom, OverWalls(c));
            quads.Add(quad.Basis, quad.Origin, colour, quads.Animation is { } animation ? _particles.TextureFrame(p, animation) : 0);
            drawn++;
        }
        int calls = 0;
        foreach (var batch in _batches.Values) calls += batch.Commit(look3);
        DrawCalls = calls;
        Drawn = drawn;
    }

    public void Free()
    {
        _root.QueueFree();
        _batches.Clear();
    }

    /// <summary>The unit quad's transform for a particle, null when it has no extent.</summary>
    private static Transform3D? QuadOf(ParticleClass c, ParticleLook look, Vector3 at, Vector3 eye, Basis camera)
    {
        float s = look.Scale * OniSpace.Scale, ys = look.YScale * OniSpace.Scale;
        switch (c.Display)
        {
            case ParticleDisplayType.Flat:
            {
                // In the particle's X–Z plane, facing its +Y; the texture's U along +X and V (top row → bottom row)
                // along +Z, so the image top lies toward −Z (R-SpriteTexture, SpriteAxes.Flat). The unit quad's
                // V = 0 is at its +Y, hence the quad's Y runs along −V.
                var (u, v) = SpriteAxes.Flat(look.Orientation);
                Vector3 right = ToGodot(u), down = ToGodot(v);
                return new Transform3D(new Basis(right * 2 * s, -down * 2 * ys, right.Cross(-down)), at);
            }
            case ParticleDisplayType.Discus:
            {
                // Placeholder: in the particle's X–Z plane, facing its +Y (the original's plane differs: particles.md
                // R-SpriteTexture).
                var frame = new Basis(ToGodot(look.Orientation));
                return new Transform3D(new Basis(frame.X * 2 * s, frame.Z * 2 * ys, frame.Y), at);
            }
            case ParticleDisplayType.Beam or ParticleDisplayType.Arrow:
            {
                // A beam lies along the particle's +Y, an arrow along its velocity (its +Y when it stands still).
                var axis = ToGodot(NVector3.Transform(NVector3.UnitY, look.Orientation));
                if (c.Display == ParticleDisplayType.Arrow && look.Velocity.LengthSquared() > 1e-12f)
                    axis = ToGodot(NVector3.Normalize(look.Velocity));
                bool stretch = (c.Data.Flags1 & ParticleFlags1.ScaleToVelocity) != 0;
                float length = BeamLength(look, stretch) * OniSpace.Scale;
                // The beam spans [XOffset, XOffset + 1] lengths along its axis; XShorten pulls its tail toward the head.
                float shorten = Math.Clamp(look.XShorten, 0, 1);
                float from = look.XOffset * length + shorten * length, to = (look.XOffset + 1) * length;
                if (to - from <= 1e-5f) return null;
                return Facing(at + axis * ((from + to) / 2), axis, to - from, 2 * ys, eye, camera);
            }
            case ParticleDisplayType.Contrail or ParticleDisplayType.OrientedContrail:
            {
                if (look.LinkPosition is not { } link) return null;
                var tail = Engine(link);
                var span = at - tail;
                float length = span.Length();
                if (length < 1e-5f) return null;
                var axis = span / length;
                if (c.Display == ParticleDisplayType.OrientedContrail)
                {
                    // In the particle's plane: the ribbon's width runs along its X.
                    var side = ToGodot(NVector3.Transform(NVector3.UnitX, look.Orientation)) * 2 * s;
                    return new Transform3D(new Basis(axis * length, side, axis.Cross(side).Normalized()), (at + tail) / 2);
                }
                return Facing((at + tail) / 2, axis, length, 2 * s, eye, camera);
            }
            default:
            {
                // Sprite, RotatedSprite (and lens flares): facing the camera, turned by Rotation about the view axis.
                var right = camera.X;
                var up = camera.Y;
                if (c.Display == ParticleDisplayType.RotatedSprite && look.Rotation != 0)
                {
                    float sin = MathF.Sin(look.Rotation), cos = MathF.Cos(look.Rotation);
                    (right, up) = (right * cos + up * sin, up * cos - right * sin);
                }
                return new Transform3D(new Basis(right * 2 * s, up * 2 * ys, camera.Z), at);
            }
        }
    }

    /// <summary>
    /// A quad along <paramref name="axis"/> turned about it toward the eye (a camera-aligned stretched quad); the texture's
    /// U runs along the axis (the beam textures are horizontal streaks, XOffset and XShorten act along X).
    /// </summary>
    private static Transform3D Facing(Vector3 centre, Vector3 axis, float length, float width, Vector3 eye, Basis camera)
    {
        var view = eye - centre;
        var side = axis.Cross(view);
        side = side.LengthSquared() > 1e-10f ? side.Normalized() : camera.X;
        var normal = axis.Cross(side).Normalized();
        return new Transform3D(new Basis(axis * length, side * width, normal), centre);
    }

    private Batch BatchOf(bool geometry, string texGeom, bool overWalls)
    {
        if (_batches.TryGetValue((geometry, texGeom, overWalls), out var batch)) return batch;
        var frames = geometry ? null : _assets.ParticleFrames(texGeom);
        var (texture, mesh) = frames is null ? _assets.Particle(texGeom, geometry) : (null, null);
        Material material;
        var blend = geometry ? ParticleBlendMode.Additive
            : ParticleBlend.Of(frames is null ? _assets.ParticleTexture(texGeom).Source?.Flags : frames.Animation.Flags);
        if (geometry)
        {
            material = mesh is null
                ? new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.8f, 0.8f, 0.8f) }
                : mesh.SurfaceGetMaterial(0);
            if (material is StandardMaterial3D surface && _assets.ParticleMeshTexture(texGeom) is { } skin)
                _geometryFrames.Add(surface, skin, _assets.Upload);
        }
        else if (frames is { } animated)
        {
            if (!AnimatedShaders.TryGetValue((blend, overWalls), out var shader))
                AnimatedShaders[(blend, overWalls)] = shader = AnimatedShader(blend, overWalls);
            var shared = new ShaderMaterial
            {
                Shader = shader,
                RenderPriority = blend == ParticleBlendMode.Additive ? ParticleBlend.AdditivePriority : ParticleBlend.AlphaPriority,
            };
            GodotNames.SetShader(shared, "frames", animated.Layers);
            material = shared;
        }
        else
        {
            material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = blend == ParticleBlendMode.Additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
                RenderPriority = blend == ParticleBlendMode.Additive ? ParticleBlend.AdditivePriority : ParticleBlend.AlphaPriority,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                VertexColorUseAsAlbedo = true,
                AlbedoTexture = texture,
                NoDepthTest = overWalls,
                DisableFog = overWalls,   // lens flares: the original draws them with fog off (environment.md "Fog and draw distance")
            };
        }
        batch = new Batch(geometry ? mesh ?? Box : UnitQuad, material, _root, $"{(geometry ? "M3GM" : "TXMP")}{texGeom}",
            sorted: !geometry && blend == ParticleBlendMode.Alpha, animation: frames?.Animation);
        _batches[(geometry, texGeom, overWalls)] = batch;
        return batch;
    }

    private static Vector3 Engine(NVector3 p)
    {
        var e = OniSpace.ToEngine(p);
        return new Vector3(e.X, e.Y, e.Z);
    }

    private static Vector3 ToGodot(NVector3 v) => new(v.X, v.Y, v.Z);

    private static Quaternion ToGodot(System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    /// <summary>An ARGB tint (particles.md §1.3) times the particle's alpha.</summary>
    private static Color Colour(uint argb, float alpha) => new(
        ((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f,
        Math.Clamp((argb >> 24) / 255f * alpha, 0, 1));

    /// <summary>One multimesh: instances written into a float buffer each frame, its capacity doubling as needed.</summary>
    private sealed class Batch
    {
        private readonly MultiMesh _multimesh;
        private readonly MultiMeshInstance3D _instance;
        private readonly bool _sorted;
        private readonly int _stride;
        private float[] _buffer = Array.Empty<float>();
        private float[] _sortedBuffer = Array.Empty<float>();
        private float[] _depths = Array.Empty<float>();
        private int[] _order = Array.Empty<int>();

        /// <param name="sorted">Alpha quads: drawn back to front (R-Blend).</param>
        /// <param name="animation">Each instance chooses a frame of this texture (R-TextureFrame).</param>
        public Batch(Mesh mesh, Material material, Node3D parent, string name, bool sorted = false, TextureAnimation? animation = null)
        {
            _sorted = sorted;
            Animation = animation;
            _stride = animation is null ? Stride : AnimatedStride;
            _multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = animation is not null, Mesh = mesh,
                // Particles fly anywhere in the level: never culled as a whole (recomputing the bounds every frame costs more).
                CustomAabb = new Aabb(-Vector3.One * 1e5f, Vector3.One * 2e5f),
            };
            _instance = new MultiMeshInstance3D
            {
                Name = GodotNames.Of(name), Multimesh = _multimesh, MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            parent.AddChild(_instance);
        }

        public int Count { get; set; }

        /// <summary>The animated texture whose frame each instance chooses; null: a plain batch.</summary>
        public TextureAnimation? Animation { get; }

        public void Add(Basis basis, Vector3 origin, Color colour, int frame = 0)
        {
            if ((Count + 1) * _stride > _buffer.Length) Array.Resize(ref _buffer, Math.Max(_stride * 4, _buffer.Length * 2));
            int i = Count++ * _stride;
            _buffer[i + 0] = basis.X.X; _buffer[i + 1] = basis.Y.X; _buffer[i + 2] = basis.Z.X; _buffer[i + 3] = origin.X;
            _buffer[i + 4] = basis.X.Y; _buffer[i + 5] = basis.Y.Y; _buffer[i + 6] = basis.Z.Y; _buffer[i + 7] = origin.Y;
            _buffer[i + 8] = basis.X.Z; _buffer[i + 9] = basis.Y.Z; _buffer[i + 10] = basis.Z.Z; _buffer[i + 11] = origin.Z;
            _buffer[i + 12] = colour.R; _buffer[i + 13] = colour.G; _buffer[i + 14] = colour.B; _buffer[i + 15] = colour.A;
            if (Animation is not null) _buffer[i + 16] = frame;
        }

        /// <summary>Uploads this frame's instances; 1 when it draws, else 0.</summary>
        /// <param name="look">The view direction: alpha batches sort along it.</param>
        public int Commit(Vector3 look)
        {
            int capacity = _buffer.Length / _stride;
            if (_multimesh.InstanceCount != capacity) _multimesh.InstanceCount = capacity;
            _multimesh.VisibleInstanceCount = Count;
            _instance.Visible = Count > 0;
            if (Count == 0) return 0;
            if (_sorted) SortBackToFront(look);
            RenderingServer.MultimeshSetBuffer(_multimesh.GetRid(), _buffer);
            return 1;
        }

        /// <summary>
        /// Puts the instances in draw order, farthest first (a multimesh draws in buffer order), and places the whole batch
        /// at its mean depth among the other alpha batches: quads of two textures never interleave (R-Blend).
        /// </summary>
        private void SortBackToFront(Vector3 look)
        {
            if (_sortedBuffer.Length != _buffer.Length)
            {
                _sortedBuffer = new float[_buffer.Length];
                _depths = new float[_buffer.Length / _stride];
                _order = new int[_buffer.Length / _stride];
            }
            float sum = 0;
            for (int i = 0; i < Count; i++)
            {
                int at = i * _stride;
                _depths[i] = _buffer[at + 3] * look.X + _buffer[at + 7] * look.Y + _buffer[at + 11] * look.Z;
                sum += _depths[i];
            }
            _instance.SortingOffset = ParticleBlend.SortingOffset(sum / Count);
            ParticleBlend.BackToFront(_depths, _order, Count);
            for (int i = 0; i < Count; i++) Array.Copy(_buffer, _order[i] * _stride, _sortedBuffer, i * _stride, _stride);
            (_buffer, _sortedBuffer) = (_sortedBuffer, _buffer);
        }
    }
}
