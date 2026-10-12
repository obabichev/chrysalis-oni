using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Adds synthetic TRAMs and TRACs to a <see cref="DatFileBuilder"/> whose .raw is <paramref name="raw"/>.</summary>
public static class AnimationPayloads
{
    public static int AddTram(DatFileBuilder b, RawBlob raw, string name, AnimationType type,
        AnimationState from = AnimationState.Standing, AnimationState to = AnimationState.Standing,
        AnimationVarient varient = AnimationVarient.None, AnimationFlags flags = AnimationFlags.None, int frames = 3)
    {
        var tram = new TramWriter(frames) { Type = type, FromState = from, ToState = to, Varient = varient, Flags = flags };
        return b.Add("TRAM", name, tram.Build(raw));
    }

    /// <summary>A TRAC with the given parent (index into the same file, or -1 for none) and (weight, TRAM index) entries.</summary>
    public static int AddTrac(DatFileBuilder b, string name, int parent, params (ushort Weight, int Tram)[] entries)
    {
        var w = new PayloadWriter().At(0x18).Int32(parent < 0 ? 0 : Link.Encode(parent)).UInt16(0)
            .UInt16((ushort)entries.Length);
        foreach (var (weight, tram) in entries) w.UInt16(weight).UInt16(0).UInt32(0).Int32(Link.Encode(tram));
        return b.Add("TRAC", name, w.ToArray());
    }
}
