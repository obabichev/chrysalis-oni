using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// R-ClearLine (playtest 1, ours): whether two characters see each other through the level: the segment between their
/// pelvises (the feet raised by the pelvis height, <see cref="Pelvis"/>) touches no solid level surface, closed doors
/// included (a closed or still-blocking door's quads are solid, R-DoorBlock). Melee hits and throws need it, so nobody
/// is struck through a wall or a shut door, and the stand-in AI (until milestone 5b's perception) notices only
/// characters it can see.
/// </summary>
public static class LineOfSight
{
    /// <summary>
    /// The character's pelvis height point: its feet raised by its shape's top over the height-per-pelvis ratio.
    /// </summary>
    public static Vector3 Pelvis(Fighter f) =>
        f.Position + new Vector3(0, f.Controller.Shape.Top / f.Controller.Settings.HeightPerPelvis, 0);

    /// <summary>True when nothing solid lies between the two characters' pelvises.</summary>
    public static bool Clear(ICollisionWorld level, Fighter a, Fighter b) => level.Cast(Pelvis(a), Pelvis(b)) is null;
}
