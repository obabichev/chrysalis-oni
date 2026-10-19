using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The 921 particle classes of each set against OniSplit's BINA3RAP XML (particles.md §1, §11).</summary>
public class OniSplitParticleTests
{
    private static IEnumerable<(string Set, IReadOnlyDictionary<string, ParticleClassRecord> Classes)> Catalogs()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, ParticleCatalog.Load(data.Globals));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void All_921_classes_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, classes) in Catalogs())
        {
            Assert.Equal(921, classes.Count);
            string folder = Path.Combine(RealData.Reference!, set, "level0_Final", "xml");
            foreach (var record in classes.Values)
            {
                var theirs = OniSplitXml.Root(OniSplitXml.FileFor(folder, ParticleCatalog.Prefix + record.Name));
                if (Difference(ParticleXml.Project(record), theirs, "") is { } problem) failures.Add($"{set} {record.Name}: {problem}");
                compared++;
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(2 * 921, compared);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Only_mad_p04_differs_between_the_sets()
    {
        var sets = Catalogs().ToDictionary(c => c.Set, c => c.Classes);
        var ae = sets["ae"];
        var vanilla = sets["vanilla"];

        Assert.Equal(ae.Keys.OrderBy(k => k, StringComparer.Ordinal), vanilla.Keys.OrderBy(k => k, StringComparer.Ordinal));
        var differing = ae.Keys.Where(k => JsonSerializer.Serialize(ae[k]) != JsonSerializer.Serialize(vanilla[k])).ToList();
        Assert.Equal(new[] { "mad_p04" }, differing);
    }

    /// <summary>Raw seconds and units per second (particles.md §11, before the load-time conversion).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W1_tap_p01_values()
    {
        foreach (var (_, classes) in Catalogs())
        {
            var bolt = classes["w1_tap_p01"];
            Assert.Equal(ParticleValue.Float(30), bolt.Lifetime);
            Assert.Equal(ParticleDisplayType.Beam, bolt.DisplayType);
            Assert.True(bolt.Flags1.HasFlag(ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner));
            var hit = bolt.ActionsOf(ParticleEvent.HitCharacter).ToList();
            Assert.Equal(new[] { ParticleActionType.DamageChar, ParticleActionType.ImpactEffect, ParticleActionType.Chop },
                hit.Select(a => a.Type));
            Assert.Equal(new[] { ParticleValue.Random(8, 10), ParticleValue.Float(0), ParticleValue.Random(0.6f, 1.7f),
                ParticleValue.Int(0), ParticleValue.Int(1) }, hit[0].Inputs);
            Assert.Equal(new[] { ParticleValue.Instance("w1_tap"), ParticleValue.Int(3) }, hit[1].Inputs);
            Assert.Equal(ParticleActionType.Chop, bolt.ActionsOf(ParticleEvent.HitWall).Last().Type);
            var shorten = bolt.ActionsOf(ParticleEvent.Update).Single(a => a.Type == ParticleActionType.AnimateToValue);
            Assert.Equal(new[] { ParticleValue.Float(-22.5f), ParticleValue.Float(0) }, shorten.Inputs);

            var shell = classes["w1_tap_e01"];
            Assert.Equal(ParticleValue.Float(0), shell.Lifetime);
            var emitter = Assert.Single(shell.Emitters);
            Assert.Equal(("w1_tap_p01", EmitterRate.Instant, EmitterDirection.Cone), (emitter.ClassName, emitter.Rate, emitter.Direction));
            Assert.Equal(ParticleValue.Float(0.1f), emitter.Parameters[5]);
            Assert.Equal(ParticleValue.Float(900), emitter.Parameters[8]);
            Assert.Equal(ParticleActionType.EmitParticles, Assert.Single(shell.ActionsOf(ParticleEvent.Pulse)).Type);
        }
    }

    /// <summary>Compares two element trees: names, attributes and texts (numbers as float32), children in order.</summary>
    private static string? Difference(XElement ours, XElement theirs, string path)
    {
        string p = $"{path}/{ours.Name.LocalName}";
        if (ours.Name.LocalName != theirs.Name.LocalName) return $"{p}: element {ours.Name.LocalName} vs {theirs.Name.LocalName}";
        var a = ours.Attributes().OrderBy(x => x.Name.LocalName).Select(x => (x.Name.LocalName, Norm(x.Value))).ToList();
        var b = theirs.Attributes().OrderBy(x => x.Name.LocalName).Select(x => (x.Name.LocalName, Norm(x.Value))).ToList();
        if (!a.SequenceEqual(b)) return $"{p}: attributes {string.Join(",", a)} vs {string.Join(",", b)}";
        var oc = ours.Elements().ToList();
        var tc = theirs.Elements().ToList();
        if (oc.Count == 0 && tc.Count == 0)
            return Norm(ours.Value) == Norm(theirs.Value) ? null : $"{p}: '{ours.Value}' vs '{theirs.Value}'";
        if (oc.Count != tc.Count)
            return $"{p}: children {string.Join(",", oc.Select(e => e.Name.LocalName))} vs {string.Join(",", tc.Select(e => e.Name.LocalName))}";
        for (int i = 0; i < oc.Count; i++)
            if (Difference(oc[i], tc[i], p) is { } problem) return problem;
        return null;
    }

    /// <summary>Space-separated tokens; tokens that parse as numbers become float32 round-trip text.</summary>
    private static string Norm(string text) => string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(t => float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? OniSplitXml.Text(f) : t));
}

/// <summary>Writes a particle class the way OniSplit's ParticleXmlExporter lays it out (element names and order).</summary>
public static class ParticleXml
{
    /// <summary>Parameter names per action type, outputs first (OniSplit's eventActionInfoTable, particles.md §3).</summary>
    public static readonly IReadOnlyDictionary<ParticleActionType, string[]> ActionParameters = new Dictionary<ParticleActionType, string[]>
    {
        [ParticleActionType.AnimateLinear] = new[] { "Target", "Rate" },
        [ParticleActionType.AnimateAccelerated] = new[] { "Target", "Velocity", "Acceleration" },
        [ParticleActionType.AnimateRandom] = new[] { "Target", "Min", "Max", "Rate" },
        [ParticleActionType.AnimatePingPong] = new[] { "Target", "State", "Min", "Max", "Rate" },
        [ParticleActionType.AnimateLoop] = new[] { "Target", "Min", "Max", "Rate" },
        [ParticleActionType.AnimateToValue] = new[] { "Target", "Rate", "Value" },
        [ParticleActionType.ColorInterpolate] = new[] { "Target", "Color0", "Color1", "Amount" },
        [ParticleActionType.FadeOut] = new[] { "TimeToDie" },
        [ParticleActionType.EnableAtTime] = new[] { "Action", "Lifetime" },
        [ParticleActionType.DisableAtTime] = new[] { "Action", "Lifetime" },
        [ParticleActionType.Die] = Array.Empty<string>(),
        [ParticleActionType.SetLifetime] = new[] { "Time" },
        [ParticleActionType.EmitActivate] = new[] { "Emitter" },
        [ParticleActionType.EmitDeactivate] = new[] { "Emitter" },
        [ParticleActionType.EmitParticles] = new[] { "Emitter", "Particles" },
        [ParticleActionType.ChangeClass] = new[] { "Emitter" },
        [ParticleActionType.KillLastEmitted] = new[] { "Emitter" },
        [ParticleActionType.ExplodeLastEmitted] = new[] { "Emitter" },
        [ParticleActionType.AmbientSound] = new[] { "Sound" },
        [ParticleActionType.EndAmbientSound] = Array.Empty<string>(),
        [ParticleActionType.XXSoundVolume] = Array.Empty<string>(),
        [ParticleActionType.ImpulseSound] = new[] { "Sound" },
        [ParticleActionType.DamageChar] = new[] { "Damage", "StunDamage", "KnockBack", "DamageType", "SelfImmune", "CanHitMultiple" },
        [ParticleActionType.DamageBlast] = new[] { "Damage", "StunDamage", "KnockBack", "Radius", "FallOff", "DamageType", "SelfImmune", "DamageEnvironment" },
        [ParticleActionType.Explode] = Array.Empty<string>(),
        [ParticleActionType.DamageEnvironment] = new[] { "Damage" },
        [ParticleActionType.GlassCharge] = new[] { "BlastVelocity", "Radius" },
        [ParticleActionType.Stop] = Array.Empty<string>(),
        [ParticleActionType.RotateX] = new[] { "Space", "Rate", "RotateVelocity" },
        [ParticleActionType.RotateY] = new[] { "Space", "Rate", "RotateVelocity" },
        [ParticleActionType.RotateZ] = new[] { "Space", "Rate", "RotateVelocity" },
        [ParticleActionType.FindAttractor] = new[] { "DelayTime" },
        [ParticleActionType.AttractGravity] = new[] { "Gravity", "MaxG", "HorizontalOnly" },
        [ParticleActionType.AttractHoming] = new[] { "TurnSpeed", "PredictPosition", "HorizontalOnly" },
        [ParticleActionType.AttractSpring] = new[] { "AccelRate", "MaxAccel", "DesiredDistance" },
        [ParticleActionType.MoveLine] = Array.Empty<string>(),
        [ParticleActionType.MoveGravity] = new[] { "Fraction" },
        [ParticleActionType.MoveSpiral] = new[] { "Theta", "Radius", "RotateSpeed" },
        [ParticleActionType.MoveResistance] = new[] { "Resistance", "MinimumVelocity" },
        [ParticleActionType.MoveDrift] = new[] { "Acceleration", "MaxSpeed", "SidewaysDecay", "DirX", "DirY", "DirZ", "Space" },
        [ParticleActionType.SetVelocity] = new[] { "Speed", "Space", "NoSideways" },
        [ParticleActionType.SpiralTangent] = new[] { "Theta", "Radius", "Rotate_speed" },
        [ParticleActionType.KillBeyondPoint] = new[] { "Direction", "Value" },
        [ParticleActionType.CollisionEffect] = new[] { "Effect", "WallOffset", "Orientation", "Attach" },
        [ParticleActionType.StickToWall] = Array.Empty<string>(),
        [ParticleActionType.Bounce] = new[] { "ElasticDirect", "ElasticGlancing" },
        [ParticleActionType.XXXCreateDecal] = Array.Empty<string>(),
        [ParticleActionType.Chop] = Array.Empty<string>(),
        [ParticleActionType.ImpactEffect] = new[] { "ImpactType", "ImpactModifier" },
        [ParticleActionType.Show] = Array.Empty<string>(),
        [ParticleActionType.Hide] = Array.Empty<string>(),
        [ParticleActionType.SetTextureTick] = new[] { "Tick" },
        [ParticleActionType.RandomTextureFrame] = Array.Empty<string>(),
        [ParticleActionType.SetVariable] = new[] { "Target", "Value" },
        [ParticleActionType.RecalculateAll] = Array.Empty<string>(),
        [ParticleActionType.EnableAbove] = new[] { "Action", "Var", "Threshold" },
        [ParticleActionType.EnableBelow] = new[] { "Action", "Var", "Threshold" },
        [ParticleActionType.EnableNow] = new[] { "Action" },
        [ParticleActionType.DisableNow] = new[] { "Action" },
        [ParticleActionType.SuperBallTrigger] = new[] { "Emitter", "FuseTime" },
        [ParticleActionType.StopIfBreakable] = Array.Empty<string>(),
        [ParticleActionType.AvoidWalls] = new[] { "AxisX", "AxisY", "AxisZ", "CurrentAngle", "TimeUntilCheck", "SenseDistance", "TurningSpeed", "TurningDecay" },
        [ParticleActionType.RandomSwirl] = new[] { "SwirlAngle", "SwirlBaseRate", "SwirlDeltaRate", "SwirlSpeed" },
        [ParticleActionType.FloatAbovePlayer] = new[] { "Height" },
        [ParticleActionType.StopIfSlow] = new[] { "Speed" },
        [ParticleActionType.SuperParticle] = new[] { "Variable", "BaseValue", "DeltaValue", "MinValue", "MaxValue" },
        [ParticleActionType.StopLink] = Array.Empty<string>(),
        [ParticleActionType.CheckLink] = Array.Empty<string>(),
        [ParticleActionType.BreakLink] = Array.Empty<string>(),
    };

    private static readonly Dictionary<EmitterRate, (int, string)[]> RateParameters = new()
    {
        [EmitterRate.Continuous] = new[] { (0, "Interval") },
        [EmitterRate.Random] = new[] { (0, "MinInterval"), (1, "MaxInterval") },
        [EmitterRate.Distance] = new[] { (0, "Distance") },
        [EmitterRate.Attractor] = new[] { (0, "RechargeTime"), (1, "CheckInterval") },
    };

    private static readonly Dictionary<EmitterPosition, (int, string)[]> PositionParameters = new()
    {
        [EmitterPosition.Line] = new[] { (2, "Radius") },
        [EmitterPosition.Circle] = new[] { (2, "InnerRadius"), (3, "OuterRadius") },
        [EmitterPosition.Sphere] = new[] { (2, "InnerRadius"), (3, "OuterRadius") },
        [EmitterPosition.Offset] = new[] { (2, "X"), (3, "Y"), (4, "Z") },
        [EmitterPosition.Cylinder] = new[] { (2, "Height"), (3, "InnerRadius"), (4, "OuterRadius") },
        [EmitterPosition.BodySurface] = new[] { (2, "OffsetRadius") },
        [EmitterPosition.BodyBones] = new[] { (2, "OffsetRadius") },
    };

    private static readonly Dictionary<EmitterDirection, (int, string)[]> DirectionParameters = new()
    {
        [EmitterDirection.Cone] = new[] { (5, "Angle"), (6, "CenterBias") },
        [EmitterDirection.Ring] = new[] { (5, "Angle"), (6, "Offset") },
        [EmitterDirection.Offset] = new[] { (5, "X"), (6, "Y"), (7, "Z") },
        [EmitterDirection.Inaccurate] = new[] { (5, "BaseAngle"), (6, "Inaccuracy"), (7, "CenterBias") },
    };

    private static readonly Dictionary<EmitterSpeed, (int, string)[]> SpeedParameters = new()
    {
        [EmitterSpeed.Uniform] = new[] { (8, "Speed") },
        [EmitterSpeed.Stratified] = new[] { (8, "Speed1"), (9, "Speed2") },
    };

    public static XElement Project(ParticleClassRecord r)
    {
        bool F1(ParticleFlags1 f) => (r.Flags1 & f) != 0;
        bool F2(ParticleFlags2 f) => (r.Flags2 & f) != 0;
        XElement B(string name, bool value) => new(name, value ? "true" : "false");
        uint detail = ((uint)r.Flags2 >> 5) & 3;

        var options = new XElement("Options", Value("Lifetime", r.Lifetime),
            new XElement("DisableDetailLevel", detail switch { 0 => "Never", 1 => "Medium", 3 => "Low", _ => detail.ToString() }),
            B("Decorative", F1(ParticleFlags1.Decorative)), B("CollideWithWalls", F1(ParticleFlags1.CollideWithWalls)),
            B("CollideWithChars", F1(ParticleFlags1.CollideWithChars)), B("InitiallyHidden", F2(ParticleFlags2.InitiallyHidden)),
            B("DrawAsSky", F2(ParticleFlags2.DrawAsSky)), B("DontAttractThroughWalls", F2(ParticleFlags2.DontAttractThroughWalls)),
            B("ExpireOnCutscene", F2(ParticleFlags2.ExpireOnCutscene)), B("DieOnCutscene", F2(ParticleFlags2.DieOnCutscene)),
            B("LockPositionToLink", F2(ParticleFlags2.LockPositionToLink)), Value("CollisionRadius", r.CollisionRadius),
            new XElement("AIDodgeRadius", T(r.AIDodgeRadius)), new XElement("AIAlertRadius", T(r.AIAlertRadius)),
            new XElement("FlyBySoundName", r.FlyBySound));
        var properties = new XElement("Properties", Enumerable.Range(0, 13)
            .Select(i => (ParticleFlags1)(0x1000u << i)).Select(f => B(f.ToString(), F1(f))));
        var appearance = new XElement("Appearance", new XElement("DisplayType", r.DisplayType.ToString()));
        if (r.DisplayType != ParticleDisplayType.Vector) appearance.Add(new XElement("TexGeom", r.TexGeom));
        appearance.Add(B("Invisible", F2(ParticleFlags2.Invisible)), B("IsContrailEmitter", F2(ParticleFlags2.IsContrailEmitter)),
            B("ScaleToVelocity", F1(ParticleFlags1.ScaleToVelocity)), Value("Scale", r.Scale),
            B("UseSeparateYScale", F1(ParticleFlags1.UseSeparateYScale)), Value("YScale", r.YScale), Value("Rotation", r.Rotation),
            Value("Alpha", r.Alpha), Value("XOffset", r.XOffset), Value("XShorten", r.XShorten),
            B("UseSpecialTint", F2(ParticleFlags2.UseSpecialTint)), Value("Tint", r.Tint),
            B("FadeOutOnEdge", F2(ParticleFlags2.FadeOutOnEdge)), B("OneSidedEdgeFade", F2(ParticleFlags2.OneSidedEdgeFade)),
            Value("EdgeFadeMin", r.EdgeFadeMin), Value("EdgeFadeMax", r.EdgeFadeMax), Value("MaxContrailDistance", r.MaxContrailDistance),
            B("LensFlare", F2(ParticleFlags2.LensFlare)), Value("LensFlareDistance", r.LensFlareDistance),
            new XElement("LensFlareFadeInFrames", r.LensFlareFadeInFrames), new XElement("LensFlareFadeOutFrames", r.LensFlareFadeOutFrames),
            B("DecalFullBrightness", F2(ParticleFlags2.DecalFullBrightness)), new XElement("MaxDecals", r.MaxDecals),
            new XElement("DecalFadeFrames", r.DecalFadeFrames), Value("DecalWrapAngle", r.DecalWrapAngle));
        var a = r.Attractor;
        var attractor = new XElement("Attractor", new XElement("Target", a.Target.ToString()),
            new XElement("Selector", a.Selector.ToString()), new XElement("Class", a.ClassName),
            Value("MaxDistance", a.MaxDistance), Value("MaxAngle", a.MaxAngle), Value("AngleSelectMin", a.AngleSelectMin),
            Value("AngleSelectMax", a.AngleSelectMax), Value("AngleSelectWeight", a.AngleSelectWeight));
        var variables = new XElement("Variables", r.Variables.Select(v =>
        {
            var e = Value(v.Type.ToString(), v.Initial);
            e.SetAttributeValue("Name", v.Name);
            return e;
        }));
        var emitters = new XElement("Emitters", r.Emitters.Select(Emitter));
        var events = new XElement("Events", r.Events.Select(range => new XElement(range.Event.ToString(),
            r.Actions.Skip(range.First).Take(range.End - range.First).Select(Action))));
        return new XElement("Particle", new XAttribute("Name", r.Name), options, properties, appearance, attractor, variables,
            emitters, events);
    }

    private static XElement Action(ParticleAction action)
    {
        var names = ActionParameters[action.Type];
        var e = new XElement(action.Type.ToString());
        int n = 0;
        foreach (var output in action.Outputs)
            if (n < names.Length) e.Add(new XElement(names[n++], output));
        foreach (var input in action.Inputs)
            if (n < names.Length) e.Add(Value(names[n++], input));
        return e;
    }

    private static XElement Emitter(ParticleEmitter e)
    {
        XElement Shape(string section, string kind, (int, string)[]? parameters) =>
            new(section, new XElement(kind, (parameters ?? Array.Empty<(int, string)>()).Select(p => Value(p.Item2, e.Parameters[p.Item1]))));
        string flags = OniSplitXml.Names(e.Flags).Replace("TurnOffAtThreshold", "TurnOffAtTreshold");
        string link = e.LinkTo.Kind switch
        {
            EmitterLinkKind.None => "", EmitterLinkKind.This => "this", EmitterLinkKind.Link => "link",
            _ => e.LinkTo.Emitter.ToString(CultureInfo.InvariantCulture),
        };
        return new XElement("Emitter", new XElement("Class", e.ClassName), new XElement("Flags", flags),
            new XElement("TurnOffTreshold", e.TurnOffThreshold), new XElement("Probability", T(e.Probability)),
            new XElement("Copies", T(e.Copies)), new XElement("LinkTo", link),
            Shape("Rate", e.Rate == EmitterRate.Continuous ? "Continous" : e.Rate.ToString(), RateParameters.GetValueOrDefault(e.Rate)),
            Shape("Position", e.Position.ToString(), PositionParameters.GetValueOrDefault(e.Position)),
            Shape("Direction", e.Direction.ToString(), DirectionParameters.GetValueOrDefault(e.Direction)),
            Shape("Speed", e.Speed.ToString(), SpeedParameters.GetValueOrDefault(e.Speed)),
            new XElement("Orientation", e.Orientation.ToString()), new XElement("OrientationUp", e.OrientationUp.ToString()));
    }

    /// <summary>A value as OniSplit writes it: text, or a Random/BellCurve/TimeCycle child; no value = an empty element.</summary>
    private static XElement Value(string name, ParticleValue v) => v.Kind switch
    {
        _ when v.IsNone => new XElement(name),
        ParticleValueKind.Variable or ParticleValueKind.InstanceName => new XElement(name, v.Name),
        ParticleValueKind.Float => new XElement(name, T(v.A)),
        ParticleValueKind.Int32 => new XElement(name, ((int)v.A).ToString(CultureInfo.InvariantCulture)),
        ParticleValueKind.Color => new XElement(name, Color(v.ColorA)),
        ParticleValueKind.FloatRandom => new XElement(name, new XElement("Random", new XAttribute("Min", T(v.A)), new XAttribute("Max", T(v.B)))),
        ParticleValueKind.FloatBellCurve => new XElement(name, new XElement("BellCurve", new XAttribute("Mean", T(v.A)), new XAttribute("StdDev", T(v.B)))),
        ParticleValueKind.TimeCycle => new XElement(name, new XElement("TimeCycle", new XAttribute("Length", T(v.A)), new XAttribute("Scale", T(v.B)))),
        ParticleValueKind.ColorRandom => new XElement(name, new XElement("Random", new XAttribute("Min", Color(v.ColorA)), new XAttribute("Max", Color(v.ColorB)))),
        ParticleValueKind.ColorBellCurve => new XElement(name, new XElement("BellCurve", new XAttribute("Mean", Color(v.ColorA)), new XAttribute("StdDev", Color(v.ColorB)))),
        _ => new XElement(name),
    };

    private static string T(float v) => OniSplitXml.Text(v);

    private static string Color(uint argb)
    {
        uint a = argb >> 24, r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
        return a == 255 ? $"{r} {g} {b}" : $"{r} {g} {b} {a}";
    }
}
