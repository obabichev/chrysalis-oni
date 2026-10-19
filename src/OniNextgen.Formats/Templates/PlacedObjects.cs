using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// A weapon lying in a level (WEAP object, docs/formats/weapons.md §5.1): the ONWC class name without prefix, the
/// position in raw Oni units, rotation in degrees and the editor flags (1 = locked; no gameplay meaning). It has no
/// ammo field: placed weapons start full (R-PlacedAmmo).
/// </summary>
public sealed record WeaponPlacement(uint Id, string WeaponClass, Vector3 Position, Vector3 Rotation, uint Flags);

/// <summary>Power-up kinds (OniSplit names; PWRU tags AMMB, AMME, HYPO, SHLD, INVI, ALSI).</summary>
public enum PowerUpKind { Ammo, EnergyCell, Hypo, Shield, Invisibility, Lsi }

/// <summary>A power-up lying in a level (PWRU object): ballistic clip, energy cell, hypo, force shield, phase cloak or LSI.</summary>
public sealed record PowerUpPlacement(uint Id, PowerUpKind Kind, Vector3 Position, Vector3 Rotation);

public static class WeaponObjects
{
    public static readonly Tag Id = Tag.Parse("WEAP");

    /// <summary>Bytes from the type tag: the 0x24-byte header and char[32] class name.</summary>
    public const int Size = 0x44;

    public static WeaponPlacement Read(ObjcObject o, string context)
    {
        if (o.Type != Id) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected WEAP");
        if (o.Data.Length < Size) throw new OniFormatException(context, $"WEAP object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        var name = o.Data.AsSpan(0x24, 32);
        int end = name.IndexOf((byte)0);
        return new WeaponPlacement(o.Id, Encoding.Latin1.GetString(end < 0 ? name : name[..end]), o.Position, o.Rotation,
            o.EditorFlags);
    }
}

public static class PowerUpObjects
{
    public static readonly Tag Id = Tag.Parse("PWRU");

    /// <summary>Bytes from the type tag: the 0x24-byte header and the four-letter kind in reading order.</summary>
    public const int Size = 0x28;

    public static PowerUpPlacement Read(ObjcObject o, string context)
    {
        if (o.Type != Id) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected PWRU");
        if (o.Data.Length < Size) throw new OniFormatException(context, $"PWRU object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        string code = Encoding.ASCII.GetString(o.Data, 0x24, 4);
        var kind = code switch
        {
            "AMMB" => PowerUpKind.Ammo,
            "AMME" => PowerUpKind.EnergyCell,
            "HYPO" => PowerUpKind.Hypo,
            "SHLD" => PowerUpKind.Shield,
            "INVI" => PowerUpKind.Invisibility,
            "ALSI" => PowerUpKind.Lsi,
            _ => throw new OniFormatException(context, $"PWRU object {o.Id} has unknown kind '{code}'"),
        };
        return new PowerUpPlacement(o.Id, kind, o.Position, o.Rotation);
    }
}
