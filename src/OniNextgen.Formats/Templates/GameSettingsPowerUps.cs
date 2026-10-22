using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// How a power-up lying in the level looks (weapons.md §2.3): its M3GM name (without the tag), the glow texture lying
/// flat under it (TXMP name, may be empty) and the glow's size in units.
/// </summary>
public sealed record PowerUpLook(string Model, string Glow, Vector2 GlowSize);

/// <summary>
/// The power-up models, glow textures and glow sizes of the game settings (<c>ONGSgame_settings</c>, level0).
/// </summary>
public static class GameSettingsPowerUps
{
    /// <summary>Slots per array: the six <see cref="PowerUpKind"/>s in order, then one unused.</summary>
    public const int Slots = 7;

    /// <summary>
    /// The model names (char[128] each), the glow names (char[128] each), the glow sizes (2 floats each).
    /// </summary>
    public const int ModelsAt = 0xA0, GlowsAt = 0x420, SizesAt = 0x7A0, NameLength = 128;

    /// <summary>The look of each <see cref="PowerUpKind"/>, in kind order.</summary>
    public static IReadOnlyList<PowerUpLook> Read(InstanceFile level0)
    {
        if (!level0.TryFind(GameSettingsSounds.InstanceName, out int index))
            throw new OniFormatException(level0.FileName, $"{GameSettingsSounds.InstanceName} is missing");
        var r = new InstanceReader(new InstanceRef(level0, index), GameSettingsSounds.Id);
        var looks = new PowerUpLook[Enum.GetValues<PowerUpKind>().Length];
        for (int i = 0; i < looks.Length; i++)
            looks[i] = new PowerUpLook(r.ReadFixedString(ModelsAt + i * NameLength, NameLength),
                r.ReadFixedString(GlowsAt + i * NameLength, NameLength), r.ReadVector2(SizesAt + i * 8));
        return looks;
    }
}
