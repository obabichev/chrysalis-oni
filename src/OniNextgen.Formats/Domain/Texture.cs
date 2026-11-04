using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A decoded texture: RGBA8, row 0 = top. <paramref name="HasEnvironmentMap"/>: the TXMP links an environment map.
/// <paramref name="Animation"/>: the TXMP links a TXAN of more than one frame; this texture is its frame 0 and
/// <paramref name="LaterFrames"/> holds the others (all of this size).
/// </summary>
public sealed record Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha,
    bool HasEnvironmentMap = false, TextureAnimation? Animation = null, IReadOnlyList<Texture>? LaterFrames = null)
{
    /// <summary>Frame <paramref name="index"/> of the animation; this texture when it has none.</summary>
    public Texture Frame(int index) => index <= 0 || LaterFrames is null ? this : LaterFrames[index - 1];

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
            var (animation, frames) = LoadAnimation(instance, txmp);
            return new Texture(instance.Descriptor.Name, txmp.Width, txmp.Height, rgba, txmp.Flags,
                TextureDecoder.HasTransparency(rgba), txmp.EnvironmentMap != 0, animation, frames);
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

    /// <summary>
    /// The TXAN of a TXMP and its frames after the first (textures.md, Animation). No animation when it has no other frame or
    /// a frame cannot be drawn with the first (another size, or a link to nothing): all the data's frames can.
    /// </summary>
    private static (TextureAnimation?, IReadOnlyList<Texture>?) LoadAnimation(InstanceRef instance, TxmpRecord txmp)
    {
        if (txmp.Animation == 0) return (null, null);
        var file = instance.File;
        if (Link(file, txmp.Animation) is not { } txanInstance || txanInstance.Tag != Txan.Id) return (null, null);
        var txan = Txan.Read(txanInstance);
        var frames = new List<Texture>(txan.FrameLinks.Count);
        for (int i = 1; i < txan.FrameLinks.Count; i++)
        {
            if (Link(file, txan.FrameLinks[i]) is not { } frame || frame.Tag != Txmp.Id || frame.Descriptor.IsPlaceholder) return (null, null);
            var read = Txmp.Read(frame);
            if (read.Width != txmp.Width || read.Height != txmp.Height || read.Animation != 0) return (null, null);
            frames.Add(Load(frame));
        }
        return frames.Count == 0 ? (null, null) : (new TextureAnimation(txan.TicksPerFrame, frames.Count + 1, txmp.Flags), frames);
    }

    private static InstanceRef? Link(InstanceFile file, int link)
    {
        int index = (int)((uint)link >> 8);
        return link != 0 && index < file.Instances.Count ? new InstanceRef(file, index) : null;
    }
}
