using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// F11 in Play, <c>--ai-debug</c> (ruling "The AI debug overlay"; spec §3, §4): for every living scripted AI its vision
/// cones at the eye along the view axis (R-Vision: the central sight's reach in green, the peripheral glimpse's in
/// grey-blue, both drawn flat in the axis's horizontal plane out to the central distance), the noise rings of the last
/// <see cref="AiNoiseChannel.RecentTicks"/> ticks (<see cref="AiNoiseChannel.Recent"/>: the noise's radius at its
/// position, coloured by type, fading with age) and a label under the feet: <c>alert · state · top contact strength ·
/// clock</c>. Milestone 5b-2 (ruling "Debug views"): each AI's route (and the player's <c>ai2_movetoflag</c> errand)
/// from its feet through the rest of its room's grid waypoints (small posts) and the later rooms' crossings to the goal
/// (a tall post), coloured by its state (<see cref="RouteColour"/>); a path error is a red cross at the goal it could
/// not reach, a straight walk (no navigation there) a magenta line to it; the label's second line is
/// <see cref="CharacterLabel.Route"/> (<c>route 3/7</c>, <c>wait door 16</c>, <c>yield NAME</c>, <c>nopath …</c>).
/// Milestone 5b-3: while the AI fights hand to hand a further line, <see cref="CharacterLabel.Melee"/> (technique and
/// move, token, last reaction). Drawn through walls; presentation only (never hashed). The drawing is rebuilt once per
/// world tick.
/// </summary>
public sealed partial class AiDebugOverlay : Node3D
{
    /// <summary>Angular steps of a cone's outline and segments of a noise ring.</summary>
    private const int ConeSteps = 24, RingSegments = 32;

    private static readonly Color Central = new(0.3f, 1f, 0.35f, 0.9f), Peripheral = new(0.45f, 0.6f, 1f, 0.55f);

    /// <summary>Oni units the route lines float above the floor.</summary>
    private const float RouteLift = 2f;

    private static readonly Color[] NoiseColours =
    {
        new(0.7f, 0.7f, 0.7f), new(0.4f, 0.9f, 1f), new(1f, 0.85f, 0.2f), new(1f, 0.5f, 0.15f), new(1f, 0.2f, 0.2f),
    };

    private readonly Dictionary<Fighter, Label3D> _labels = new();
    private ImmediateMesh _mesh = null!;
    private int _tick = -1;
    private LevelWorld? _world;

    public override void _Ready()
    {
        _mesh = new ImmediateMesh();
        AddChild(new MeshInstance3D
        {
            Name = "AI debug lines", Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, NoDepthTest = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, DisableFog = true,   // a debug view: never fogged
            },
        });
    }

    /// <summary>Draws <paramref name="world"/>'s AIs (null or hidden: nothing); the labels follow the interpolated positions.</summary>
    public void Sync(LevelWorld? world, float alpha)
    {
        if (world is null || !Visible)
        {
            if (_world is not null) Forget();
            return;
        }
        if (!ReferenceEquals(world, _world)) Forget();
        _world = world;
        var ais = world.Ai.Ais.Where(a => a.Character.Fighter.Alive).ToList();
        foreach (var gone in _labels.Keys.Where(f => ais.All(a => a.Character.Fighter != f)).ToList())
        {
            _labels[gone].QueueFree();
            _labels.Remove(gone);
        }
        bool newTick = world.Tick != _tick;
        _tick = world.Tick;
        foreach (var (character, brain) in ais)
        {
            var fighter = character.Fighter;
            if (!_labels.TryGetValue(fighter, out var label))
            {
                _labels[fighter] = label = new Label3D
                {
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true, FontSize = 24,
                    PixelSize = 0.0012f, Font = UiFonts.Default, OutlineSize = 8, OutlineModulate = new Color(0, 0, 0, 0.8f),
                    VerticalAlignment = VerticalAlignment.Top, Modulate = Central,
                };
                AddChild(label);
                newTick = true;
            }
            if (newTick) label.Text = Line(world, brain);
            var feet = OniSpace.ToEngine(fighter.Controller.InterpolatedPosition(alpha));
            label.Position = new Vector3(feet.X, feet.Y - 0.05f, feet.Z);   // under the feet, clear of the L labels
        }
        if (newTick) Draw(world, ais.Select(a => a.Character.Fighter));
    }

    /// <summary>
    /// The label: <c>high · pursuit · strong · 1234</c> (<see cref="CharacterLabel.Ai"/> and the AI's clock), then its
    /// route line when it follows one (<see cref="CharacterLabel.Route"/>) and its melee line while it fights hand to hand
    /// (<see cref="CharacterLabel.Melee"/>: <c>melee Punch_Cmbo #2 · token · blocked</c>), and with a gun the gun line
    /// (<see cref="CharacterLabel.Gun"/>: <c>gun pistol 7/10 · Shoot · aim · pulls 3 · dodges 0</c>).
    /// </summary>
    public static string Line(LevelWorld world, ScriptedBrain brain)
    {
        string line = $"{CharacterLabel.Ai(brain.Ai)} · {brain.Ai.Clock}";
        if (CharacterLabel.Route(world, CharacterLabel.MoverOf(world, brain.Character.Fighter)) is { } route) line += $"\n{route}";
        if (CharacterLabel.Melee(brain) is { } melee) line += $"\nmelee {melee}";
        return CharacterLabel.Gun(brain) is { } gun ? $"{line}\ngun {gun}" : line;
    }

    /// <summary>
    /// A route's colour by its state: walking cyan, waiting for a door yellow, yielding orange, queued for the budget
    /// grey, failed red, walking straight magenta.
    /// </summary>
    public static Color RouteColour(NavMoveState state) => state switch
    {
        NavMoveState.WaitingForDoor => new Color(1f, 0.9f, 0.2f),
        NavMoveState.Yielding => new Color(1f, 0.55f, 0.15f),
        NavMoveState.Planning => new Color(0.6f, 0.6f, 0.6f),
        NavMoveState.Failed => new Color(1f, 0.15f, 0.15f),
        NavMoveState.Straight => new Color(1f, 0.3f, 1f),
        _ => new Color(0.3f, 0.95f, 1f),
    };

    private void Forget()
    {
        foreach (var label in _labels.Values) label.QueueFree();
        _labels.Clear();
        _mesh.ClearSurfaces();
        _world = null;
        _tick = -1;
    }

    private void Draw(LevelWorld world, IEnumerable<Fighter> ais)
    {
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        int vertices = 0;
        foreach (var fighter in ais)
        {
            var cone = fighter.Setup.Ai.Vision;
            var eye = AiVision.Eye(fighter);
            var axis = AiVision.Axis(fighter);
            float heading = MathF.Atan2(axis.X, axis.Z);
            vertices += Cone(eye, heading, cone, peripheral: true);
            vertices += Cone(eye, heading, cone, peripheral: false);
            vertices += Route(world, fighter);
        }
        if (world.Player is { } player) vertices += Route(world, player);   // her ai2_movetoflag errand
        foreach (var noise in world.Noise.Recent)
        {
            float age = Math.Clamp((world.Tick - noise.Tick) / (float)AiNoiseChannel.RecentTicks, 0, 1);
            var colour = NoiseColours[Math.Clamp((int)noise.Type, 0, NoiseColours.Length - 1)] with { A = 1 - age };
            vertices += Ring(noise.Position + new NVector3(0, 1, 0), noise.Radius, colour);
        }
        if (vertices == 0) Line(NVector3.Zero, NVector3.Zero, Colors.Transparent);   // a surface needs a vertex
        _mesh.SurfaceEnd();
    }

    /// <summary>
    /// The route of <paramref name="fighter"/>'s mover (<see cref="CharacterLabel.MoverOf"/>): feet → the remaining grid
    /// waypoints of the room being walked (on its floor) → each later room's crossing → the goal; a path error's cross,
    /// a straight walk's line. Returns the vertices added.
    /// </summary>
    private int Route(LevelWorld world, Fighter fighter)
    {
        if (CharacterLabel.MoverOf(world, fighter) is not { } mover) return 0;
        var colour = RouteColour(mover.State);
        var feet = fighter.Position + new NVector3(0, RouteLift, 0);
        var goal = mover.Goal + new NVector3(0, RouteLift, 0);
        switch (mover.State)
        {
            case NavMoveState.Failed:
                Line(goal + new NVector3(-4, 0, -4), goal + new NVector3(4, 0, 4), colour);
                Line(goal + new NVector3(-4, 0, 4), goal + new NVector3(4, 0, -4), colour);
                Line(goal, goal + new NVector3(0, 12, 0), colour);
                return 6;
            case NavMoveState.Straight:
                Line(feet, goal, colour);
                return 2;
        }
        if (mover.Route is not { } route) return 0;
        int count = 0;
        var previous = feet;
        if (mover.Leg < route.Legs.Count)
        {
            var room = world.Nav.Graph.Rooms[route.Legs[mover.Leg].Room];
            for (int i = mover.Waypoint; i < mover.Waypoints.Count; i++)
            {
                var w = mover.Waypoints[i];
                var point = new NVector3(w.X, NavGraph.FloorAt(room, w) + RouteLift, w.Y);
                Line(previous, point, colour);
                Line(point, point + new NVector3(0, 3, 0), colour);
                previous = point;
                count += 4;
            }
        }
        // The current room's crossing is its last waypoint while some are left; the last room's "crossing" is the goal.
        for (int leg = mover.Waypoint < mover.Waypoints.Count ? mover.Leg + 1 : mover.Leg; leg < route.Legs.Count - 1; leg++)
        {
            var crossing = route.Legs[leg].Crossing + new NVector3(0, RouteLift, 0);
            Line(previous, crossing, colour);
            Line(crossing, crossing + new NVector3(0, 6, 0), colour);
            previous = crossing;
            count += 4;
        }
        var end = route.Goal + new NVector3(0, RouteLift, 0);
        Line(previous, end, colour);
        Line(end, end + new NVector3(0, 12, 0), colour);
        return count + 4;
    }

    /// <summary>A cone's outline in the horizontal plane: from the eye out along the reach at each angle and back.</summary>
    private int Cone(NVector3 eye, float heading, OnccVision cone, bool peripheral)
    {
        float max = MathF.Acos(Math.Clamp(peripheral ? cone.PeripheralMax : cone.CentralMax, -1, 1));
        var colour = peripheral ? Peripheral : Central;
        var previous = eye;
        int count = 0;
        for (int i = 0; i <= ConeSteps; i++)
        {
            float angle = -max + 2 * max * i / ConeSteps, cos = MathF.Cos(angle);
            float reach = Math.Min(cone.CentralDistance,
                peripheral ? AiVision.PeripheralLimit(cone, cos) : AiVision.CentralLimit(cone, cos));
            var point = eye + new NVector3(MathF.Sin(heading + angle), 0, MathF.Cos(heading + angle)) * reach;
            Line(previous, point, colour);
            previous = point;
            count += 2;
        }
        Line(previous, eye, colour);
        return count + 2;
    }

    private int Ring(NVector3 at, float radius, Color colour)
    {
        for (int i = 0; i < RingSegments; i++)
        {
            float a = MathF.Tau * i / RingSegments, b = MathF.Tau * (i + 1) / RingSegments;
            Line(at + new NVector3(MathF.Sin(a), 0, MathF.Cos(a)) * radius, at + new NVector3(MathF.Sin(b), 0, MathF.Cos(b)) * radius, colour);
        }
        return RingSegments * 2;
    }

    private void Line(NVector3 from, NVector3 to, Color colour)
    {
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(from));
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(to));
    }

    private static Vector3 Engine(NVector3 oni)
    {
        var e = OniSpace.ToEngine(oni);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
