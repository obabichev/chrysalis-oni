namespace OniNextgen.Formats.Container;

/// <summary>Handle to one instance in one file.</summary>
public readonly record struct InstanceRef(InstanceFile File, int Index)
{
    public InstanceDescriptor Descriptor => File.Instances[Index];
    public Tag Tag => Descriptor.Tag;
    public ReadOnlySpan<byte> Data => File.GetData(Index);

    public override string ToString() => $"{File.FileName} #{Index} {Tag} {Descriptor.Name}";
}
