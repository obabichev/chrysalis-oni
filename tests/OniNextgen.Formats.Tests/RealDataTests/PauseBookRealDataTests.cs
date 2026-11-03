using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The pause screen pages of level0, both sets (hud.md §3.4). No page text is checked or kept: only their shape.</summary>
public class PauseBookRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Items_weapons_and_the_diary_read_from_level0()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var book = PauseBook.Load(data, TextEncodings.Windows1252);
            Assert.Equal(new[] { PauseBook.Ballistic, PauseBook.Energy, PauseBook.Hypo, PauseBook.Invisibility, PauseBook.Shield },
                book.Items.Keys.Order(StringComparer.Ordinal));
            Assert.All(book.Items.Values, p => Assert.NotEmpty(p.Page.Text));
            Assert.NotNull(book.Items[PauseBook.Hypo].Picture);
            Assert.Equal("hypo", book.Items[PauseBook.Hypo].Page.Picture);
            Assert.Equal(10, book.Weapons.Count);
            Assert.True(book.Weapons.ContainsKey("w1_tap"));
            Assert.All(book.Weapons.Values, p => Assert.NotNull(p.Picture));
            // AE files every move page under level 1 (18 pages there), vanilla under the level that teaches it (9).
            Assert.Contains(book.DiaryUpTo(1).Count, new[] { 9, 18 });
            Assert.Equal(new[] { 2, 1 }, book.DiaryUpTo(2).Select(d => d.Level).Distinct());   // the current level's first
            Assert.Equal(32, book.DiaryUpTo(99).Count);
            Assert.Empty(book.DiaryUpTo(0));
        }
    }
}
