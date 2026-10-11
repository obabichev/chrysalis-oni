namespace OniNextgen.Formats.Container;

/// <param name="DataStart">Absolute file offset of the instance's 8-byte header; 0 when <paramref name="Size"/> is 0.</param>
/// <param name="Size">Bytes including the 8-byte instance header; 0 for placeholders.</param>
public sealed record InstanceDescriptor(int Index, Tag Tag, string? Name, int DataStart, int Size, InstanceFlags Flags)
{
    public bool IsPlaceholder => (Flags & InstanceFlags.Placeholder) != 0;
}
