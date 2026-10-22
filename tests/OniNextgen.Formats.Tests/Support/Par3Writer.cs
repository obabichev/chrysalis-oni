using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Builds the raw block of a BINA 3RAP (from its tag) out of a record, in the layout of particles.md §1.</summary>
public static class Par3Writer
{
    public static byte[] Write(ParticleClassRecord r, int version = Par3.Version)
    {
        int size = Par3.HeaderSize + r.Variables.Count * Par3.VariableSize + r.Actions.Count * Par3.ActionSize +
                   r.Emitters.Count * Par3.EmitterSize;
        var b = new byte[size];
        var d = b.AsSpan();
        Encoding.ASCII.GetBytes("3RAP").CopyTo(b, 0);
        I32(d, 0x04, size - 8);
        U16(d, 0x08, (ushort)(size - 8));
        U16(d, 0x0A, (ushort)version);
        U32(d, 0x0C, (uint)r.Flags1);
        U32(d, 0x10, (uint)r.Flags2);
        U32(d, 0x14, r.ActionMask);
        U16(d, 0x18, (ushort)r.Variables.Count);
        U16(d, 0x1A, (ushort)r.Actions.Count);
        U16(d, 0x1C, (ushort)r.Emitters.Count);
        U16(d, 0x1E, 256);
        foreach (var e in r.Events)
        {
            U16(d, 0x20 + 4 * (int)e.Event, (ushort)e.First);
            U16(d, 0x22 + 4 * (int)e.Event, (ushort)e.End);
        }
        Value(d, 0x60, r.Lifetime);
        Value(d, 0x7C, r.CollisionRadius);
        F(d, 0x98, r.AIDodgeRadius);
        F(d, 0x9C, r.AIAlertRadius);
        Text(d, 0xA0, 16, r.FlyBySound);
        var appearance = new[] { r.Scale, r.YScale, r.Rotation, r.Alpha };
        for (int i = 0; i < 4; i++) Value(d, 0xB0 + Par3.ValueSize * i, appearance[i]);
        Text(d, 0x120, 32, r.TexGeom);
        var more = new[] { r.XOffset, r.XShorten, r.Tint, r.EdgeFadeMin, r.EdgeFadeMax, r.MaxContrailDistance, r.LensFlareDistance };
        for (int i = 0; i < 7; i++) Value(d, 0x140 + Par3.ValueSize * i, more[i]);
        I16(d, 0x204, r.LensFlareFadeInFrames);
        I16(d, 0x206, r.LensFlareFadeOutFrames);
        I16(d, 0x208, r.MaxDecals);
        I16(d, 0x20A, r.DecalFadeFrames);
        Value(d, 0x20C, r.DecalWrapAngle);
        var a = r.Attractor;
        I32(d, 0x228, (int)a.Target);
        I32(d, 0x22C, (int)a.Selector);
        Text(d, 0x234, 64, a.ClassName);
        var attractor = new[] { a.MaxDistance, a.MaxAngle, a.AngleSelectMin, a.AngleSelectMax, a.AngleSelectWeight };
        for (int i = 0; i < 5; i++) Value(d, 0x274 + Par3.ValueSize * i, attractor[i]);

        int at = Par3.HeaderSize;
        foreach (var v in r.Variables)
        {
            Text(d, at, 16, v.Name);
            U32(d, at + 16, (uint)v.Type);
            Value(d, at + 24, v.Initial);
            at += Par3.VariableSize;
        }
        foreach (var action in r.Actions)
        {
            I32(d, at, (int)action.Type);
            for (int i = 0; i < action.Outputs.Count; i++) Text(d, at + 0x08 + 24 * i, 16, action.Outputs[i]);
            for (int i = 0; i < action.Inputs.Count; i++) Value(d, at + 0xC8 + Par3.ValueSize * i, action.Inputs[i]);
            at += Par3.ActionSize;
        }
        foreach (var e in r.Emitters)
        {
            Text(d, at, 64, e.ClassName);
            U32(d, at + 0x44, (uint)e.Flags);
            I16(d, at + 0x48, e.TurnOffThreshold);
            U16(d, at + 0x4A, (ushort)MathF.Round(e.Probability * 65535f));
            F(d, at + 0x4C, e.Copies);
            I32(d, at + 0x50, e.LinkTo.Kind switch
            {
                EmitterLinkKind.None => 0, EmitterLinkKind.This => 1, EmitterLinkKind.Link => 10, _ => e.LinkTo.Emitter + 2,
            });
            I32(d, at + 0x54, (int)e.Rate);
            I32(d, at + 0x58, (int)e.Position);
            I32(d, at + 0x5C, (int)e.Direction);
            I32(d, at + 0x60, (int)e.Speed);
            I32(d, at + 0x64, (int)e.Orientation);
            I32(d, at + 0x68, (int)e.OrientationUp);
            for (int i = 0; i < e.Parameters.Count; i++) Value(d, at + 0x6C + Par3.ValueSize * i, e.Parameters[i]);
            at += Par3.EmitterSize;
        }
        return b;
    }

    private static void Value(Span<byte> d, int at, ParticleValue v)
    {
        I32(d, at, (int)v.Kind);
        switch (v.Kind)
        {
            case ParticleValueKind.Variable or ParticleValueKind.InstanceName:
                Text(d, at + 4, 16, v.Name ?? "");
                break;
            case ParticleValueKind.Int16:
                U16(d, at + 4, (ushort)v.A);
                break;
            case ParticleValueKind.Int16Random:
                U16(d, at + 4, (ushort)v.A);
                U16(d, at + 6, (ushort)v.B);
                break;
            case ParticleValueKind.Float:
                F(d, at + 4, v.A);
                break;
            case ParticleValueKind.FloatRandom or ParticleValueKind.FloatBellCurve or ParticleValueKind.TimeCycle:
                F(d, at + 4, v.A);
                F(d, at + 8, v.B);
                break;
            case ParticleValueKind.Color:
                U32(d, at + 4, v.ColorA);
                break;
            case ParticleValueKind.ColorRandom or ParticleValueKind.ColorBellCurve:
                U32(d, at + 4, v.ColorA);
                U32(d, at + 8, v.ColorB);
                break;
            case ParticleValueKind.Int32:
                I32(d, at + 4, (int)v.A);
                break;
        }
    }

    /// <summary>A record with every section used: 3 variables, actions in four events, 3 emitters (link codes), an attractor.</summary>
    public static ParticleClassRecord Sample()
    {
        var v = ParticleValue.Float;
        var actions = new[]
        {
            new ParticleAction(ParticleActionType.MoveLine, Array.Empty<string>(), Array.Empty<ParticleValue>()),
            new ParticleAction(ParticleActionType.AnimateToValue, new[] { "shortening" }, new[] { v(-22.5f), v(0) }),
            new ParticleAction(ParticleActionType.ImpactEffect, Array.Empty<string>(),
                new[] { ParticleValue.Instance("w1_tap"), ParticleValue.Int(3) }),
            new ParticleAction(ParticleActionType.Chop, Array.Empty<string>(), Array.Empty<ParticleValue>()),
            new ParticleAction(ParticleActionType.DamageChar, Array.Empty<string>(),
                new[] { ParticleValue.Random(8, 10), v(0), ParticleValue.BellCurve(2, 3), ParticleValue.Int(0), ParticleValue.Int(1) }),
            new ParticleAction(ParticleActionType.EmitParticles, Array.Empty<string>(), new[] { ParticleValue.Int(1), ParticleValue.Variable("count") }),
        };
        var parameters = new ParticleValue[12];
        parameters[0] = v(0.04f);
        parameters[5] = v(9);
        parameters[6] = new ParticleValue(ParticleValueKind.TimeCycle, 2, 0.5f, 0, 0, null);
        parameters[8] = ParticleValue.Variable("speed");
        return new ParticleClassRecord(
            Name: "test_p01", Flags1: ParticleFlags1.CollideWithWalls | ParticleFlags1.HasDamageOwner | (ParticleFlags1)(2 << 5),
            Flags2: ParticleFlags2.DieOnCutscene | ParticleFlags2.LensFlare | (ParticleFlags2)0x20,
            Lifetime: v(30), CollisionRadius: v(0), AIDodgeRadius: 5, AIAlertRadius: 7, FlyBySound: "ap_wiz",
            Scale: v(20), YScale: v(0.3f), Rotation: ParticleValue.Random(0, 360), Alpha: ParticleValue.Variable("alpha"),
            TexGeom: "w1_contrail2", XOffset: v(-1), XShorten: ParticleValue.Variable("shortening"),
            Tint: ParticleValue.Color(0xE5FFA600), EdgeFadeMin: v(0), EdgeFadeMax: v(0.5f), MaxContrailDistance: ParticleValue.None,
            LensFlareDistance: new ParticleValue(ParticleValueKind.ColorRandom, 0, 0, 0xFF102030, 0x80405060, null),
            LensFlareFadeInFrames: 3, LensFlareFadeOutFrames: 4, MaxDecals: 100, DecalFadeFrames: 60, DecalWrapAngle: v(60),
            Attractor: new ParticleAttractor(AttractorTarget.Hostiles, AttractorSelector.Angle, "w6_vdg_p01",
                v(150), v(30), v(3), v(20), new ParticleValue(ParticleValueKind.ColorBellCurve, 0, 0, 1, 2, null)),
            Variables: new[]
            {
                new ParticleVariable("shortening", ParticleVariableType.Float, v(1)),
                new ParticleVariable("shade", ParticleVariableType.Color, ParticleValue.Color(0xFFFFFFFF)),
                new ParticleVariable("state", ParticleVariableType.PingPongState, ParticleValue.Int(0)),
            },
            Actions: actions,
            Events: new[]
            {
                new ParticleEventRange(ParticleEvent.Update, 0, 2),
                new ParticleEventRange(ParticleEvent.HitWall, 2, 4),
                new ParticleEventRange(ParticleEvent.HitCharacter, 4, 5),
                new ParticleEventRange(ParticleEvent.Pulse, 5, 6),
            }.OrderBy(e => e.Event).ToArray(),
            Emitters: new[]
            {
                new ParticleEmitter("test_p02", EmitterFlags.InitiallyOn | EmitterFlags.TurnOffAtThreshold, 1, 1, 1,
                    new EmitterLink(EmitterLinkKind.None, -1), EmitterRate.Continuous, EmitterPosition.Point,
                    EmitterDirection.Cone, EmitterSpeed.Uniform, EmitterOrientation.LocalPosY, EmitterOrientation.LocalPosZ, parameters),
                new ParticleEmitter("test_p03", EmitterFlags.None, 0, 0.2f, 10, new EmitterLink(EmitterLinkKind.This, -1),
                    EmitterRate.Instant, EmitterPosition.Sphere, EmitterDirection.Ring, EmitterSpeed.Stratified,
                    EmitterOrientation.Velocity, EmitterOrientation.AwayFromEmitter, new ParticleValue[12]),
                new ParticleEmitter("test_p04", EmitterFlags.OrientToVelocity, 0, 1, 1, new EmitterLink(EmitterLinkKind.Emitter, 1),
                    EmitterRate.Distance, EmitterPosition.Line, EmitterDirection.Straight, EmitterSpeed.Uniform,
                    EmitterOrientation.LocalPosY, EmitterOrientation.TowardsEmitter, new ParticleValue[12]),
            });
    }

    private static void U16(Span<byte> d, int at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(d[at..], v);
    private static void I16(Span<byte> d, int at, short v) => BinaryPrimitives.WriteInt16LittleEndian(d[at..], v);
    private static void U32(Span<byte> d, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d[at..], v);
    private static void I32(Span<byte> d, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(d[at..], v);
    private static void F(Span<byte> d, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d[at..], v);
    private static void Text(Span<byte> d, int at, int length, string text) =>
        Encoding.Latin1.GetBytes(text).AsSpan(0, Math.Min(text.Length, length - 1)).CopyTo(d[at..]);
}
