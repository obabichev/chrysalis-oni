using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class ObanTests
{
    [Fact]
    public void Reads_flags_matrices_counts_and_keys()
    {
        var keys = new[]
        {
            new ObanKey(new Quaternion(0.1f, 0.2f, 0.3f, 0.9f), new Vector3(1, 2, 3), 0),
            new ObanKey(new Quaternion(-0.5f, 0.5f, -0.5f, 0.5f), new Vector3(-4, 5.5f, 6), 5),
        };
        var scale = Matrix4x4.CreateScale(2, 3, 4);
        var b = new DatFileBuilder();
        b.Add("OBAN", "OBANdoor_test", AnimationObjectPayloads.Oban(ObanFlags.Local | ObanFlags.Loop, 6, 3, scale, keys));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build());

        var oban = Oban.Read(new InstanceRef(file, 0));

        Assert.Equal(("door_test", ObanFlags.Local | ObanFlags.Loop), (oban.Name, oban.Flags));
        Assert.Equal((80, 6, 3), (oban.FrameLength, oban.FrameCount, oban.HalfStopFrame));
        Assert.Equal(Matrix4x4.CreateTranslation(1, 2, 3), oban.InitialTransform);
        Assert.Equal(scale, oban.BaseTransform);
        Assert.Equal(keys, oban.Keys);
    }

    [Fact]
    public void A_key_count_beyond_the_instance_throws()
    {
        var payload = AnimationObjectPayloads.Oban(ObanFlags.None, 2, 0, null,
            new ObanKey(Quaternion.Identity, Vector3.Zero, 0), new ObanKey(Quaternion.Identity, Vector3.Zero, 1));
        var b = new DatFileBuilder();
        b.Add("OBAN", "OBANcut", payload[..^32]);
        var file = InstanceFile.Parse("t.dat", b.Build());

        Assert.Throws<OniFormatException>(() => Oban.Read(new InstanceRef(file, 0)));
    }
}
