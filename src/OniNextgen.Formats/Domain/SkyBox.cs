using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A planet (sun or moon) drawn on the sky: its texture, its size and its direction (radians).</summary>
public sealed record SkyPlanet(Texture Texture, float Width, float Height, float Elevation, float Azimuth);

/// <summary>
/// A level's sky (docs/formats/environment.md, ONSK): the decoded face textures in <see cref="Onsk"/> slot order (top,
/// left, right, front, back, bottom; null where the slot is empty or does not decode) and the planets that decode.
/// </summary>
public sealed record SkyBox(string Name, IReadOnlyList<Texture?> Faces, IReadOnlyList<SkyPlanet> Planets)
{
    public Texture? Face(int slot) => (uint)slot < (uint)Faces.Count ? Faces[slot] : null;
}

public static class SkyBoxLoader
{
    /// <summary>
    /// The sky the level's ONLV names, null when it names none or the link does not resolve (AE level 4 names
    /// <c>ONSKsky13</c>, a placeholder found in no file: no sky).
    /// </summary>
    public static SkyBox? Load(LevelFiles files, InstanceRef onlvRef, int link, ICollection<string>? unresolved = null)
    {
        if (link == 0 || files.Resolve(onlvRef, link, unresolved) is not { } onskRef) return null;
        var onsk = Onsk.Read(onskRef);
        var faces = onsk.Faces.Select(face => Decode(files, onskRef, face, unresolved)).ToArray();
        var planets = onsk.Planets
            .Select(p => Decode(files, onskRef, p.Texture, unresolved) is { } texture
                ? new SkyPlanet(texture, p.Width, p.Height, p.Elevation, p.Azimuth) : null)
            .OfType<SkyPlanet>().ToList();
        return new SkyBox(onskRef.Descriptor.Name ?? "", faces, planets);
    }

    private static Texture? Decode(LevelFiles files, InstanceRef from, int link, ICollection<string>? unresolved)
    {
        if (link == 0 || files.Resolve(from, link, unresolved) is not { } txmp) return null;
        try
        {
            return TextureLoader.Load(txmp);
        }
        catch (OniFormatException)
        {
            return null;
        }
    }
}
