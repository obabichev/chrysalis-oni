namespace OniNextgen.Formats.Textures;

/// <summary>TXMP flags we use. Other bits occur (0x10, 0x40, 0x100, 0x200, 0x1000 on almost all, ...) and are ignored.</summary>
[Flags]
public enum TextureFlags : uint
{
    None = 0,
    HasMipMaps = 0x1,
    DisableUWrap = 0x4,
    DisableVWrap = 0x8,
    /// <summary>Animation order: forward, then back (OniSplit: AnimBackToBack).</summary>
    AnimPingPong = 0x40,
    /// <summary>Animation order: a random frame each step (OniSplit: AnimRandom).</summary>
    AnimRandomOrder = 0x80,
    /// <summary>Animation time: each user starts at a random frame (OniSplit: AnimUseLocalTime).</summary>
    AnimRandomStart = 0x100,
    AdditiveBlend = 0x400,
    /// <summary>Animation time: the frame does not change; with <see cref="AnimRandomStart"/> a random one held (OniSplit: AnimIgnoreGlobalTime).</summary>
    AnimDontAnimate = 0x4000,
}
