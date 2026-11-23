using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using Matrix4x4 = System.Numerics.Matrix4x4;
using NVector3 = System.Numerics.Vector3;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Draws a <see cref="LevelWorld"/>'s level objects (milestone 5a spec §7.9–§7.11): the OBOA panels of every door that
/// is not closed, posed by the door's frame (R-DoorPanels; a closed door is its environment quads); each console's
/// screen mesh with the texture of its state (R-Console: inactive, active, used); the animated scenery objects the
/// scripts created (R-Scenery, hidden by <c>obj_hide</c>); the laser triggers' base, emitters and beams (red, moving
/// with the sweep); each turret's arm and barrel (its base is level geometry); and, while F9 shows collision, the trigger-volume boxes (enabled green, disabled grey). Door
/// panels and scenery are interpolated between the last two ticks. Everything is unshaded, as the level; panels and
/// scenery never collide (5a). Environment particles are drawn by the <see cref="ParticleView"/>.
/// </summary>
public sealed partial class LevelObjectsView : Node3D
{
    /// <summary>A laser beam's width in units.</summary>
    public const float BeamWidth = 1f;

    private static readonly Color VolumeEnabled = new(0.2f, 1f, 0.3f), VolumeDisabled = new(0.55f, 0.55f, 0.55f);

    private LevelWorld _world = null!;
    private Dictionary<OniTexture, ImageTexture> _textures = new();
    private readonly Dictionary<OniTexture, StandardMaterial3D> _materials = new();
    private readonly MaterialFrames _animated = new();
    private readonly Dictionary<SceneryMesh, Mesh> _meshes = new();
    private readonly List<DoorView> _doors = new();
    private readonly List<ConsoleView> _consoles = new();
    private readonly Dictionary<SceneryInstance, PosedNode> _scenery = new();
    private readonly List<LaserView> _lasers = new();
    private readonly List<TurretView> _turrets = new();
    private MeshInstance3D _beams = null!, _volumes = null!;
    private ImmediateMesh _beamMesh = null!, _volumeMesh = null!;
    private StandardMaterial3D _beamMaterial = null!;

    /// <summary>The trigger-volume boxes are drawn (F9 with the collision view).</summary>
    public bool VolumesVisible { get; private set; }

    /// <summary>
    /// Creates the nodes of <paramref name="world"/>'s doors, consoles and laser triggers; scenery objects get theirs
    /// when the scripts create them. <paramref name="textures"/> is the level's upload cache (shared with the characters).
    /// </summary>
    public void Build(LevelWorld world, Dictionary<OniTexture, ImageTexture> textures)
    {
        _world = world;
        _textures = textures;
        foreach (var door in world.Doors.All)
        {
            if (door.Door.Panel is not { } panel) continue;
            var view = new DoorView(door, Posed(panel, $"Door {door.Id} panel"),
                door.Door.SecondPanel is { } second ? Posed(second, $"Door {door.Id} panel 2") : null);
            view.Snap();
            _doors.Add(view);
        }
        foreach (var console in world.Consoles.All)
        {
            if (console.Console.Class?.Screen is not { } screen) continue;
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
            var node = new MeshInstance3D
            {
                Name = GodotNames.Of($"Console {console.Id} screen"), Mesh = MeshOf(screen), MaterialOverride = material,
                Transform = ToGodot(console.Console.Transform), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(node);
            _consoles.Add(new ConsoleView(console, node, material));
        }
        foreach (var laser in world.System<LaserTriggers>().All)
        {
            var c = laser.Trigger.Class;
            Node3D? baseNode = c?.Base is { } b ? MeshNode(b, $"Laser {laser.Id} base", laser.Transform) : null;
            var emitters = new List<Node3D>();
            if (c?.Emitter is { } emitter)
                for (int i = 0; i < laser.EmitterFrames.Count; i++)
                    emitters.Add(MeshNode(emitter, $"Laser {laser.Id} emitter {i}", laser.EmitterPose(i)));
            _lasers.Add(new LaserView(laser, baseNode, emitters));
        }
        foreach (var turret in world.Turrets.All)
        {
            if (turret.Class is not { } c) continue;
            PosedNode? Part(SceneryMesh? mesh, string name, Matrix4x4 pose) =>
                mesh is null ? null : new PosedNode(MeshNode(mesh, $"Turret {turret.Id} {name}", pose), pose);
            _turrets.Add(new TurretView(turret, Part(c.Arm, "arm", turret.ArmPose), Part(c.Barrel, "barrel", turret.BarrelPose)));
        }
        var beamTexture = world.System<LaserTriggers>().All.Select(l => l.Trigger.Class?.Beam).FirstOrDefault(t => t is not null);
        _beamMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = beamTexture is null ? null : CharacterBuilder.Upload(_textures, beamTexture),
        };
        _beamMesh = new ImmediateMesh();
        _beams = new MeshInstance3D { Name = GodotNames.Of("Laser beams"), Mesh = _beamMesh, MaterialOverride = _beamMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_beams);
        _volumeMesh = new ImmediateMesh();
        _volumes = new MeshInstance3D
        {
            Name = GodotNames.Of("Trigger volumes"), Mesh = _volumeMesh, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
                NoDepthTest = false, DisableFog = true,   // a debug view: never fogged
            },
        };
        AddChild(_volumes);
    }

    /// <summary>After every world tick: the poses of this tick become the interpolation target (doors that just opened snap).</summary>
    public void AfterTick()
    {
        foreach (var door in _doors) door.Advance();
        foreach (var (instance, node) in _scenery) node.Advance(instance.Transform);
        foreach (var view in _turrets)
        {
            view.Arm?.Advance(view.Turret.ArmPose);
            view.Barrel?.Advance(view.Turret.BarrelPose);
        }
    }

    /// <summary>After a restore: whatever interpolates shows the restored pose, with no glide from the pose the constructors left.</summary>
    public void SnapAll()
    {
        foreach (var door in _doors) door.Snap();
        foreach (var (instance, node) in _scenery) node.Snap(instance.Transform);
        foreach (var view in _turrets)
        {
            view.Arm?.Snap(view.Turret.ArmPose);
            view.Barrel?.Snap(view.Turret.BarrelPose);
        }
    }

    /// <summary>Places everything between the previous tick (0) and the last one (1).</summary>
    public void Sync(float alpha)
    {
        alpha = Math.Clamp(alpha, 0, 1);
        foreach (var door in _doors) door.Render(alpha);
        _animated.Apply(Clock);
        foreach (var console in _consoles) console.Render(this);
        SyncScenery(alpha);
        SyncLasers();
        foreach (var view in _turrets)
        {
            view.Arm?.Render(alpha);
            view.Barrel?.Render(alpha);
        }
        if (VolumesVisible) DrawVolumes();
    }

    /// <summary>F9: the trigger-volume boxes on or off.</summary>
    public void SetVolumesVisible(bool visible)
    {
        VolumesVisible = visible;
        if (_volumes is not null) _volumes.Visible = visible;
    }

    private void SyncScenery(float alpha)
    {
        var live = _world.Scenery.Objects;
        foreach (var gone in _scenery.Keys.Where(k => !live.Contains(k)).ToList())
        {
            _scenery[gone].Node.QueueFree();
            _scenery.Remove(gone);
            _shades.Remove(gone);
        }
        foreach (var instance in live)
        {
            if (!_scenery.TryGetValue(instance, out var node))
            {
                _scenery[instance] = node = Posed(instance.Object, $"Object {instance.Object.ScriptId} {instance.Object.Name}");
                node.Advance(instance.Transform);
                node.Advance(instance.Transform);
            }
            node.Node.Visible = instance.Visible;
            if (instance.Visible) node.Render(alpha);
            if (_shades.GetValueOrDefault(instance) != instance.Shade) Shade(instance, node.Node);
        }
    }

    // The obj_shade colour each scenery object is drawn with (R-Shade); absent = unshaded.
    private readonly Dictionary<SceneryInstance, NVector3?> _shades = new();

    /// <summary>R-Shade (<c>obj_shade</c>): the object's meshes drawn with their texture × the shade, or as built for none.</summary>
    private void Shade(SceneryInstance instance, Node3D node)
    {
        _shades[instance] = instance.Shade;
        foreach (var child in node.GetChildren())
        {
            if (child is not MeshInstance3D mesh) continue;
            if (instance.Shade is not { } shade || mesh.Mesh?.GetSurfaceCount() is not > 0
                || mesh.Mesh.SurfaceGetMaterial(0) is not StandardMaterial3D own)
            {
                mesh.MaterialOverride = null;
                continue;
            }
            var shaded = (StandardMaterial3D)own.Duplicate();
            shaded.AlbedoColor = new Color(own.AlbedoColor.R * shade.X, own.AlbedoColor.G * shade.Y, own.AlbedoColor.B * shade.Z, own.AlbedoColor.A);
            mesh.MaterialOverride = shaded;
        }
    }

    private void SyncLasers()
    {
        _beamMesh.ClearSurfaces();
        var camera = GetViewport().GetCamera3D();
        bool any = false;
        foreach (var view in _lasers)
        {
            var laser = view.Laser;
            if (view.Base is { } b) b.Visible = laser.Visible;
            for (int i = 0; i < view.Emitters.Count; i++)
            {
                view.Emitters[i].Visible = laser.Visible;
                if (laser.Visible) view.Emitters[i].Transform = ToGodot(laser.EmitterPose(i));
            }
            if (camera is null || laser.Beams.Count == 0) continue;
            if (!any) _beamMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
            any = true;
            var colour = Colour(laser.Trigger.Object.LaserColor);
            foreach (var (from, to) in laser.Beams) Beam(Engine(from), Engine(to), colour, camera.GlobalPosition);
        }
        if (any) _beamMesh.SurfaceEnd();
    }

    /// <summary>One beam: a quad from <paramref name="a"/> to <paramref name="b"/> turned about its axis toward the eye, U along the beam.</summary>
    private void Beam(Vector3 a, Vector3 b, Color colour, Vector3 eye)
    {
        var axis = b - a;
        if (axis.LengthSquared() < 1e-8f) return;
        var side = axis.Cross(eye - (a + b) / 2);
        if (side.LengthSquared() < 1e-10f) return;
        side = side.Normalized() * (BeamWidth * Formats.Domain.OniSpace.Scale / 2);
        Vector3[] corners = { a - side, b - side, b + side, a - side, b + side, a + side };
        Vector2[] uvs = { new(0, 0), new(1, 0), new(1, 1), new(0, 0), new(1, 1), new(0, 1) };
        for (int i = 0; i < 6; i++)
        {
            _beamMesh.SurfaceSetColor(colour);
            _beamMesh.SurfaceSetUV(uvs[i]);
            _beamMesh.SurfaceAddVertex(corners[i]);
        }
    }

    /// <summary>The twelve edges of every trigger volume's box (the unit cube through <see cref="TriggerVolumeState.BoxToWorld"/>).</summary>
    private void DrawVolumes()
    {
        _volumeMesh.ClearSurfaces();
        var all = _world.System<TriggerVolumes>().All;
        if (all.Count == 0) return;
        _volumeMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        foreach (var volume in all)
        {
            var colour = volume.Enabled ? VolumeEnabled : VolumeDisabled;
            for (int edge = 0; edge < 12; edge++)
            {
                // Edge e runs along axis e / 4 from the corner whose other two coordinates are the bits of e % 4.
                int axis = edge / 4, bits = edge % 4;
                var from = Corner(axis, bits, 0);
                var to = Corner(axis, bits, 1);
                _volumeMesh.SurfaceSetColor(colour);
                _volumeMesh.SurfaceAddVertex(Engine(NVector3.Transform(from, volume.BoxToWorld)));
                _volumeMesh.SurfaceSetColor(colour);
                _volumeMesh.SurfaceAddVertex(Engine(NVector3.Transform(to, volume.BoxToWorld)));
            }
        }
        _volumeMesh.SurfaceEnd();
    }

    private static NVector3 Corner(int axis, int bits, float along)
    {
        float u = bits & 1, v = (bits >> 1) & 1;
        return axis switch { 0 => new NVector3(along, u, v), 1 => new NVector3(u, along, v), _ => new NVector3(u, v, along) };
    }

    /// <summary>A node holding an OBOA object's meshes, posed later (door panels, scenery).</summary>
    private PosedNode Posed(SceneryObject obj, string name)
    {
        var node = new Node3D { Name = GodotNames.Of(name), Visible = false };
        foreach (var mesh in obj.Geometry)
            node.AddChild(new MeshInstance3D { Mesh = MeshOf(mesh), Layers = LevelBuilder.ShadowReceivers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(node);
        return new PosedNode(node, obj.Transform);
    }

    private Node3D MeshNode(SceneryMesh mesh, string name, Matrix4x4 transform)
    {
        var node = new MeshInstance3D { Name = GodotNames.Of(name), Mesh = MeshOf(mesh), Transform = ToGodot(transform),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(node);
        return node;
    }

    /// <summary>An object mesh in engine units with its texture's unshaded material (a checkerboard without one), built once.</summary>
    private Mesh MeshOf(SceneryMesh source)
    {
        if (_meshes.TryGetValue(source, out var cached)) return cached;
        var mesh = CharacterBuilder.BuildMesh(source.Mesh);
        if (mesh.GetSurfaceCount() > 0) mesh.SurfaceSetMaterial(0, MaterialOf(source.Texture));
        return _meshes[source] = mesh;
    }

    private Material MaterialOf(OniTexture? texture)
    {
        if (texture is null) return CharacterBuilder.CreateMaterial(null, LevelBuilder.Checkerboard(), Colors.White);
        if (_materials.TryGetValue(texture, out var material)) return material;
        material = CharacterBuilder.CreateMaterial(texture, CharacterBuilder.Upload(_textures, texture), Colors.White);
        // Panels and screens are thin shells seen from both sides.
        material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _animated.Add(material, texture, frame => CharacterBuilder.Upload(_textures, frame));
        return _materials[texture] = material;
    }

    /// <summary>The ticks animated textures run by (textures.md, Animation), the level's own quads' too.</summary>
    private long Clock => _world.Combat.Particles.Ticks;

    /// <summary>The texture of a console screen's state, null when the level has none of that name.</summary>
    private OniTexture? ScreenTexture(string screen) =>
        screen.Length > 0 && _world.Data.NamedTextures.TryGetValue("TXMP" + screen, out var texture) ? texture : null;

    /// <summary>
    /// An Oni-space object matrix (row vectors, units) as an engine transform: the rotation rows become the basis
    /// columns and the translation is scaled (the meshes are already in engine units).
    /// </summary>
    internal static Transform3D ToGodot(Matrix4x4 m) => new(
        new Basis(new Vector3(m.M11, m.M12, m.M13), new Vector3(m.M21, m.M22, m.M23), new Vector3(m.M31, m.M32, m.M33)),
        Engine(new NVector3(m.M41, m.M42, m.M43)));

    private static Vector3 Engine(NVector3 p)
    {
        var e = Formats.Domain.OniSpace.ToEngine(p);
        return new Vector3(e.X, e.Y, e.Z);
    }

    /// <summary>A TRIG laser colour (B, G, R, A in memory order, so 0xAARRGGBB as a number), opaque.</summary>
    internal static Color Colour(uint argb) => new(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f);

    /// <summary>A node posed by an Oni matrix that changes per tick, drawn between the last two.</summary>
    private sealed class PosedNode(Node3D node, Matrix4x4 start)
    {
        private Matrix4x4 _previous = start, _current = start;
        public Node3D Node { get; } = node;

        public void Advance(Matrix4x4 pose)
        {
            _previous = _current;
            _current = pose;
        }

        public void Snap(Matrix4x4 pose) => _previous = _current = pose;

        public void Render(float alpha) => Node.Transform = ToGodot(Matrix4x4.Lerp(_previous, _current, alpha));
    }

    private sealed class DoorView(DoorState door, PosedNode panel, PosedNode? second)
    {
        private bool _wasOpen;

        public void Snap()
        {
            panel.Snap(door.PanelPose);
            if (door.SecondPanelPose is { } pose) second?.Snap(pose);
            _wasOpen = door.Phase != DoorPhase.Closed;
        }

        public void Advance()
        {
            bool open = door.Phase != DoorPhase.Closed;
            if (open && !_wasOpen) Snap();
            else
            {
                panel.Advance(door.PanelPose);
                if (door.SecondPanelPose is { } pose) second?.Advance(pose);
            }
            _wasOpen = open;
        }

        public void Render(float alpha)
        {
            bool open = door.Phase != DoorPhase.Closed;
            panel.Node.Visible = open;
            if (second is not null) second.Node.Visible = open;
            if (!open) return;
            panel.Render(alpha);
            second?.Render(alpha);
        }
    }

    private sealed class ConsoleView(ConsoleState console, MeshInstance3D node, StandardMaterial3D material)
    {
        private string? _shown;
        private OniTexture? _texture;
        private int _frame;

        public void Render(LevelObjectsView owner)
        {
            string screen = console.Screen;
            if (screen != _shown)
            {
                _shown = screen;
                _texture = owner.ScreenTexture(screen);
                _frame = -1;
                node.Visible = _texture is not null;
                if (_texture is null) material.AlbedoTexture = null;
            }
            if (_texture is null) return;
            // A blinking screen: all consoles showing one texture blink together. Its frames are uploaded when first shown.
            int frame = _texture.Animation?.Frame(owner.Clock, 0) ?? 0;
            if (frame == _frame) return;
            _frame = frame;
            material.AlbedoTexture = CharacterBuilder.Upload(owner._textures, _texture.Frame(frame));
        }
    }

    private sealed record TurretView(TurretState Turret, PosedNode? Arm, PosedNode? Barrel);

    private sealed record LaserView(LaserTriggerState Laser, Node3D? Base, IReadOnlyList<Node3D> Emitters);
}
