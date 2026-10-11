using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level descriptor: 64-byte name at 0x08, AKEV link at 0x48.</summary>
public sealed record OnlvRecord(string Name, int Environment);

public static class Onlv
{
    public static readonly Tag Id = Tag.Parse("ONLV");

    public static OnlvRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new OnlvRecord(r.ReadFixedString(0x08, 64), r.ReadInt32(0x48));
    }
}
