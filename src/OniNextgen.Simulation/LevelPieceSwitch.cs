using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>
/// Why a piece is hidden or passable (ruling "Switchable pieces"): Group (<c>env_show g 0</c>, R-EnvShow), Broken (a
/// glass pane, R-Glass), DoorOpen (an open or moving door's quads, R-DoorQuads) hide it; DoorPassable keeps it drawn
/// but lets everything through (doors before the door system takes them over); DoorBlocking keeps a door piece that
/// DoorOpen hides solid (a moving door whose panels still fill the doorway, R-DoorBlock).
/// </summary>
[Flags]
public enum PieceHide
{
    None = 0,
    Group = 1,
    Broken = 2,
    DoorOpen = 4,
    DoorPassable = 8,
    DoorBlocking = 16,
}

/// <summary>
/// The visible/solid state of every switchable piece, from its hide reasons. A piece is visible unless Group, Broken or
/// DoorOpen is set, and solid when not DoorPassable and either visible or hidden only by DoorOpen with DoorBlocking.
/// Changes go to the target at once and are collected for <see cref="DrainChanged"/> (the view updates its meshes from
/// them). Door pieces start DoorPassable, so a level with no door system plays as before: doors drawn closed and open
/// to walk and shoot through.
/// </summary>
public sealed partial class PieceSwitch
{
    private const PieceHide Hiding = PieceHide.Group | PieceHide.Broken | PieceHide.DoorOpen;

    private readonly LevelPieces _pieces;
    private readonly ILevelPieces _target;
    private readonly Dictionary<PieceKey, PieceHide> _reasons = new();
    private readonly List<PieceKey> _changed = new();
    private readonly HashSet<PieceKey> _pending = new();

    public PieceSwitch(LevelPieces pieces, ILevelPieces target)
    {
        _pieces = pieces;
        _target = target;
        foreach (var piece in pieces.All)
        {
            var reasons = piece.Key.Kind == PieceKind.Door ? PieceHide.DoorPassable : PieceHide.None;
            _reasons[piece.Key] = reasons;
            _target.SetPiece(piece.Key, Visible(reasons), Solid(reasons));
        }
    }

    public LevelPieces Pieces => _pieces;

    /// <summary>A piece became solid or passable through <see cref="Set"/> (R-BodyRest: the bodies near it wake). Not raised by a restore.</summary>
    public event Action<PieceKey>? SolidChanged;

    /// <summary>Sets or clears one reason; an unknown piece is ignored. The target hears only real changes.</summary>
    public void Set(PieceKey key, PieceHide reason, bool on)
    {
        if (!_reasons.TryGetValue(key, out var before)) return;
        var after = on ? before | reason : before & ~reason;
        if (after == before) return;
        _reasons[key] = after;
        if (Visible(after) == Visible(before) && Solid(after) == Solid(before)) return;
        _target.SetPiece(key, Visible(after), Solid(after));
        if (Solid(after) != Solid(before)) SolidChanged?.Invoke(key);
        if (_pending.Add(key)) _changed.Add(key);
    }

    public bool Visible(PieceKey key) => _reasons.TryGetValue(key, out var r) && Visible(r);
    public bool Solid(PieceKey key) => _reasons.TryGetValue(key, out var r) && Solid(r);
    public PieceHide Reasons(PieceKey key) => _reasons.GetValueOrDefault(key);

    /// <summary>The pieces whose visibility or solidity changed since the last call, in order of their first change.</summary>
    public IReadOnlyList<PieceKey> DrainChanged()
    {
        var result = _changed.ToList();
        _changed.Clear();
        _pending.Clear();
        return result;
    }

    /// <summary>
    /// The level start without scripts (<see cref="LevelStartScript"/>, docs/formats/collision.md §4.1): of the groups
    /// the start script hides, the pieces that draw nothing (invisible blockers such as level 1's quad 927) get
    /// <see cref="PieceHide.Group"/>; drawn groups stay, because the intro cutscenes show them again before the player
    /// moves. In the shipped levels every start-hidden group is either wholly drawn or wholly invisible.
    /// </summary>
    public void ApplyStartGroups(IReadOnlySet<int> hiddenGroups)
    {
        foreach (int group in hiddenGroups)
            foreach (var key in _pieces.InGroup(group))
                if (_pieces[key] is { Drawn: false }) Set(key, PieceHide.Group, true);
    }

    private static bool Visible(PieceHide reasons) => (reasons & Hiding) == 0;
    private static bool Solid(PieceHide reasons) =>
        (reasons & PieceHide.DoorPassable) == 0
        && (Visible(reasons) || (reasons & (PieceHide.Group | PieceHide.Broken)) == 0 && (reasons & PieceHide.DoorBlocking) != 0);
}
