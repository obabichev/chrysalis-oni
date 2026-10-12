using System.Globalization;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Renders a decoded TRAM in the shape of OniSplit's XML (&lt;Animation&gt;) as path → values, so the two can be compared
/// value by value (docs/formats/animations.md, "OniSplit XML").
/// </summary>
public static class TramXmlProjection
{
    /// <summary>XML lists that OniSplit writes as an empty element when they have no entries.</summary>
    public static readonly ISet<string> Containers = new HashSet<string>
    {
        "/Lookup/Shortcuts", "/Particles", "/MotionBlur", "/Footsteps", "/Sounds", "/Heights", "/ThrowSource",
        "/SelfDamage", "/Attacks/Attack/Extents",
    };

    public static Dictionary<string, List<string>> Project(TramRecord r, InstanceFile file)
    {
        var h = r.Header;
        var map = new Dictionary<string, List<string>>();
        void Add(string path, string value)
        {
            if (!map.TryGetValue(path, out var list)) map[path] = list = new List<string>();
            list.Add(value);
        }
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        string F(float v) => OniSplitXml.Text(v);

        Add("/Lookup/Type", h.Type.ToString());
        Add("/Lookup/AimingType", h.AimingType.ToString());
        Add("/Lookup/FromState", h.FromState.ToString());
        Add("/Lookup/ToState", h.ToState.ToString());
        Add("/Lookup/Varient", OniSplitXml.Names(h.Varient));
        Add("/Lookup/FirstLevel", I(h.FirstLevel));
        foreach (var s in r.Shortcuts)
        {
            Add("/Lookup/Shortcuts/Shortcut/FromState", s.FromState.ToString());
            Add("/Lookup/Shortcuts/Shortcut/Length", I(s.Length));
            Add("/Lookup/Shortcuts/Shortcut/ReplaceAtomic", s.ReplaceAtomic ? "yes" : "no");
        }
        Add("/Flags", OniSplitXml.Names(h.Flags));
        Add("/Atomic/Start", I(h.AtomicStart));
        Add("/Atomic/End", I(h.AtomicEnd));
        Add("/Invulnerable/Start", I(h.InvulnerableStart));
        Add("/Invulnerable/End", I(h.InvulnerableEnd));
        Add("/Overlay/UsedBones", OniSplitXml.Names(h.UsedBones));
        Add("/Overlay/ReplacedBones", OniSplitXml.Names(h.ReplacedBones));
        foreach (int link in h.DirectAnimations) Add("/DirectAnimations/Link", LinkName(file, link));
        Add("/Pause/Hard", I(h.HardPause));
        Add("/Pause/Soft", I(h.SoftPause));
        Add("/Interpolation/End", I(h.EndInterpolation));
        Add("/Interpolation/Max", I(h.MaxInterpolation));
        Add("/FinalRotation", F(h.FinalRotation * 180f / MathF.PI));
        Add("/Direction", h.Direction.ToString());
        Add("/Vocalization", I(h.Vocalization));
        Add("/ActionFrame", I(h.ActionFrame));
        Add("/Impact", h.ImpactParticle);
        foreach (var p in r.Particles)
        {
            Add("/Particles/Particle/Start", I(p.Start));
            Add("/Particles/Particle/End", I(p.End));
            Add("/Particles/Particle/Bone", p.Bone.ToString());
            Add("/Particles/Particle/Name", p.Name);
        }
        foreach (var b in r.MotionBlur)
        {
            Add("/MotionBlur/MotionBlur/Bones", OniSplitXml.Names(b.Bones));
            Add("/MotionBlur/MotionBlur/Start", I(b.Start));
            Add("/MotionBlur/MotionBlur/End", I(b.End));
            Add("/MotionBlur/MotionBlur/Lifetime", I(b.Lifetime));
            Add("/MotionBlur/MotionBlur/Alpha", I(b.Alpha));
            Add("/MotionBlur/MotionBlur/Interval", I(b.Interval));
        }
        foreach (var f in r.Footsteps)
        {
            Add("/Footsteps/Footstep/Frame", I(f.Frame));
            Add("/Footsteps/Footstep/Type", OniSplitXml.Names(f.Type));
        }
        foreach (var s in r.Sounds)
        {
            Add("/Sounds/Sound/Name", s.Name);
            Add("/Sounds/Sound/Start", I(s.Frame));
        }
        foreach (float height in r.Heights ?? Array.Empty<float>()) Add("/Heights/Height", F(height));
        foreach (var v in r.Velocities) Add("/Velocities/Velocity", $"{F(v.X)} {F(v.Y)}");
        foreach (var track in r.Tracks)
            for (int k = 0; k < track.Length; k++)
            {
                // OniSplit writes each key with the interval to the next key, and 1 for the last key.
                int interval = k + 1 < track.Length ? track[k + 1].Frame - track[k].Frame : 1;
                if (h.KeySize == Tram.EulerKeySize)
                    Add("/Rotations/Bone/EKey", $"{interval} {F(track[k].X)} {F(track[k].Y)} {F(track[k].Z)}");
                else
                    Add("/Rotations/Bone/QKey", $"{interval} {F(track[k].X)} {F(track[k].Y)} {F(track[k].Z)} {F(track[k].W)}");
            }
        Add("/PositionOffset/X", F(r.Positions[0].X));
        Add("/PositionOffset/Z", F(r.Positions[0].Z));
        foreach (var p in r.Positions)
        {
            Add("/Positions/Position/Height", F(p.Height));
            Add("/Positions/Position/YOffset", F(p.YOffset));
        }
        if (r.Throw is { } t)
        {
            Add("/ThrowSource/TargetAdjustment/Position", $"{F(t.Position.X)} {F(t.Position.Y)} {F(t.Position.Z)}");
            Add("/ThrowSource/TargetAdjustment/Angle", F(t.Angle));
            Add("/ThrowSource/Distance", F(t.Distance));
            Add("/ThrowSource/TargetType", t.TargetType.ToString());
        }
        foreach (var d in r.SelfDamage)
        {
            Add("/SelfDamage/Damage/Points", I(d.Damage));
            Add("/SelfDamage/Damage/Frame", I(d.Frame));
        }
        foreach (var a in r.Attacks)
        {
            Add("/Attacks/Attack/Start", I(a.Start));
            Add("/Attacks/Attack/End", I(a.End));
            Add("/Attacks/Attack/Bones", OniSplitXml.Names(a.Bones));
            Add("/Attacks/Attack/Flags", OniSplitXml.Names(a.Flags));
            Add("/Attacks/Attack/Knockback", F(a.Knockback));
            Add("/Attacks/Attack/HitPoints", I(a.Damage));
            Add("/Attacks/Attack/HitType", a.HitType.ToString());
            Add("/Attacks/Attack/HitLength", I(a.HitLength));
            Add("/Attacks/Attack/StunLength", I(a.StunLength));
            Add("/Attacks/Attack/StaggerLength", I(a.StaggerLength));
            // OniSplit nests the extents of frames start..end (clipped to the last frame) under each attack.
            foreach (var e in r.Extents.Where(e => e.Frame >= a.Start && e.Frame <= Math.Min(a.End, h.FrameCount - 1)))
            {
                Add("/Attacks/Attack/Extents/Extent/Angle", F(e.Angle));
                Add("/Attacks/Attack/Extents/Extent/Length", F(e.Length));
                Add("/Attacks/Attack/Extents/Extent/MinY", F(e.MinY));
                Add("/Attacks/Attack/Extents/Extent/MaxY", F(e.MaxY));
            }
        }
        if (r.Attacks.Length > 0)
            foreach (float length in h.AttackRing) Add("/AttackRing/Length", F(length));
        return map;
    }

    /// <summary>Allowed difference per path (docs/formats/animations.md, "Measured agreement"); null = exact text.</summary>
    public static float? Tolerance(string path) => path switch
    {
        "/Rotations/Bone/EKey" => 1e-4f,
        "/Rotations/Bone/QKey" => 1e-6f,
        "/Heights/Height" or "/Velocities/Velocity" => 1e-5f,
        "/Attacks/Attack/Extents/Extent/MinY" or "/Attacks/Attack/Extents/Extent/MaxY" => 0.01f,
        _ when path.StartsWith("/Positions/", StringComparison.Ordinal) || path.StartsWith("/PositionOffset/", StringComparison.Ordinal)
               || path.StartsWith("/Attacks/Attack/Extents/", StringComparison.Ordinal) => 1e-4f,
        // Degrees: OniSplit's text is one float32 step (1.5e-5 at 180) from ours; the notes list no tolerance for it.
        "/FinalRotation" => 2e-5f,
        "/AttackRing/Length" or "/Attacks/Attack/Knockback" or "/ThrowSource/TargetAdjustment/Position"
            or "/ThrowSource/TargetAdjustment/Angle" or "/ThrowSource/Distance" => 1e-5f,
        _ => null,
    };

    /// <summary>Paths whose values are space-separated flag names (compared as sets).</summary>
    public static bool IsFlagList(string path) => path is "/Flags" or "/Lookup/Varient" or "/Overlay/UsedBones"
        or "/Overlay/ReplacedBones" or "/MotionBlur/MotionBlur/Bones" or "/Footsteps/Footstep/Type"
        or "/Attacks/Attack/Bones" or "/Attacks/Attack/Flags";

    private static string LinkName(InstanceFile file, int link)
    {
        if (link == 0) return "";
        return file.Instances[(int)((uint)link >> 8)].Name ?? "";
    }
}
