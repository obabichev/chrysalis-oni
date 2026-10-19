using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class TrscTests
{
    [Fact]
    public void Reads_a_screen_list_and_a_screen()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int tram = AnimationPayloads.AddTram(b, raw, "TRAMKONRIFstand_fire_arc", AnimationType.Anything, frames: 16);
        int tras = b.Add("TRAS", "TRASKONRIFaim_screen_stand", new PayloadWriter().At(0x08).Int32(Link.Encode(tram))
            .Single(MathF.PI / 4).Single(MathF.PI / 4).UInt16(2).UInt16(2)
            .Single(MathF.PI / 3).Single(MathF.PI / 2).UInt16(1).UInt16(3).ToArray());
        int trsc = b.Add("TRSC", "TRSCkonoko_screens", new PayloadWriter().At(0x1E).UInt16(2)
            .Int32(Link.Encode(tras)).Int32(0).ToArray());
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile("t.raw"));

        Assert.Equal(new[] { Link.Encode(tras), 0 }, Trsc.ReadScreens(new InstanceRef(file, trsc)));
        Assert.Equal(new TrasRecord(Link.Encode(tram), MathF.PI / 4, MathF.PI / 4, 2, 2, MathF.PI / 3, MathF.PI / 2, 1, 3),
            Tras.Read(new InstanceRef(file, tras)));
        Assert.Throws<OniFormatException>(() => Tras.Read(new InstanceRef(file, trsc)));       // wrong tag
    }
}
