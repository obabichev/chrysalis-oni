namespace OniNextgen.Formats.Textures;

/// <summary>TXMP flags we use. Other bits occur (0x10, 0x40, 0x100, 0x200, 0x1000 on almost all, ...) and are ignored.</summary>
[Flags]
public enum TextureFlags : uint
{
    None = 0,
    HasMipMaps = 0x1,
    DisableUWrap = 0x4,
    DisableVWrap = 0x8,
    AdditiveBlend = 0x400,
}
