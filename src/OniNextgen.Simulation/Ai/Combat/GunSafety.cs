using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The AI's line of fire (ai.md §4.1 [L]; ruling "The line of fire"): before it pulls, the segment from its weapon hand
/// to its aim point must meet no level geometry but breakable glass (shooting treats glass as shoot-through, ai.md
/// §2.1) and pass no living friend of the shooter: one whose pelvis lies within <see cref="FriendRadius"/> units across
/// and <see cref="FriendHeight"/> up or down of the segment's nearest point (our reading of "4-unit radius, 8 high").
/// The shooter and its target are never in the way of themselves.
/// </summary>
public static class GunSafety
{
    public const float FriendRadius = 4, FriendHeight = 8;

    /// <summary>A cast that met glass goes on from this far behind it.</summary>
    public const float GlassStep = 0.1f;

    /// <summary>
    /// Ours (measured, 5b-4 Task 11): a shot leaves in its emitter's cone (w2: 4° + 1° × the class's 3), so one aimed clear of a
    /// friend's <see cref="FriendRadius"/> could still hit it. A pull also keeps the cone's width at the friend's distance clear,
    /// up to this many units more: beyond that a far friend beside the target would stop all fire, and such a stray is rare.
    /// </summary>
    public const float ConeMarginMax = 4;

    public static bool ClearShot(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to, out Fighter? friend)
    {
        friend = null;
        if (WallInLine(world, from, to)) return false;
        friend = FriendInLine(world, self, target, from, to);
        return friend is null;
    }

    /// <summary>The overload <see cref="GunAi.LineOfFire"/> takes.</summary>
    public static bool ClearShot(CombatWorld world, Fighter self, Fighter target, Vector3 to) =>
        !WallInLine(world, self.Grip().Translation, to) && FriendInLine(world, self, target, self.Grip().Translation, to, ShotCone(world, self)) is null;

    /// <summary>The tangent of the widest cone <paramref name="self"/>'s shots leave in (its emitters' Inaccurate direction, with its class's inaccuracy); 0: none.</summary>
    public static float ShotCone(CombatWorld world, Fighter self)
    {
        if (self.Weapon is not { } weapon) return 0;
        float degrees = 0;
        foreach (var slot in weapon.Class.Data.Slots)
        {
            if (!slot.IsShot || world.Particles.Library.Find(slot.ClassName) is not { } shot) continue;
            foreach (var e in shot.Data.Emitters)
                if (e.Direction == EmitterDirection.Inaccurate)
                    degrees = MathF.Max(degrees, e.Parameters[5].A + e.Parameters[6].A * self.Inaccuracy);
        }
        return MathF.Tan(degrees * MathF.PI / 180);
    }

    public static bool WallInLine(CombatWorld world, Vector3 from, Vector3 to)
    {
        var at = from;
        for (int i = 0; i < 8; i++)   // at most 8 panes in a row
        {
            if (world.Level.Cast(at, to) is not { } hit) return false;
            if (hit.Piece is not { } piece || world.Particles.Environment?.IsBreakable(piece) != true) return true;
            var d = to - at;
            float length = d.Length();
            if (length < 1e-3f) return false;
            at = hit.Point + d / length * GlassStep;
        }
        return true;
    }

    public static Fighter? FriendInLine(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to, float cone = 0)
    {
        var line = to - from;
        float lengthSq = line.LengthSquared();
        float length = MathF.Sqrt(lengthSq);
        Fighter? best = null;
        float bestT = float.MaxValue;
        foreach (var f in world.Fighters)
        {
            if (f == self || f == target || !f.Alive || !Teams.Friendly(self.Team, f.Team)) continue;
            var p = LineOfSight.Pelvis(f);
            float t = lengthSq < 1e-6f ? 0 : Math.Clamp(Vector3.Dot(p - from, line) / lengthSq, 0, 1);
            var near = from + line * t;
            var off = p - near;
            if (MathF.Abs(off.Y) > FriendHeight || new Vector2(off.X, off.Z).Length() > FriendRadius + MathF.Min(cone * t * length, ConeMarginMax)) continue;
            if (t < bestT || t == bestT && f.Id < best!.Id) (best, bestT) = (f, t);
        }
        return best;
    }
}
