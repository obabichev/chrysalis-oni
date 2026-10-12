using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats;

/// <summary>Malformed or unsupported Oni data. The message always says where: file, instance, tag, offset.</summary>
public sealed class OniFormatException : Exception
{
    public OniFormatException(string file, string message, int? instance = null, Tag? tag = null,
        long? offset = null, Exception? inner = null)
        : base(Describe(file, message, instance, tag, offset), inner)
    {
        File = file;
        Instance = instance;
        Tag = tag;
        Offset = offset;
    }

    public string File { get; }
    public int? Instance { get; }
    public Tag? Tag { get; }
    public long? Offset { get; }

    private static string Describe(string file, string message, int? instance, Tag? tag, long? offset)
    {
        var text = new StringBuilder(file);
        if (instance is int index) text.Append(" #").Append(index);
        if (tag is Tag t) text.Append(' ').Append(t);
        if (offset is long at) text.Append(" @0x").Append(at.ToString("X"));
        return text.Append(": ").Append(message).ToString();
    }
}
