using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Body set: five raw TRCM links at 0x08, lowest detail first (0 xlow … 4 xhigh).</summary>
public static class Trbs
{
    public static readonly Tag Id = Tag.Parse("TRBS");
    public const int DetailLevels = 5;

    public static int[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var result = new int[DetailLevels];
        for (int i = 0; i < DetailLevels; i++) result[i] = r.ReadInt32(0x08 + i * 4);
        return result;
    }
}

/// <summary>One body at one detail level. Link fields hold raw links.</summary>
public sealed record TrcmRecord(int PartCount, int Geometries, int Translations, int Hierarchy);

public static class Trcm
{
    public static readonly Tag Id = Tag.Parse("TRCM");

    public static TrcmRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new TrcmRecord(r.ReadUInt16(0x0C), r.ReadInt32(0x5C), r.ReadInt32(0x60), r.ReadInt32(0x64));
    }
}

/// <summary>Per-part geometry: uint16 count at 0x1E, raw M3GM links at 0x20.</summary>
public static class Trga
{
    public static readonly Tag Id = Tag.Parse("TRGA");

    public static int[] Read(InstanceRef instance) => PerPart.ReadLinks(instance, Id);
}

/// <summary>Per-part rest offsets from the parent: uint16 count at 0x1E, Vector3 elements at 0x20.</summary>
public static class Trta
{
    public static readonly Tag Id = Tag.Parse("TRTA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x20 + i * 12);
        return result;
    }
}

/// <summary>One TRIA element. Index 0 in <see cref="FirstChild"/> and <see cref="Sibling"/> means none.</summary>
public readonly record struct TriaEntry(byte Parent, byte FirstChild, byte Sibling);

/// <summary>Per-part hierarchy: uint16 count at 0x1E, 4-byte elements (parent, first child, next sibling, unused) at 0x20.</summary>
public static class Tria
{
    public static readonly Tag Id = Tag.Parse("TRIA");

    public static TriaEntry[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 4);
        var result = new TriaEntry[count];
        for (int i = 0; i < count; i++)
            result[i] = new TriaEntry(r.ReadByte(0x20 + i * 4), r.ReadByte(0x21 + i * 4), r.ReadByte(0x22 + i * 4));
        return result;
    }
}

/// <summary>Per-part textures: uint16 count at 0x1E, raw TXMP links at 0x20 (index = body part).</summary>
public static class Trma
{
    public static readonly Tag Id = Tag.Parse("TRMA");

    public static int[] Read(InstanceRef instance) => PerPart.ReadLinks(instance, Id);
}

internal static class PerPart
{
    public static int[] ReadLinks(InstanceRef instance, Tag tag)
    {
        var r = new InstanceReader(instance, tag);
        int count = r.ReadArrayCount16(0x1E, 0x20, 4);
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadInt32(0x20 + i * 4);
        return result;
    }
}
