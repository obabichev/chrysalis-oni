using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Level descriptor: 64-byte name at 0x08 and raw links (docs/formats/level-objects.md): AKEV 0x48, the object array
/// OBOA 0x4C, legacy character setups AISA 0x64, the object → quads map ONOA 0x74, environment particles ENVP 0x78,
/// corpses CRSA 0x300, the sky box ONSK 0x5C. A link beyond a short (synthetic) instance reads as 0.
/// </summary>
public sealed record OnlvRecord(string Name, int Environment, int ObjectArray = 0, int ObjectQuads = 0, int EnvParticles = 0,
    int Corpses = 0, int LegacySetups = 0, int SkyBox = 0);

public static class Onlv
{
    public static readonly Tag Id = Tag.Parse("ONLV");

    public static OnlvRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int size = r.Size;
        int Link(int at) => at + 4 <= size ? Read32(instance, at) : 0;
        return new OnlvRecord(r.ReadFixedString(0x08, 64), r.ReadInt32(0x48), Link(0x4C), Link(0x74), Link(0x78), Link(0x300),
            Link(0x64), Link(0x5C));
    }

    private static int Read32(InstanceRef instance, int at) => new InstanceReader(instance, Id).ReadInt32(at);
}
