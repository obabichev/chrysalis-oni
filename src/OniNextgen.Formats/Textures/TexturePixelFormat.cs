namespace OniNextgen.Formats.Textures;

/// <summary>TXMP pixel formats seen in PC retail and AE data (0x90 in TXMP).</summary>
public enum TexturePixelFormat : uint
{
    Bgra4444 = 0,
    Bgr555 = 1,
    Bgra5551 = 2,
    Bgrx8888 = 8,
    Dxt1 = 9,
}
