using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Where a door is in its cycle (R-DoorTiming): shut, moving out to the open frame, held open, moving back.</summary>
public enum DoorPhase { Closed, Opening, Open, Closing }

/// <summary>
/// One door in play (level-objects.md §2): its DOOR object, class animation and OBOA panels, its phase and animation
/// frame (0 → the class's open frame while opening, open frame → last frame while closing; one frame per tick), how
/// long it has been held open, its lock and jam, and its piece (the door's environment quads, R-DoorQuads).
/// </summary>
public sealed partial class DoorState
{
    internal DoorState(LevelDoor door, Vector3? boundsMin, Vector3? boundsMax)
    {
        Door = door;
        Piece = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
        BoundsMin = boundsMin;
        BoundsMax = boundsMax;
        var turn = LevelObjects.Transform(Vector3.Zero, door.Object.Rotation);
        Normal = Vector3.TransformNormal(Vector3.UnitZ, turn);
        _blockingFrames = BlockingFrames();
    }

    /// <summary>
    /// R-DoorBlock: the share of the panels' full travel (frame 0 → open frame) below which they still fill the
    /// doorway.
    /// </summary>
    public const float PassableTravel = 0.5f;

    private readonly bool[] _blockingFrames;

    public LevelDoor Door { get; }
    public int Id => Door.Object.DoorId;
    public DoorPhase Phase { get; internal set; }

    /// <summary>The class animation's frame the panels are posed at (0 when closed).</summary>
    public int Frame { get; internal set; }

    /// <summary>Ticks since the door reached its open frame (the hold: <see cref="Doors.HoldTicks"/>).</summary>
    public int HeldTicks { get; internal set; }

    public bool Locked { get; internal set; }

    /// <summary>Jammed doors never open or close by themselves (<c>door_jam</c>); scripts still move them.</summary>
    public bool Jammed { get; internal set; }

    /// <summary>A Manual door opens only through the use key while it is shut.</summary>
    public bool Manual => (Door.Object.Flags & DoorFlags.Manual) != 0;

    /// <summary>
    /// The door's environment quads: drawn and solid while closed, hidden while open or moving, and still solid while
    /// moving and <see cref="Blocking"/>.
    /// </summary>
    public PieceKey Piece { get; }

    /// <summary>
    /// R-DoorBlock: an opening or closing door whose panels have travelled less than <see cref="PassableTravel"/> of
    /// their way to the open frame still blocks the doorway (its hidden quads stay solid).
    /// </summary>
    public bool Blocking => (Phase is DoorPhase.Opening or DoorPhase.Closing) && BlocksAt(Frame);

    /// <summary>
    /// R-HearingInterim: the door is shut, or opening or closing while its panels still fill the doorway
    /// (<see cref="Blocking"/>); a noise crossing it passes only by the class's AI sound rules.
    /// </summary>
    public bool Closed => Phase == DoorPhase.Closed || Blocking;

    /// <summary>
    /// R-HearingInterim: whether the segment from <paramref name="from"/> to <paramref name="to"/> passes through the box
    /// of the door's quads inflated by <see cref="CrossMargin"/> on every side (false for a door without quads).
    /// </summary>
    public bool Crosses(Vector3 from, Vector3 to)
    {
        if (BoundsMin is not { } min || BoundsMax is not { } max) return false;
        min -= new Vector3(CrossMargin);
        max += new Vector3(CrossMargin);
        var d = to - from;
        float near = 0, far = 1;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis switch { 0 => from.X, 1 => from.Y, _ => from.Z };
            float v = axis switch { 0 => d.X, 1 => d.Y, _ => d.Z };
            float lo = axis switch { 0 => min.X, 1 => min.Y, _ => min.Z };
            float hi = axis switch { 0 => max.X, 1 => max.Y, _ => max.Z };
            if (MathF.Abs(v) < 1e-12f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }
            float t1 = (lo - o) / v, t2 = (hi - o) / v;
            if (t1 > t2) (t1, t2) = (t2, t1);
            near = MathF.Max(near, t1);
            far = MathF.Min(far, t2);
            if (near > far) return false;
        }
        return true;
    }

    /// <summary>How far <see cref="Crosses"/> inflates the box of the door's quads (Oni units).</summary>
    public const float CrossMargin = 1;

    /// <summary>Whether the panels at a frame of the class animation still fill the doorway (R-DoorBlock).</summary>
    public bool BlocksAt(int frame) => frame >= 0 && frame < _blockingFrames.Length && _blockingFrames[frame];

    /// <summary>The first panel's matrix at the current frame (posed in its own OBOA transform, ruling "Door panels").</summary>
    public Matrix4x4 PanelPose => Pose(Door.Panel);

    /// <summary>The second panel's matrix (double doors; its OBOA transform already carries the 180° turn).</summary>
    public Matrix4x4? SecondPanelPose => Door.SecondPanel is null ? null : Pose(Door.SecondPanel);

    /// <summary>
    /// Opening, held for less than <see cref="Doors.HoldTicks"/>, or closing: proximity and locks do not move a busy
    /// door.
    /// </summary>
    public bool Busy => Phase is DoorPhase.Opening or DoorPhase.Closing || Phase == DoorPhase.Open && HeldTicks < Doors.HoldTicks;

    /// <summary>The box around the door's character-colliding quads (Oni units; null: it has none).</summary>
    internal Vector3? BoundsMin { get; }
    internal Vector3? BoundsMax { get; }

    /// <summary>The door plane's normal (its local +Z): the OneWay side test.</summary>
    internal Vector3 Normal { get; }

    /// <summary>
    /// [L]: a jammed door opens for nobody; an unlocked door for everyone; a locked OneWay door for characters on its
    /// open side (the local +Z side of the door plane through its position, the other side with Reverse); keys are
    /// never given, so a locked door with a key id stays shut (R-DoorTiming).
    /// </summary>
    public bool CanOpen(Fighter fighter)
    {
        if (Jammed) return false;
        if (!Locked) return true;
        if ((Door.Object.Flags & DoorFlags.OneWay) == 0) return false;
        bool front = Vector3.Dot(Normal, fighter.Position - Door.Object.Position) > 0;
        return (Door.Object.Flags & DoorFlags.Reverse) != 0 ? !front : front;
    }

    /// <summary>Whether the 3-D distance from the character's feet to the door position is below the activation radius.</summary>
    internal bool Near(Fighter fighter) =>
        Vector3.DistanceSquared(fighter.Position, Door.Object.Position) < Door.Object.SquaredActivationRadius;

    /// <summary>R-DoorClear: whether the character's capsule (with a unit of margin) overlaps the box of the door's quads.</summary>
    internal bool InDoorway(Fighter fighter)
    {
        if (BoundsMin is not { } min || BoundsMax is not { } max) return false;
        var shape = fighter.Controller.Shape;
        float margin = shape.Radius + 1;
        var p = fighter.Position;
        if (p.Y + shape.Top < min.Y || p.Y + shape.Bottom > max.Y) return false;
        float dx = MathF.Max(0, MathF.Max(min.X - p.X, p.X - max.X));
        float dz = MathF.Max(0, MathF.Max(min.Z - p.Z, p.Z - max.Z));
        return dx * dx + dz * dz < margin * margin;
    }

    private Matrix4x4 Pose(SceneryObject? panel)
    {
        if (panel is null) return Matrix4x4.Identity;
        return Door.Class?.Animation is { } animation ? animation.PoseIn(panel.Transform, Frame) : panel.Transform;
    }

    /// <summary>
    /// R-DoorBlock, per frame of the class animation: the panels' travel is how far the corners of the door's quad box
    /// have moved from the closed pose (the first panel's motion, frame 0 → frame, applied to the box: a slide moves
    /// every corner alike, a swing moves the free edge most); a frame blocks while that travel is below
    /// <see cref="PassableTravel"/> of the travel at the open frame. A door without quads or animation never blocks.
    /// </summary>
    private bool[] BlockingFrames()
    {
        if (Door.Class?.Animation is not { } animation || BoundsMin is not { } min || BoundsMax is not { } max)
            return Array.Empty<bool>();
        var at = Door.Panel?.Transform ?? Matrix4x4.Identity;
        if (!Matrix4x4.Invert(animation.PoseIn(at, 0), out var closed)) return Array.Empty<bool>();
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
        float Travel(int frame)
        {
            var move = closed * animation.PoseIn(at, frame);
            float most = 0;
            foreach (var c in corners) most = MathF.Max(most, Vector3.Distance(Vector3.Transform(c, move), c));
            return most;
        }
        float passable = PassableTravel * Travel(animation.HalfStopFrame);
        var frames = new bool[animation.FrameCount];
        if (passable <= 1e-3f) return frames;
        for (int f = 0; f < frames.Length; f++) frames[f] = Travel(f) < passable;
        return frames;
    }
}

/// <summary>
/// The level's doors (R-DoorTiming, R-DoorPanels, R-DoorQuads, R-DoorClear, R-DoorBlock; level-objects.md §2.6) [L],
/// stepped in the Doors phase. Taking over the door pieces, the system clears their DoorPassable reason: a closed
/// door's quads are drawn and stop characters and shots; an opening, open or closing door's are hidden (DoorOpen) and
/// its panels move, but a moving door's quads stay solid (DoorBlocking) while its panels are less than half way open.
/// Each tick a moving door advances one frame: an opening one reaches the class's open frame (50) and is then held
/// open for at least <see cref="HoldTicks"/>; a closing one reaches the last frame (100) and shuts. A door that is not
/// busy runs the proximity test unless it is jammed, or closed and Manual, or locked (and neither OneWay nor keyed):
/// the first living character whose feet are within the activation radius and who may open it opens a closed door;
/// with nobody qualifying an open door closes. So locking an open door does not close it at once, but it closes as
/// soon as its hold is over, whoever stands near. R-DoorClear (ours: the panels do not collide): a closing door does
/// not advance while a living character stands in its doorway, so it waits (open, quads hidden) until the doorway is
/// clear and nobody ever ends inside the restored quads. <c>door_open</c>/<c>door_close</c> move a door whatever its
/// lock or jam (a moving door turns back from the mirrored frame); <c>door_lock</c>/<c>door_unlock</c> (65535: every
/// door) set the lock only. Opening runs the door's event list with the opener. With <c>unlockAll</c> (ruling
/// "--no-scripts") every door starts unlocked and unjammed.
/// </summary>
public sealed partial class Doors : ILevelSystem
{
    /// <summary>The fewest ticks a door stays at its open frame (3 s) [L].</summary>
    public const int HoldTicks = 180;

    /// <summary>The door id that addresses every door (<c>door_lock 65535</c>).</summary>
    public const int AllDoors = 65535;

    /// <summary>A manual door must lie within this angle (radians, about 80°) of the character's facing, seen from her pelvis [L].</summary>
    public const float FaceAngle = 1.4f;

    private readonly LevelWorld _world;
    private readonly List<DoorState> _all = new();

    public Doors(LevelWorld world, bool unlockAll)
    {
        _world = world;
        var faces = world.Data.Level.Collision.Pieces;
        foreach (var door in world.Data.Objects.Doors)
        {
            var key = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
            Vector3? min = null, max = null;
            if (faces.TryGetValue(key, out var piece) && piece.Faces.Length > 0)
            {
                min = new Vector3(float.MaxValue);
                max = new Vector3(float.MinValue);
                foreach (var f in piece.Faces)
                {
                    min = Vector3.Min(min.Value, f / OniSpace.Scale);
                    max = Vector3.Max(max.Value, f / OniSpace.Scale);
                }
            }
            var state = new DoorState(door, min, max)
            {
                Locked = !unlockAll && (door.Object.Flags & DoorFlags.InitialLocked) != 0,
                Jammed = !unlockAll && (door.Object.Flags & DoorFlags.Jammed) != 0,
            };
            _all.Add(state);
            world.Pieces.Set(state.Piece, PieceHide.DoorPassable, false);
            world.Pieces.Set(state.Piece, PieceHide.DoorOpen, false);
        }
        world.OnObjectEvent(ObjectEventType.LockDoor, (e, _) => Lock(e.TargetId, true));
        world.OnObjectEvent(ObjectEventType.UnlockDoor, (e, _) => Lock(e.TargetId, false));
    }

    public IReadOnlyList<DoorState> All => _all;

    /// <summary>Raised when a door starts opening or closing, reaches its open frame or shuts (with the new phase).</summary>
    public event Action<DoorState, DoorPhase>? PhaseChanged;

    /// <summary>Raised when a lock really changes (true: locked); the original plays <c>door_lock</c>/<c>door_unlock</c>.</summary>
    public event Action<DoorState, bool>? LockChanged;

    /// <summary>Raised by <see cref="TryOpenManual"/> (true: it opens, <c>door_success</c>; false: <c>door_fail</c>).</summary>
    public event Action<DoorState, bool>? ManualUsed;

    /// <summary>The doors with a script id (<see cref="AllDoors"/>: every door).</summary>
    public IEnumerable<DoorState> WithId(int id) => id == AllDoors ? _all : _all.Where(d => d.Id == id);

    /// <summary>
    /// The door the use key would try [L]: among doors not open or opening, within the activation radius, whose position
    /// lies within <see cref="FaceAngle"/> of the facing seen from the pelvis, and that are Manual or that the character
    /// cannot open (a locked automatic door answers the key with a failure), one she can open first, then the most
    /// frontal. Null when there is none.
    /// </summary>
    public DoorState? ManualDoorFor(Fighter fighter)
    {
        var pelvis = fighter.Position + new Vector3(0, fighter.Controller.Shape.Top / fighter.Controller.Settings.HeightPerPelvis, 0);
        var facing = new Vector3(MathF.Sin(fighter.Facing), 0, MathF.Cos(fighter.Facing));
        DoorState? best = null;
        bool bestCanOpen = false;
        float bestAngle = float.MaxValue;
        foreach (var d in _all)
        {
            if (d.Phase is DoorPhase.Opening or DoorPhase.Open || !d.Near(fighter)) continue;
            var to = d.Door.Object.Position - pelvis;
            float angle = to.LengthSquared() < 1e-12f ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(to), facing), -1, 1));
            if (angle > FaceAngle) continue;
            bool canOpen = d.CanOpen(fighter);
            if (!d.Manual && canOpen) continue;
            if (bestCanOpen && !canOpen) continue;
            if (bestCanOpen == canOpen && angle > bestAngle) continue;
            (best, bestCanOpen, bestAngle) = (d, canOpen, angle);
        }
        return best;
    }

    /// <summary>The use key on a door: it opens if the character may open it; either way <see cref="ManualUsed"/> tells the sounds.</summary>
    public bool TryOpenManual(Fighter fighter, DoorState door)
    {
        bool ok = door.CanOpen(fighter);
        ManualUsed?.Invoke(door, ok);
        if (ok) Open(door, fighter);
        return ok;
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("door_lock", "door_id:int", c => Command(c, d => SetLock(d, true), all: true));
        commands.Register("door_unlock", "door_id:int", c => Command(c, d => SetLock(d, false), all: true));
        commands.Register("door_open", "door_id:int", c => Command(c, d => Open(d, null)));
        commands.Register("door_close", "door_id:int", c => Command(c, Close));
        commands.Register("door_jam", "door_id:int", c => Command(c, d => d.Jammed = true));
        commands.Register("door_unjam", "door_id:int", c => Command(c, d => d.Jammed = false));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Doors) return;
        foreach (var d in _all) Update(d);
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var d in _all)
        {
            hasher.Add((int)d.Phase);
            hasher.Add(d.Frame);
            hasher.Add(d.HeldTicks);
            hasher.Add((d.Locked ? 1 : 0) | (d.Jammed ? 2 : 0));
        }
    }

    /// <summary>
    /// Opens a door (proximity, the use key, <c>door_open</c>): a shut door hides its quads and starts at frame 0, a
    /// closing one turns back from the mirrored frame; an opening or open one is left alone. The event list runs with
    /// the opener. A door whose class has no animation never opens [L].
    /// </summary>
    internal void Open(DoorState d, Fighter? who)
    {
        if (d.Phase is DoorPhase.Opening or DoorPhase.Open || d.Door.Class?.Animation is not { } animation) return;
        d.Frame = d.Phase == DoorPhase.Closing ? LastFrame(animation) - d.Frame : 0;
        d.HeldTicks = 0;
        _world.Pieces.Set(d.Piece, PieceHide.DoorOpen, true);
        SetPhase(d, d.Frame >= animation.HalfStopFrame ? DoorPhase.Open : DoorPhase.Opening);
        SyncBlocking(d);
        _world.RunEvents(d.Door.Object.Events, who, $"door {d.Id}");
    }

    /// <summary>Closes a door (proximity, <c>door_close</c>): an open one starts back from the open frame, an opening one from the mirrored frame.</summary>
    internal void Close(DoorState d)
    {
        if (d.Phase is DoorPhase.Closed or DoorPhase.Closing || d.Door.Class?.Animation is not { } animation) return;
        if (d.Phase == DoorPhase.Opening) d.Frame = LastFrame(animation) - d.Frame;
        SetPhase(d, DoorPhase.Closing);
        SyncBlocking(d);
    }

    /// <summary>R-DoorBlock: a moving door's hidden quads stay solid while its panels still fill the doorway.</summary>
    private void SyncBlocking(DoorState d) => _world.Pieces.Set(d.Piece, PieceHide.DoorBlocking, d.Blocking);

    private static int LastFrame(ObjectAnimation animation) => animation.FrameCount - 1;

    /// <summary>One tick of a door: the animation, the hold, then proximity when it is not busy (R-DoorTiming, R-DoorClear).</summary>
    private void Update(DoorState d)
    {
        if (d.Door.Class?.Animation is not { } animation) return;
        switch (d.Phase)
        {
            case DoorPhase.Opening:
                if (++d.Frame < animation.HalfStopFrame)
                {
                    SyncBlocking(d);
                    return;
                }
                d.Frame = animation.HalfStopFrame;
                d.HeldTicks = 0;
                SetPhase(d, DoorPhase.Open);
                SyncBlocking(d);
                return;
            case DoorPhase.Open:
                if (d.HeldTicks < HoldTicks) d.HeldTicks++;
                if (d.Busy) return;
                break;
            case DoorPhase.Closing:
                if (_world.Combat.Fighters.Any(f => f.Alive && d.InDoorway(f))) return;   // R-DoorClear: wait
                if (++d.Frame < LastFrame(animation))
                {
                    SyncBlocking(d);
                    return;
                }
                d.Frame = 0;
                d.HeldTicks = 0;
                _world.Pieces.Set(d.Piece, PieceHide.DoorOpen, false);
                SetPhase(d, DoorPhase.Closed);
                SyncBlocking(d);
                break;
        }
        if (d.Phase == DoorPhase.Open && d.Locked && !d.Jammed && KeepsFight(d)) return;   // R-LockedDoorKeepsFight
        if (d.Jammed || d.Phase == DoorPhase.Closed && d.Manual || d.Locked && !MayOpenLocked(d)) Proximity(d, null);
        else Proximity(d, _world.Combat.Fighters.FirstOrDefault(f => f.Alive && d.Near(f) && d.CanOpen(f)));
    }

    /// <summary>
    /// R-LockedDoorKeepsFight (ours, play-through 5): a locked door that stands open does not shut while a living AI that fights
    /// or pursues the player (<see cref="AiState.Combat"/> or <see cref="AiState.Pursuit"/> with her as its focus) stands in a
    /// room the door joins, on the other side of the door's plane from her. Once none does, it shuts as before. In the original
    /// the hold's end shuts it whoever stands near; level 14's <c>closethedoor</c> locks door 36 behind the first ambusher out,
    /// and the second, firing at her through the doorway from inside, was shut in for good: only both deaths unlock it.
    /// </summary>
    private bool KeepsFight(DoorState d)
    {
        if (_world.Player is not { Alive: true } her || !_world.Nav.Available) return false;
        var graph = _world.Nav.Graph;
        var connections = graph.ConnectionsOf(d);
        if (connections.Count == 0) return false;
        float side = Vector3.Dot(d.Normal, her.Position - d.Door.Object.Position);
        foreach (var (character, brain) in _world.Ai.Ais)
        {
            var f = character.Fighter;
            if (!f.Alive || brain.Ai.State is not (AiState.Combat or AiState.Pursuit)) continue;
            if (brain.Ai.CombatTarget != her && brain.Ai.Focus?.Character != her) continue;
            if (Vector3.Dot(d.Normal, f.Position - d.Door.Object.Position) * side >= 0) continue;
            int room = _world.Nav.PeekRoomOf(f);
            foreach (int c in connections)
                if (graph.Connections[c].From == room || graph.Connections[c].To == room) return true;
        }
        return false;
    }

    /// <summary>A locked door still runs proximity when it is OneWay (or keyed, which never opens it) [L].</summary>
    private static bool MayOpenLocked(DoorState d) => (d.Door.Object.Flags & DoorFlags.OneWay) != 0 || d.Door.Object.KeyId != 0;

    /// <summary>The proximity result: a qualifying character opens a shut door; nobody closes an open one (never a jammed one).</summary>
    private void Proximity(DoorState d, Fighter? opener)
    {
        if (d.Jammed) return;
        if (opener is not null)
        {
            if (d.Phase == DoorPhase.Closed) Open(d, opener);
        }
        else if (d.Phase == DoorPhase.Open) Close(d);
    }

    private void SetPhase(DoorState d, DoorPhase phase)
    {
        d.Phase = phase;
        PhaseChanged?.Invoke(d, phase);
    }

    private void SetLock(DoorState d, bool locked)
    {
        if (d.Locked == locked) return;
        d.Locked = locked;
        LockChanged?.Invoke(d, locked);
    }

    private void Lock(int id, bool locked)
    {
        foreach (var d in WithId(id).ToList()) SetLock(d, locked);
    }

    /// <summary>Applies the command to the door(s) with the id; an id the level lacks is a missing object (R-MissingIds).</summary>
    private CommandResult Command(CommandContext call, Action<DoorState> action, bool all = false)
    {
        int id = call.Int(0);
        var doors = (all ? WithId(id) : _all.Where(d => d.Id == id)).ToList();
        if (doors.Count == 0) call.Missing("door", id.ToString());
        foreach (var d in doors) action(d);
        return CommandResult.Done();
    }
}
