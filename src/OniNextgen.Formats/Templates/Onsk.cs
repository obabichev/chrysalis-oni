using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One ONSK planet slot: its TXMP link and its size and place on the sky (radians).</summary>
public sealed record OnskPlanet(int Texture, float Width, float Height, float Elevation, float Azimuth);

/// <summary>
/// The sky box an ONLV names at 0x5C (docs/formats/environment.md, ONSK): six TXMP links for the faces (top, left,
/// right, front, back, bottom), the planets in use, the sun flare and star textures and counts.
/// </summary>
public sealed record OnskRecord(int[] Faces, IReadOnlyList<OnskPlanet> Planets, int SunFlare, bool NoSunFlare, int[] Stars,
    float SunFlareSize, float SunFlareIntensity, int StarCount, int RandomSeed);

public static class Onsk
{
    public static readonly Tag Id = Tag.Parse("ONSK");

    /// <summary>The face slots in data order (0x08 + 4 × slot).</summary>
    public const int Top = 0, Left = 1, Right = 2, Front = 3, Back = 4, Bottom = 5;

    public const int PlanetSlots = 8, StarSlots = 5;

    /// <summary>
    /// Layout (256 bytes, [D] against OniSplit's XML of all four level0 skies): 0x08 TXMP[6] faces, 0x20 TXMP[8] planets,
    /// 0x40 TXMP sun flare, 0x44 TXMP[5] stars, 0x58 int32 planet count, 0x5C int32 no-sun-flare (−1 in all data),
    /// 0x60/0x80/0xA0/0xC0 float[8] planet widths, heights, elevations, azimuths, 0xE0 float sun flare size, 0xE4 float
    /// sun flare intensity, 0xE8 int32 star count, 0xEC int32 random seed, 0xF0 int32 (1, unknown). Only the first
    /// planet-count planet slots are read (the rest hold 0xDEADDEAD fill).
    /// </summary>
    public static OnskRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var faces = new int[6];
        for (int i = 0; i < faces.Length; i++) faces[i] = r.ReadInt32(0x08 + 4 * i);
        int planetCount = Math.Clamp(r.ReadInt32(0x58), 0, PlanetSlots);
        var planets = new OnskPlanet[planetCount];
        for (int i = 0; i < planetCount; i++)
            planets[i] = new OnskPlanet(r.ReadInt32(0x20 + 4 * i), r.ReadSingle(0x60 + 4 * i), r.ReadSingle(0x80 + 4 * i),
                r.ReadSingle(0xA0 + 4 * i), r.ReadSingle(0xC0 + 4 * i));
        var stars = new int[StarSlots];
        for (int i = 0; i < stars.Length; i++) stars[i] = r.ReadInt32(0x44 + 4 * i);
        return new OnskRecord(faces, planets, r.ReadInt32(0x40), r.ReadInt32(0x5C) != 0, stars, r.ReadSingle(0xE0),
            r.ReadSingle(0xE4), r.ReadInt32(0xE8), r.ReadInt32(0xEC));
    }
}
