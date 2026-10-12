using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Domain;

/// <summary>A decoded texture: RGBA8, row 0 = top. <paramref name="HasEnvironmentMap"/>: the TXMP links an environment map.</summary>
public sealed record Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha,
    bool HasEnvironmentMap = false)
{
    /// <summary>Repeats along U; false when the TXMP sets DisableUWrap (0x4), meaning clamp to edge.</summary>
    public bool RepeatU => (Flags & TextureFlags.DisableUWrap) == 0;

    /// <summary>Repeats along V; false when the TXMP sets DisableVWrap (0x8), meaning clamp to edge.</summary>
    public bool RepeatV => (Flags & TextureFlags.DisableVWrap) == 0;

    /// <summary>
    /// True when the alpha channel means transparency. A texture with an environment map keeps its reflection mask in
    /// alpha instead (all such textures are character textures, e.g. Konoko's face), so it renders opaque.
    /// </summary>
    public bool AlphaIsOpacity => HasAlpha && !HasEnvironmentMap;
}

public static class TextureLoader
{
    public static Texture Load(InstanceRef instance)
    {
        var txmp = Txmp.Read(instance);
        var file = instance.File.FileName;
        if (txmp.Width == 0 || txmp.Height == 0)
            throw new OniFormatException(file, $"empty texture {txmp.Width}x{txmp.Height}", instance.Index, instance.Tag, 0x8C);
        var raw = instance.File.Raw ?? throw new OniFormatException(file,
            $"texture pixels need {Path.ChangeExtension(file, ".raw")}, which is missing", instance.Index, instance.Tag);

        try
        {
            int size = TextureDecoder.DataSize(txmp.Format, txmp.Width, txmp.Height);
            var pixels = raw.Read(txmp.RawOffset, size);
            var rgba = TextureDecoder.Decode(txmp.Format, pixels, txmp.Width, txmp.Height);
            return new Texture(instance.Descriptor.Name, txmp.Width, txmp.Height, rgba, txmp.Flags,
                TextureDecoder.HasTransparency(rgba), txmp.EnvironmentMap != 0);
        }
        catch (NotSupportedException ex)
        {
            throw new OniFormatException(file, ex.Message, instance.Index, instance.Tag, Txmp.FormatOffset, ex);
        }
        catch (OniFormatException ex)
        {
            throw new OniFormatException(file, $"texture pixels: {ex.Message}", instance.Index, instance.Tag, 0x9C, ex);
        }
    }
}
