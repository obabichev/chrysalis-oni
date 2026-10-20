using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>OBAN flags (docs/formats/cutscenes.md §2.1): Local = convert from the modelling tool's Z-up frame.</summary>
[Flags]
public enum ObanFlags : uint
{
    None = 0,
    Loop = 0x1, PingPong = 0x2, RandomStart = 0x4, AutoStart = 0x8, Local = 0x10,
}

/// <summary>One OBAN key: the stored quaternion (x, y, z, w; conjugated, R-OBAN), the translation and its frame.</summary>
public readonly record struct ObanKey(Quaternion Rotation, Vector3 Translation, int Frame);

/// <summary>
/// An object animation (cameras, door panels, scenery, <c>chr_envanim</c>). Matrices are stored 4×3 and read like
/// OniSplit: the first three floats are M11–M13 (the image of the x axis), the last three the translation M41–M43.
/// <see cref="FrameLength"/> is ignored by the playback (one frame per tick).
/// </summary>
public sealed record ObanRecord(string Name, ObanFlags Flags, Matrix4x4 InitialTransform, Matrix4x4 BaseTransform,
    int FrameLength, int FrameCount, int HalfStopFrame, IReadOnlyList<ObanKey> Keys);

public static class Oban
{
    public static readonly Tag Id = Tag.Parse("OBAN");

    /// <summary>The instance name prefix scripts leave out (<c>cm_interpolate KonCamFoot01</c> → <c>OBANKonCamFoot01</c>).</summary>
    public const string Prefix = "OBAN";

    public static ObanRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x7E, 0x80, 32);
        var keys = new ObanKey[count];
        for (int i = 0; i < count; i++)
        {
            int at = 0x80 + i * 32;
            keys[i] = new ObanKey(new Quaternion(r.ReadSingle(at), r.ReadSingle(at + 4), r.ReadSingle(at + 8), r.ReadSingle(at + 12)),
                r.ReadVector3(at + 16), r.ReadInt32(at + 28));
        }
        string name = instance.Descriptor.Name ?? "";
        return new ObanRecord(name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name,
            (ObanFlags)r.ReadUInt32(0x14), ReadMatrix4x3(r, 0x18), ReadMatrix4x3(r, 0x48),
            (short)r.ReadUInt16(0x78), (short)r.ReadUInt16(0x7A), (short)r.ReadUInt16(0x7C), keys);
    }

    /// <summary>Twelve floats: rows M11–M13, M21–M23, M31–M33 and the translation M41–M43 (M44 = 1).</summary>
    public static Matrix4x4 ReadMatrix4x3(InstanceReader r, int at)
    {
        var f = new float[12];
        for (int i = 0; i < 12; i++) f[i] = r.ReadSingle(at + i * 4);
        return new Matrix4x4(f[0], f[1], f[2], 0, f[3], f[4], f[5], 0, f[6], f[7], f[8], 0, f[9], f[10], f[11], 1);
    }
}
