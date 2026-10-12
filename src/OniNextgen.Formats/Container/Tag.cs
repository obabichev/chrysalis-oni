namespace OniNextgen.Formats.Container;

/// <summary>
/// Four-character template tag such as "TXMP". Files store it as a little-endian uint32,
/// so the bytes on disk are reversed ("PMXT").
/// </summary>
public readonly record struct Tag(uint Value)
{
    public static Tag Parse(string text)
    {
        if (text.Length != 4 || text.Any(c => c > 0x7F))
            throw new ArgumentException($"Tag must be 4 ASCII characters: '{text}'", nameof(text));
        return new Tag((uint)(text[0] << 24 | text[1] << 16 | text[2] << 8 | text[3]));
    }

    public override string ToString() =>
        string.Create(4, Value, static (span, v) =>
        {
            span[0] = (char)(v >> 24);
            span[1] = (char)(v >> 16 & 0xFF);
            span[2] = (char)(v >> 8 & 0xFF);
            span[3] = (char)(v & 0xFF);
        });
}
