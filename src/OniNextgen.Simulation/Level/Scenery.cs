using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// An OBAN played on an object one frame per tick [L]: <see cref="Start"/> plays from a frame; each <see cref="Step"/>
/// moves one frame; at the end a looping animation starts over, a ping-pong one turns back (and forward again at frame
/// 0), any other stops on its last frame (<see cref="Done"/>). An AutoStart animation starts by itself when it is not
/// playing. RandomStart is not drawn: every start is at the given frame (deterministic, nothing in levels 1–2 uses it).
/// </summary>
public sealed partial class ObjectAnimationPlayer(ObjectAnimation animation)
{
    private int _step = 1;

    public ObjectAnimation Animation { get; } = animation;
    public int Frame { get; private set; }
    public bool Playing { get; private set; }

    /// <summary>The animation ran to its end and stopped (until it is started again).</summary>
    public bool Done { get; private set; }

    /// <summary>Playing and not on its last frame: what <c>env_anim_block</c> and <c>env_setanim_block</c> wait for.</summary>
    public bool Busy => Playing && Frame + 1 < Animation.FrameCount;

    public void Start(int frame = 0)
    {
        Frame = Math.Clamp(frame, 0, Math.Max(0, Animation.FrameCount - 1));
        _step = 1;
        Playing = true;
        Done = false;
    }

    public void Step()
    {
        if (!Playing && (Animation.Data.Flags & ObanFlags.AutoStart) != 0) Start();
        if (!Playing) return;
        Frame += _step;
        var flags = Animation.Data.Flags;
        if (Frame >= Animation.FrameCount)
        {
            if ((flags & ObanFlags.PingPong) != 0) (Frame, _step) = (Animation.FrameCount - 1, -1);
            else if ((flags & ObanFlags.Loop) != 0) Frame = 0;
            else Stop();
        }
        else if (Frame < 0)
        {
            if ((flags & ObanFlags.PingPong) != 0) (Frame, _step) = (0, 1);
            else Stop();
        }
    }

    /// <summary>
    /// The object's matrix at the current frame: a Local animation (door panels) is posed in the object's own frame
    /// (<see cref="ObjectAnimation.PoseIn"/>); the others hold level-space matrices (scenery: frame 0 is where the OBOA
    /// object stands).
    /// </summary>
    public Matrix4x4 Pose(Matrix4x4 objectTransform) =>
        Animation.Local ? Animation.PoseIn(objectTransform, Frame) : Animation.Pose(Frame);

    private void Stop()
    {
        Frame = Math.Clamp(Frame, 0, Math.Max(0, Animation.FrameCount - 1));
        Playing = false;
        Done = true;
    }
}

/// <summary>A created scenery object (R-Scenery): its OBOA slot, its animation (if any), whether it is drawn, and where it is.</summary>
public sealed partial class SceneryInstance
{
    internal SceneryInstance(SceneryObject obj)
    {
        Object = obj;
        if (obj.Animation is { } animation) Player = new ObjectAnimationPlayer(animation);
    }

    public SceneryObject Object { get; }
    public ObjectAnimationPlayer? Player { get; internal set; }

    /// <summary><c>obj_hide</c> / <c>obj_show</c>.</summary>
    public bool Visible { get; internal set; } = true;

    /// <summary><c>obj_shade</c> (R-Shade): the colour the object is drawn with (multiplies its texture); null = unshaded (white).</summary>
    public Vector3? Shade { get; internal set; }

    /// <summary>The object's matrix: its animation's pose at the current frame, else its OBOA transform.</summary>
    public Matrix4x4 Transform => Player?.Pose(Object.Transform) ?? Object.Transform;
}

/// <summary>
/// The level's scripted scenery (level-objects.md §5.1, §6): quad groups (R-EnvShow: <c>env_show g 0</c> hides group g's
/// pieces from drawing and from character, shot and line-of-sight collision; showing clears that and repairs broken
/// glass), breakable glass (R-Glass: any particle damage on a pane or a blast touching it breaks that one pane — hidden,
/// passable, <c>glass_shard</c> particles over its area; <c>env_broken</c>), and the animated OBOA objects (R-Scenery:
/// they exist only after <c>obj_create</c>, id ranges are inclusive in either order, an animation advances one frame
/// per tick in the Objects phase; no collision in 5a), and the scripted shades (R-Shade: <c>env_shade a b r g b</c> sets a
/// flat shade on every quad of the groups a…b, <c>obj_shade a b r g b</c> on the created objects a…b; at once, no fade).
/// <c>obj_force_draw</c> and <c>env_texswap</c> stay stubs.
/// </summary>
public sealed partial class Scenery : ILevelSystem, IEnvironmentDamage
{
    /// <summary>The particle class broken glass emits.</summary>
    public const string GlassShardClass = "glass_shard";

    /// <summary>Glass breaks into cells of this size (units), ShardsPerCell shards each (the original at full detail).</summary>
    public const float ShardCell = 15f;

    public const int ShardsPerCell = 5;

    /// <summary>A shard's random speed (units per tick: 10 units per second) and a blast's push off the pane (12 per second).</summary>
    public const float ShardSpeed = 10f / 60, BlastPush = 12f / 60;

    private readonly LevelWorld _world;
    private readonly PieceSwitch _pieces;
    private readonly HashSet<int> _hiddenGroups = new();
    private readonly Dictionary<int, Vector3> _groupShades = new();
    private readonly List<SceneryInstance> _objects = new();
    private readonly List<(PieceKey, int)> _brokenThisTick = new();
    private readonly Dictionary<PieceKey, Vector3[]> _glass = new();   // each pane's triangles, in units
    private readonly Dictionary<PieceKey, (Vector3 Min, Vector3 Max)> _paneBounds = new();   // each pane's box (R-PassGlass)

    public Scenery(LevelWorld world)
    {
        _world = world;
        _pieces = world.Pieces;
        // A pane's triangles, in units, from its shot (else character) collision mesh.
        var level = world.Data.Level;
        foreach (var key in _pieces.Pieces.Glass)
        {
            var faces = level.ShotCollision.Pieces.TryGetValue(key, out var shot) ? shot.Faces
                : level.Collision.Pieces.TryGetValue(key, out var body) ? body.Faces : null;
            if (faces is { Length: >= 3 }) _glass[key] = faces.Select(f => f / OniSpace.Scale).ToArray();
        }
        foreach (var (key, t) in _glass)
            _paneBounds[key] = (t.Aggregate(Vector3.Min) - new Vector3(0.01f), t.Aggregate(Vector3.Max) + new Vector3(0.01f));
    }

    /// <summary>The created objects, in creation order.</summary>
    public IReadOnlyList<SceneryInstance> Objects => _objects;

    /// <summary>The panes broken this tick and the tick (for the glass sounds).</summary>
    public IReadOnlyList<(PieceKey Piece, int Tick)> BrokenThisTick => _brokenThisTick;

    public bool GroupVisible(int group) => !_hiddenGroups.Contains(group);

    /// <summary>R-Shade: the flat shade <c>env_shade</c> gave a quad group (replaces its quads' baked light); null = baked light.</summary>
    public Vector3? GroupShade(int group) => _groupShades.TryGetValue(group, out var shade) ? shade : null;

    /// <summary>The groups <c>env_shade</c> has shaded.</summary>
    public IReadOnlyDictionary<int, Vector3> GroupShades => _groupShades;

    /// <summary>Counts <c>env_shade</c> and <c>obj_shade</c> calls, so a view re-applies shades only after a change.</summary>
    public int ShadeVersion { get; private set; }

    /// <summary><c>env_shade a b r g b</c> (R-Shade): the groups a…b (inclusive, either order) get the flat shade.</summary>
    public void ShadeGroups(int a, int b, Vector3 shade)
    {
        for (int group = Math.Min(a, b); group <= Math.Max(a, b); group++) _groupShades[group] = shade;
        ShadeVersion++;
    }

    /// <summary>R-EnvShow: the group's pieces and its glass panes hide (no drawing, no collision) or show; showing repairs glass.</summary>
    public void Show(int group, bool visible)
    {
        if (visible) _hiddenGroups.Remove(group);
        else _hiddenGroups.Add(group);
        foreach (var key in _pieces.Pieces.InGroup(group))
        {
            _pieces.Set(key, PieceHide.Group, !visible);
            if (visible) _pieces.Set(key, PieceHide.Broken, false);
        }
    }

    public bool IsBreakable(PieceKey piece) => _pieces.Pieces.IsBreakable(piece);

    public bool IsBroken(PieceKey glass) => (_pieces.Reasons(glass) & PieceHide.Broken) != 0;

    /// <summary>A pane neither broken nor hidden with its group (the original's "broken glass" bit covers both).</summary>
    public bool Intact(PieceKey glass) => IsBreakable(glass) && (_pieces.Reasons(glass) & (PieceHide.Broken | PieceHide.Group)) == 0;

    /// <summary>The intact breakable panes of the groups a…b (inclusive), in group order (the playthrough's targets).</summary>
    public IEnumerable<PieceKey> IntactPanes(int from, int to)
    {
        int low = Math.Min(from, to), high = Math.Max(from, to);
        for (int group = low; group <= high; group++)
            foreach (var key in _pieces.Pieces.InGroup(group).Where(Intact))
                yield return key;
    }

    /// <summary>The middle of a pane's triangles (units), or null when its collision mesh is unknown.</summary>
    public Vector3? PaneCenter(PieceKey glass) =>
        _glass.TryGetValue(glass, out var triangles) ? triangles.Aggregate(Vector3.Zero, (sum, v) => sum + v) / triangles.Length : null;

    /// <summary><c>env_broken a b</c>: how many of the groups a…b (inclusive) have no intact breakable pane.</summary>
    public int Broken(int from, int to)
    {
        int low = Math.Min(from, to), high = Math.Max(from, to), intact = 0;
        for (int group = low; group <= high; group++)
            if (_pieces.Pieces.InGroup(group).Any(Intact)) intact++;
        return high - low + 1 - intact;
    }

    public void Damage(PieceKey piece, Vector3 point, Vector3 direction) => Break(piece, null);

    public bool IsShown(PieceKey piece) => _pieces.Visible(piece);

    public void Blast(Vector3 center, float radius, float? push = null)
    {
        foreach (var key in _pieces.Pieces.Glass)
        {
            if (!Intact(key) || !_glass.TryGetValue(key, out var t)) continue;
            float distance = float.PositiveInfinity;
            for (int i = 0; i + 2 < t.Length; i += 3) distance = MathF.Min(distance, Geometry.PointTriangle(center, t[i], t[i + 1], t[i + 2]));
            if (distance <= radius) Break(key, center, push);
        }
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("env_show", "gq_ref:int on_off:int{0 | 1}", c =>
        {
            Show(c.Int(0), c.Int(1) != 0);
            return CommandResult.Done();
        });
        commands.Register("env_broken", "gq_ref:int [gq_endref:int | ]",
            c => CommandResult.Done(BslValue.Of(Broken(c.Int(0), c.Has(1) ? c.Int(1) : c.Int(0)))), BslType.Int);
        commands.Register("obj_create", "obj_id:int [obj_id:int | ]", c =>
        {
            Create(c.Int(0), c.Has(1) ? c.Int(1) : c.Int(0));
            return CommandResult.Done();
        });
        commands.Register("obj_kill", "obj_id:int [obj_id:int | ]", c => Each(c, Kill));
        commands.Register("obj_hide", "obj_id:int [obj_id:int | ]", c => Each(c, o => SetVisible(o, false)));
        commands.Register("obj_show", "obj_id:int [obj_id:int | ]", c => Each(c, o => SetVisible(o, true)));
        commands.Register("env_shade", "gq_ref:int gq_ref:int r:float g:float b:float", c =>
        {
            ShadeGroups(c.Int(0), c.Int(1), new Vector3(c.Float(2), c.Float(3), c.Float(4)));
            return CommandResult.Done();
        });
        commands.Register("obj_shade", "obj_id:int obj_id:int r:float g:float b:float", c =>
        {
            var shade = new Vector3(c.Float(2), c.Float(3), c.Float(4));
            foreach (var o in InRange(c.Int(0), c.Int(1))) o.Shade = shade;
            ShadeVersion++;
            return CommandResult.Done();
        });
        commands.Register("env_anim", "obj_id:int [obj_id:int | ]", c => Animate(c, block: false));
        commands.Register("env_anim_block", "obj_id:int [obj_id:int | ]", c => Animate(c, block: true));
        commands.Register("env_setanim", "obj_id:int object_name:string", c => SetAnimation(c, block: false));
        commands.Register("env_setanim_block", "obj_id:int object_name:string", c => SetAnimation(c, block: true));
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Timer) _brokenThisTick.Clear();
        // After the Objects phase, which places the bodies environment animations and films carry.
        if (phase == LevelPhase.Camera) PassThroughPanes();
        if (phase != LevelPhase.Objects) return;
        foreach (var o in _objects)
        {
            if (o.Player is not { } player) continue;
            bool moving = player.Playing;
            player.Step();
            if (moving || player.Playing) _world.EnvironmentParticles.Follow(o);
        }
    }

    public void Hash(StateHasher hasher)
    {
        foreach (int group in _hiddenGroups.Order()) hasher.Add(group);
        foreach (var o in _objects)
        {
            hasher.Add(o.Object.Index);
            hasher.Add(o.Visible ? 1 : 0);
            hasher.Add(o.Player?.Frame ?? -1);
            hasher.Add(o.Player?.Playing == true ? 1 : 0);
            hasher.Add(o.Player?.Animation.Name);
        }
    }

    /// <summary>The created objects whose script id lies between the two (inclusive, either order).</summary>
    public IEnumerable<SceneryInstance> InRange(int a, int b) =>
        _objects.Where(o => o.Object.ScriptId >= Math.Min(a, b) && o.Object.ScriptId <= Math.Max(a, b)).ToList();

    /// <summary><c>obj_create</c>: every in-use animated OBOA object of the range that does not exist yet, with its particles.</summary>
    public void Create(int a, int b)
    {
        foreach (var obj in _world.Data.Objects.Scenery)
        {
            if (!obj.InUse || obj.ScriptId < Math.Min(a, b) || obj.ScriptId > Math.Max(a, b)) continue;
            if (_objects.Any(o => o.Object == obj)) continue;
            var instance = new SceneryInstance(obj);
            _objects.Add(instance);
            _world.EnvironmentParticles.Add(instance);
        }
    }

    private void Kill(SceneryInstance instance)
    {
        _objects.Remove(instance);
        _world.EnvironmentParticles.Remove(instance);
    }

    private static void SetVisible(SceneryInstance instance, bool visible) => instance.Visible = visible;

    private CommandResult Each(CommandContext call, Action<SceneryInstance> action)
    {
        foreach (var o in InRange(call.Int(0), call.Has(1) ? call.Int(1) : call.Int(0))) action(o);
        return CommandResult.Done();
    }

    /// <summary><c>env_anim a [b]</c>: starts the objects' animations; the <c>_block</c> form first waits while one of them is busy.</summary>
    private CommandResult Animate(CommandContext call, bool block)
    {
        var objects = InRange(call.Int(0), call.Has(1) ? call.Int(1) : call.Int(0)).Where(o => o.Player is not null).ToList();
        if (block && objects.Any(o => o.Player!.Busy)) return CommandResult.Stall;
        foreach (var o in objects) o.Player!.Start();
        return CommandResult.Done();
    }

    /// <summary>
    /// <c>env_setanim id name</c>: the objects with that id get the OBAN <c>name</c> (without its prefix) and start it; the
    /// <c>_block</c> form first waits while their current animation is busy. A missing object or animation is a missing
    /// object (R-MissingIds).
    /// </summary>
    private CommandResult SetAnimation(CommandContext call, bool block)
    {
        int id = call.Int(0);
        var objects = InRange(id, id).ToList();
        if (objects.Count == 0)
        {
            call.Missing("object", id.ToString());
            return CommandResult.Done();
        }
        if (!_world.Data.Objects.Animations.TryGetValue(call.Str(1), out var animation))
        {
            call.Missing("animation", call.Str(1));
            return CommandResult.Done();
        }
        if (block && objects.Any(o => o.Player?.Busy == true)) return CommandResult.Stall;
        foreach (var o in objects)
        {
            o.Player = new ObjectAnimationPlayer(animation);
            o.Player.Start();
        }
        return CommandResult.Done();
    }

    /// <summary>
    /// R-Glass: the pane hides and lets everything through, and <c>glass_shard</c> particles fly from its area: cells of
    /// <see cref="ShardCell"/> units, <see cref="ShardsPerCell"/> shards each at random points, oriented with the pane,
    /// each with a small random velocity; a blast also pushes them off the pane, away from its side, and a GlassCharge
    /// with a <paramref name="push"/> blows them away from its centre at that speed (0: as if shot).
    /// </summary>
    private void Break(PieceKey piece, Vector3? blast, float? push = null)
    {
        if (!Intact(piece)) return;
        _pieces.Set(piece, PieceHide.Broken, true);
        _brokenThisTick.Add((piece, _world.Tick));
        var particles = _world.Combat.Particles;
        if (!_glass.TryGetValue(piece, out var triangles) || particles.Library.Find(GlassShardClass) is not { } shard) return;
        var (p0, sideX, sideZ) = Geometry.Parallelogram(triangles);
        if (sideX.Length() < 1e-3f || Vector3.Cross(sideZ, sideX).Length() < 1e-3f) return;
        var x = Vector3.Normalize(sideX);
        var y = Vector3.Normalize(Vector3.Cross(sideZ, x));
        var z = Vector3.Cross(x, y);
        var orientation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
        var normal = y;
        if (blast is { } center && Vector3.Dot(center - p0, normal) > 0) normal = -normal;   // push away from the blast's side
        int cellsX = Math.Min(50, (int)(sideX.Length() / ShardCell) + 1);
        int cellsZ = Math.Min(50, (int)(sideZ.Length() / ShardCell) + 1);
        var random = particles.Random;
        for (int cz = 0; cz < cellsZ; cz++)
        for (int cx = 0; cx < cellsX; cx++)
        for (int i = 0; i < ShardsPerCell; i++)
        {
            float u = (cx + random.NextSingle()) / cellsX, v = (cz + random.NextSingle()) / cellsZ;
            var at = p0 + sideX * u + sideZ * v;
            var velocity = RandomUnit(random) * (ShardSpeed * random.NextSingle());
            if (blast is { } from)
            {
                if (push is not { } speed) velocity += normal * BlastPush;
                else if (speed > 0 && Vector3.DistanceSquared(at, from) > 1e-6f) velocity += Vector3.Normalize(at - from) * speed;
            }
            particles.Create(shard, at, orientation, velocity, owner: null);
        }
    }

    /// <summary>
    /// R-PassGlass: a character whose body went through an intact pane this tick breaks it, its shards pushed away from
    /// the side it came from. The body is the segment its <see cref="PassGlass.BodyHeight"/> point moved along (from
    /// the previous tick's feet to these); a jump longer than <see cref="PassGlass.MaxStep"/> is a teleport and breaks
    /// nothing. Collision keeps a walking character off glass, so in practice this is scripted motion: a cutscene's
    /// environment animation or film carrying a body through a pane (level 18's intro, Konoko through the skylight).
    /// </summary>
    private void PassThroughPanes()
    {
        if (_glass.Count == 0) return;
        foreach (var f in _world.Combat.Fighters)
        {
            var lift = new Vector3(0, PassGlass.BodyHeight, 0);
            var from = f.Controller.PreviousPosition + lift;
            var to = f.Position + lift;
            float step = Vector3.Distance(from, to);
            if (step < 1e-4f || step > PassGlass.MaxStep) continue;
            var lo = Vector3.Min(from, to);
            var hi = Vector3.Max(from, to);
            foreach (var key in _pieces.Pieces.Glass)
            {
                if (!_glass.TryGetValue(key, out var t) || !Intact(key)) continue;
                var (min, max) = _paneBounds[key];
                if (hi.X < min.X || hi.Y < min.Y || hi.Z < min.Z || lo.X > max.X || lo.Y > max.Y || lo.Z > max.Z) continue;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    if (!Geometry.SegmentCrossesTriangle(from, to, t[i], t[i + 1], t[i + 2])) continue;
                    Break(key, from);
                    break;
                }
            }
        }
    }

    private static Vector3 RandomUnit(Random random)
    {
        float z = random.NextSingle() * 2 - 1, angle = random.NextSingle() * 2 * MathF.PI, r = MathF.Sqrt(1 - z * z);
        return new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), z);
    }
}

/// <summary>R-PassGlass's numbers (level-objects.md §6).</summary>
public static class PassGlass
{
    /// <summary>The body point tested, above the feet (Oni units): the chest, as level 3's bomber trace measured.</summary>
    public const float BodyHeight = 9f;

    /// <summary>A move longer than this in one tick (Oni units) is a teleport, not a passage.</summary>
    public const float MaxStep = 30f;
}

/// <summary>Small geometry helpers for the level systems.</summary>
public static class Geometry
{
    /// <summary>Whether the segment p–q meets the triangle (a, b, c) (Möller–Trumbore, either side).</summary>
    public static bool SegmentCrossesTriangle(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
    {
        var d = q - p;
        var e1 = b - a;
        var e2 = c - a;
        var h = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, h);
        if (MathF.Abs(det) < 1e-8f) return false;
        var s = p - a;
        float u = Vector3.Dot(s, h) / det;
        if (u < 0 || u > 1) return false;
        var k = Vector3.Cross(s, e1);
        float v = Vector3.Dot(d, k) / det;
        if (v < 0 || u + v > 1) return false;
        float t = Vector3.Dot(e2, k) / det;
        return t is >= 0 and <= 1;
    }

    /// <summary>
    /// A quad given as two triangles sharing its diagonal (any vertex order), as a corner and its two sides: the first
    /// shared corner, then the sides to the corner only the first triangle has and to the one only the second has. One
    /// triangle (a, b, c) gives (a, b − a, c − a).
    /// </summary>
    public static (Vector3 Corner, Vector3 SideX, Vector3 SideZ) Parallelogram(IReadOnlyList<Vector3> triangles)
    {
        static bool Same(Vector3 a, Vector3 b) => Vector3.DistanceSquared(a, b) < 1e-6f;
        var first = new[] { triangles[0], triangles[1], triangles[2] };
        if (triangles.Count < 6) return (first[0], first[1] - first[0], first[2] - first[0]);
        var second = new[] { triangles[3], triangles[4], triangles[5] };
        var shared = first.Where(a => second.Any(b => Same(a, b))).ToList();
        var onlyFirst = first.FirstOrDefault(a => !second.Any(b => Same(a, b)));
        var onlySecond = second.FirstOrDefault(b => !first.Any(a => Same(a, b)));
        if (shared.Count != 2) return (first[0], first[1] - first[0], first[2] - first[0]);
        return (shared[0], onlyFirst - shared[0], onlySecond - shared[0]);
    }

    /// <summary>The distance from <paramref name="p"/> to the triangle (a, b, c).</summary>
    public static float PointTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c) => Vector3.Distance(p, ClosestOnTriangle(p, a, b, c));

    /// <summary>The point of the triangle (a, b, c) closest to <paramref name="p"/> (Ericson, Real-Time Collision Detection §5.1.5).</summary>
    public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        var bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        float denom = 1 / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }
}
