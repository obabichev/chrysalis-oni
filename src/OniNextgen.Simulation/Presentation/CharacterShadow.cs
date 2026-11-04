using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// The blob under a character by its height above the floor (characters.md "Shadow"; the fields' names are OniSplit's, the
/// two-stage rule is inferred from them, the original's code is not available): from the floor to the fade height the size
/// goes from SizeMax to SizeFade and the alpha from AlphaMax to AlphaFade; from there to the maximum height the size goes on
/// to SizeMin and the alpha to nothing. From the maximum height up there is no shadow.
/// </summary>
public static class CharacterShadow
{
    /// <summary>The shadow at <paramref name="height"/> units above the floor (null: none): half its side in units, alpha 0–1.</summary>
    public static (float Size, float Alpha)? At(OnccShadow data, float height)
    {
        if (data.Texture == 0 || height >= data.MaxHeight) return null;
        height = Math.Max(height, 0);
        if (height < data.FadeHeight)
        {
            float t = height / data.FadeHeight;
            return (Lerp(data.SizeMax, data.SizeFade, t), Lerp(data.AlphaMax, data.AlphaFade, t) / 255);
        }
        float rest = (height - data.FadeHeight) / (data.MaxHeight - data.FadeHeight);
        return (Lerp(data.SizeFade, data.SizeMin, rest), Lerp(data.AlphaFade, 0, rest) / 255);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
