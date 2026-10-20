using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic OBAN and FILM payloads for <see cref="DatFileBuilder"/> (docs/formats/cutscenes.md §1.1, §2.1).</summary>
public static class AnimationObjectPayloads
{
    /// <summary>An OBAN payload; the initial transform is key 0's translation, the base transform defaults to identity.</summary>
    public static byte[] Oban(ObanFlags flags, int frameCount, int halfStop, Matrix4x4? baseTransform, params ObanKey[] keys)
    {
        var w = new PayloadWriter().At(0x14).UInt32((uint)flags);
        Matrix(w, Matrix4x4.CreateTranslation(keys.Length > 0 ? keys[0].Translation : Vector3.Zero));
        Matrix(w, baseTransform ?? Matrix4x4.Identity);
        w.Int16(80).Int16((short)frameCount).Int16((short)halfStop).UInt16((ushort)keys.Length);
        foreach (var k in keys)
            w.Single(k.Rotation.X).Single(k.Rotation.Y).Single(k.Rotation.Z).Single(k.Rotation.W)
                .Vector3(k.Translation.X, k.Translation.Y, k.Translation.Z).Int32(k.Frame);
        return w.ToArray();
    }

    /// <summary>A FILM payload; <paramref name="special1"/>/<paramref name="special2"/> are raw links (0 = none).</summary>
    public static byte[] Film(Vector3 position, float facing, float desiredFacing, float aimLeftRight, float aimUpDown,
        int frameCount, int special1, int special2, params FilmKey[] keys)
    {
        var w = new PayloadWriter().At(0x08).Vector3(position.X, position.Y, position.Z).Single(facing).Single(desiredFacing)
            .Single(aimLeftRight).Single(aimUpDown).Int32(frameCount).Int32(special1).Int32(special2)
            .UInt32(0xDEADBEEF).UInt32(0xDEADBEEF).UInt32(0xDEADBEEF)   // padding (junk in vanilla)
            .Int32(keys.Length);
        foreach (var k in keys)
            w.Single(k.TurnUpDown).Single(k.TurnLeftRight).UInt32((uint)k.Keys).UInt32((uint)((ulong)k.Keys >> 32))
                .Int32(k.Frame).UInt32(0xCAFEF00D);
        return w.ToArray();
    }

    private static void Matrix(PayloadWriter w, Matrix4x4 m) =>
        w.Single(m.M11).Single(m.M12).Single(m.M13).Single(m.M21).Single(m.M22).Single(m.M23)
            .Single(m.M31).Single(m.M32).Single(m.M33).Single(m.M41).Single(m.M42).Single(m.M43);
}
