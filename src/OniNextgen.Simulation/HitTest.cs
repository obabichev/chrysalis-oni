using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What happened to a hit (combat.md §4–5); Thrown is a throw's damage from the victim's own animation (§8).</summary>
public enum HitOutcome { Hit, Blocked, Thrown }

/// <summary>One landed attack part: who, with what, on which frame, and what it did.</summary>
public sealed record HitEvent(int Tick, Fighter Attacker, Fighter Victim, MoveAnimation Attack, TramAttack Part, int Frame,
    HitOutcome Outcome, int Damage, AnimationType? Reaction);

/// <summary>
/// R-HitTest (combat.md §3): during an attack part's active frames, the spheres of the bones in its mask touching any
/// bone sphere of another living, vulnerable fighter is a hit. One hit per target per animation, except that parts whose
/// frame ranges overlap may each hit once. Normal attacks hit only non-friends (R-Teams); a thrown body hits anyone
/// (§8). With a level, a touch counts only when the line between the two pelvises is clear (R-ClearLine): no hits
/// through walls or shut doors.
/// </summary>
public sealed class HitTest
{
    private readonly Dictionary<Fighter, (int Transitions, HashSet<(int Victim, int Part)> Done)> _done = new();
    private readonly Sphere[] _attacker = new Sphere[Bones.Count];
    private readonly Sphere[] _victim = new Sphere[Bones.Count];

    /// <summary>The hits of this tick, in fighter order (attacker, then victim, then part).</summary>
    public List<(Fighter Attacker, Fighter Victim, MoveAnimation Attack, TramAttack Part, int Frame)> Find(IReadOnlyList<Fighter> fighters,
        ICollisionWorld? level = null)
    {
        var hits = new List<(Fighter, Fighter, MoveAnimation, TramAttack, int)>();
        foreach (var attacker in fighters)
        {
            var c = attacker.Controller;
            var animation = c.Animation;
            if (!attacker.Alive || !animation.IsAttack) continue;
            int frame = c.PoseFrame;
            if (!_done.TryGetValue(attacker, out var record) || record.Transitions != c.Transitions)
                _done[attacker] = record = (c.Transitions, new HashSet<(int, int)>());
            bool computed = false;
            for (int p = 0; p < animation.Attacks.Count; p++)
            {
                var part = animation.Attacks[p];
                if (frame < part.Start || frame > part.End) continue;
                int key = OverlapsAnother(animation, p) ? p : -1;
                bool thrown = animation.Has(AnimationFlags.ThrowTarget);
                foreach (var victim in fighters)
                {
                    if (victim == attacker || !victim.Alive || victim.Controller.Invulnerable) continue;
                    if (!thrown && Teams.Friendly(attacker.Team, victim.Team)) continue;   // R-Teams
                    if (record.Done.Contains((victim.Id, key))) continue;
                    if (!computed)
                    {
                        attacker.Shape.Spheres(c, _attacker);
                        computed = true;
                    }
                    victim.Shape.Spheres(victim.Controller, _victim);
                    if (!Touches(part.Bones)) continue;
                    if (level is not null && !LineOfSight.Clear(level, attacker, victim)) continue;   // R-ClearLine
                    record.Done.Add((victim.Id, key));
                    hits.Add((attacker, victim, animation, part, frame));
                }
            }
        }
        return hits;
    }

    private bool Touches(BoneMask bones)
    {
        for (int a = 0; a < Bones.Count; a++)
        {
            if (!bones.Contains(a)) continue;
            for (int v = 0; v < Bones.Count; v++)
                if (_attacker[a].Touches(_victim[v])) return true;
        }
        return false;
    }

    /// <summary>Whether part <paramref name="p"/>'s frame range overlaps another part's (then each part hits on its own).</summary>
    private static bool OverlapsAnother(MoveAnimation animation, int p)
    {
        var a = animation.Attacks[p];
        for (int q = 0; q < animation.Attacks.Count; q++)
            if (q != p && animation.Attacks[q].Start <= a.End && a.Start <= animation.Attacks[q].End) return true;
        return false;
    }
}
