using System.Security.Cryptography;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Subtitles, messages, text consoles and objectives of both sets against docs/formats/sound.md §5 and §10.</summary>
public class TextRealDataTests
{
    private static readonly OniNextgen.Formats.Domain.LoadOptions Strict = new() { Strict = true };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level0_tables_are_windows_1251_and_resolve_dialogue_lines()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var text = GameTextLoader.Load(data, 1, options: Strict);

            Assert.Equal(1251, text.Encoding.CodePage);
            Assert.Equal((609, 147), (text.SubtitleCount, text.MessageCount));
            Assert.Equal("01_01_01", text.SubtitleKey("c01_01_01griffin"));
            Assert.Equal("00_01_113", text.SubtitleKey("c00_01_113shinatama"));
            Assert.Equal("00_01_18", text.SubtitleKey("c00_01_18shinatama"));
            Assert.Null(text.SubtitleKey("c00_01_35shinatama"));
            Assert.Null(text.SubtitleKey("mus_chase"));

            // The first line's text is pinned by its hash, never by the text itself.
            var first = text.Subtitle("c01_01_01griffin")!;
            Assert.True(first[0] is >= 'А' and <= 'я', "starts with a Cyrillic letter");
            Assert.Contains(':', first);
            Assert.Equal("132074929383a7f8000f903849b7388da902347d7ad19f5008fc47b140a14fc3",
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(first))).ToLowerInvariant());

            Assert.NotNull(text.Message("good"));
            Assert.NotNull(text.Message("XWELCOME"));
            Assert.Null(text.Message("xwelcom"));
            Assert.Empty(text.Issues);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level0_tables_keep_their_file_order()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenFiles(0);
            data.Globals.TryFind(GameTextLoader.SubtitlesName, out int subtitles);
            data.Globals.TryFind(GameTextLoader.MessagesName, out int messages);

            Assert.Equal("01_01_01", OniNextgen.Formats.Templates.Subt.Read(new InstanceRef(data.Globals, subtitles), files)[0].Key);
            Assert.Equal(new[] { "good", "xwelcome" },
                OniNextgen.Formats.Templates.Subt.Read(new InstanceRef(data.Globals, messages), files).Take(2).Select(e => e.Key));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_has_its_text_consoles_and_objectives()
    {
        var consoles = new Dictionary<int, int>
        {
            [1] = 13, [2] = 5, [3] = 4, [4] = 3, [6] = 6, [8] = 6, [9] = 4, [10] = 2, [11] = 1, [12] = 0, [13] = 0, [14] = 2,
            [18] = 5, [19] = 5,
        };
        var objectives = new Dictionary<int, int>
        {
            [1] = 4, [2] = 4, [3] = 6, [4] = 3, [6] = 5, [8] = 5, [9] = 3, [10] = 5, [11] = 5, [12] = 3, [13] = 2, [14] = 4,
            [18] = 5, [19] = 7,
        };
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in data.LevelNumbers)
            {
                var text = GameTextLoader.Load(data, level, options: Strict);
                Assert.Equal(consoles[level], text.Consoles.Count);
                Assert.Equal((level, objectives[level]), (text.Objectives!.Level, text.Objectives.Pages.Count));
                Assert.All(text.Consoles, c => Assert.NotEmpty(c.Pages));
            }

            var level1 = GameTextLoader.Load(data, 1, options: Strict);
            Assert.Equal(Enumerable.Range(0, 13).Select(i => $"level_1{(char)('a' + i)}"), level1.Consoles.Select(c => c.Name).Order());
            Assert.NotNull(level1.Console("LEVEL_1A"));
            var page4 = level1.Objectives!.Pages[3];
            Assert.Equal("wh_1", page4.Picture);
            Assert.Equal(2, page4.Text.Count);
            Assert.All(level1.AllText, s => Assert.DoesNotContain('\0', s));
        }
    }
}
