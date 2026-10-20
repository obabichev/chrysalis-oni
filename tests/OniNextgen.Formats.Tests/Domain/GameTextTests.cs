using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class GameTextTests
{
    private static readonly Encoding Cp1251 = TextEncodings.Windows1251;

    private static SubtitleEntry Entry(string key, string text) => new(key, Cp1251.GetBytes(text));

    private static GameText Table(params SubtitleEntry[] subtitles) =>
        new(Cp1251, subtitles, new[] { Entry("good", "Хорошо"), Entry("xwelcome", "[c.Привет]") }, Array.Empty<TextConsole>(), null);

    [Fact]
    public void A_line_takes_the_first_key_in_file_order_that_it_starts_with()
    {
        var text = Table(Entry("00_01_113", "first"), Entry("00_01_11", "second"), Entry("c07_02_06civ1", "letter"),
            Entry("01_01_01", "Гриффин: текст"));

        Assert.Equal("00_01_113", text.SubtitleKey("c00_01_113shinatama"));   // 00_01_113 precedes 00_01_11
        Assert.Equal("00_01_11", text.SubtitleKey("c00_01_11shinatama"));
        Assert.Equal("00_01_113", text.SubtitleKey("C00_01_113SHINATAMA"));
        Assert.Equal("c07_02_06civ1", text.SubtitleKey("c07_02_06civ1"));      // a letter-initial key keeps the first character
        Assert.Null(text.SubtitleKey("x07_02_06civ1"));
        Assert.Null(text.SubtitleKey("c00_01_35shinatama"));
        Assert.Null(text.SubtitleKey("mus_chase"));
        Assert.Null(text.SubtitleKey(""));
        Assert.Equal("Гриффин: текст", text.Subtitle("c01_01_01Griffin"));
    }

    [Fact]
    public void Messages_match_their_whole_key_ignoring_case()
    {
        var text = Table();

        Assert.Equal("Хорошо", text.Message("GOOD"));
        Assert.Equal("[c.Привет]", text.Message("xwelcome"));
        Assert.Null(text.Message("xwel"));
        Assert.Equal(new[] { "Хорошо", "[c.Привет]" }, text.AllText);
    }

    [Fact]
    public void Cyrillic_bytes_select_windows_1251_and_the_override_wins()
    {
        var russian = Cp1251.GetBytes("Привет, мир");
        var western = new byte[] { 0x49, 0x74, 0x92, 0x73, 0x20, 0x93, 0x6F, 0x6B, 0x94, 0x20, 0x97, 0x20, 0xA9, 0xE9 };

        Assert.Equal(1251, TextEncodings.Detect(new[] { russian }).CodePage);
        Assert.Equal(1252, TextEncodings.Detect(new[] { western }).CodePage);
        Assert.Equal(1252, TextEncodings.Detect(Array.Empty<byte[]>()).CodePage);
        Assert.Equal(65001, TextEncodings.Detect(new[] { russian }, "utf-8").CodePage);
        Assert.Equal(1251, TextEncodings.Detect(new[] { western }, "1251").CodePage);
    }

    [Fact]
    public void Subtitle_tables_read_keys_and_text_bytes_in_file_order()
    {
        var raw = new RawBlob();
        var block = new MemoryStream();
        var offsets = new List<int>();
        foreach (var (key, text) in new[] { ("01_01_01", "Гриффин: раз"), ("good", "Хорошо"), ("long", new string('ж', 3000)) })
        {
            offsets.Add((int)block.Length);
            block.Write(Encoding.ASCII.GetBytes(key));
            block.WriteByte(0);
            block.Write(Cp1251.GetBytes(text));
            block.WriteByte(0);
        }
        var w = new PayloadWriter().At(0x08).FixedString("", 16).UInt32(raw.Add(block.ToArray())).Int32(offsets.Count);
        foreach (var o in offsets) w.Int32(o);
        var b = new DatFileBuilder();
        b.Add("SUBT", "SUBTsubtitles", w.ToArray());
        using var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
        using var files = new LevelFiles(file, file);

        var entries = Subt.Read(new InstanceRef(file, 0), files);

        Assert.Equal(new[] { "01_01_01", "good", "long" }, entries.Select(e => e.Key));
        Assert.Equal("Гриффин: раз", Cp1251.GetString(entries[0].Text));
        Assert.Equal(3000, entries[2].Text.Length);   // past the first 1,024-byte read
    }

    /// <summary>
    /// A level file with TxtCtest (two pages: page 1 with picture PSpcpic and a heading, page 2 without a picture and
    /// with a hint) and OPgelevel_9 (level 9, the same pages).
    /// </summary>
    private static InstanceFile TextLevel()
    {
        var b = new DatFileBuilder();
        int picture = b.AddPlaceholder("PSpc", "PSpcpic");
        int Igst(string text, uint colour, short size, uint style, ushort flags) => b.Add("IGSt", null, new PayloadWriter()
            .At(0x08).Int32(0).UInt32(style).UInt32(colour).Int16(size).UInt16(flags)
            .FixedString(Encoding.Latin1.GetString(Cp1251.GetBytes(text)), TextRecords.ParagraphLength).ToArray());
        int Items(string tag, params int[] items)
        {
            var w = new PayloadWriter().At(0x1C).Int32(items.Length);
            foreach (var i in items) w.Int32(Link.Encode(i));
            return b.Add(tag, null, w.ToArray());
        }
        int heading = Igst("Заголовок", 0xFFFF8000, 7, 1, 14);
        int body = Igst("Текст", 0, 0, 0, 0);
        int hint = Igst("Подсказка", 0, 0, 0, 0);
        int page1 = b.Add("IGPG", null, new PayloadWriter().At(0x18).Int32(Link.Encode(picture))
            .Int32(Link.Encode(Items("IGSA", heading, body))).Int32(0).ToArray());
        int page2 = b.Add("IGPG", null, new PayloadWriter().At(0x18).Int32(0).Int32(Link.Encode(Items("IGSA", body)))
            .Int32(Link.Encode(Items("IGSA", hint))).ToArray());
        int pages = Items("IGPA", page1, page2);
        b.Add("TxtC", "TxtCtest", new PayloadWriter().At(0x08).Int32(Link.Encode(pages)).ToArray());
        b.Add("OPge", "OPgelevel_9", new PayloadWriter().At(0x0A).Int16(9).Int32(Link.Encode(pages)).ToArray());
        return InstanceFile.Parse("level9_Final.dat", b.Build());
    }

    [Fact]
    public void Text_consoles_and_objectives_read_their_pages_and_inherit_the_picture()
    {
        using var level = TextLevel();
        using var files = new LevelFiles(level, level);
        level.TryFind("TxtCtest", out int txtc);
        level.TryFind("OPgelevel_9", out int opge);

        var console = TextRecords.ReadConsole(new InstanceRef(level, txtc), files, Cp1251);
        var objectives = TextRecords.ReadObjectives(new InstanceRef(level, opge), files, Cp1251);

        Assert.Equal("test", console.Name);
        Assert.Equal(2, console.Pages.Count);
        Assert.Equal(("pic", "pic"), (console.Pages[0].Picture, console.Pages[1].Picture));
        Assert.Equal(new TextParagraph("Заголовок", 0xFFFF8000, 7, 1, 14), console.Pages[0].Text[0]);
        Assert.Equal(new[] { "Заголовок", "Текст" }, console.Pages[0].Text.Select(p => p.Text));
        Assert.Empty(console.Pages[0].Hint);
        Assert.Equal("Подсказка", Assert.Single(console.Pages[1].Hint).Text);
        Assert.Equal(9, objectives.Level);
        Assert.Equal(console.Pages, objectives.Pages, new PageComparer());
    }

    private sealed class PageComparer : IEqualityComparer<TextPage>
    {
        public bool Equals(TextPage? x, TextPage? y) => x!.Picture == y!.Picture && x.Text.SequenceEqual(y.Text) && x.Hint.SequenceEqual(y.Hint);
        public int GetHashCode(TextPage obj) => 0;
    }
}
