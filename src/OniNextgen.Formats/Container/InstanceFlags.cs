namespace OniNextgen.Formats.Container;

/// <summary>Descriptor flags we understand. Vanilla files also set 0x8 and high bits; their meaning is unknown and ignored.</summary>
[Flags]
public enum InstanceFlags : uint
{
    None = 0,
    Unnamed = 0x1,
    Placeholder = 0x2,
}
