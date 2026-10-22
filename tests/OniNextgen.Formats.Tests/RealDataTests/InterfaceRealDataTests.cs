using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The HUD art, fonts, dialogs, help labels, UI skin and health ramp of both sets against docs/formats/hud.md §6.</summary>
public class InterfaceRealDataTests
{
    private static readonly LoadOptions Strict = new() { Strict = true };

    private static InterfaceData Load(GameData data)
    {
        using var files = data.OpenFiles(0);
        return InterfaceLoader.Load(files, Strict);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Hud_textures_are_found_by_exact_name()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ui = Load(data);
            Assert.Empty(ui.Issues);
            foreach (string name in new[] { "TXMPleft", "TXMPright", "TXMPleftRing", "TXMPrightRing", "TXMPleft_help", "TXMPright_help" })
                Assert.Equal((128, 128), (ui.Art[name].Width, ui.Art[name].Height));
            Assert.Equal((32, 32), (ui.Art["TXMPupdn_arrow"].Width, ui.Art["TXMPupdn_arrow"].Height));
            Assert.False(ui.Art.ContainsKey("TXMPlsi_icon"));
            Assert.Same(ui.Art["TXMPnotfoundtex"], ui.ArtOf("TXMPlsi_icon"));
            Assert.Equal((64, 64), (ui.Art["TXMPnotfoundtex"].Width, ui.Art["TXMPnotfoundtex"].Height));

            // Exact names: TXMPLeft / TXMPRight (32×32 key icons) differ only in case.
            Assert.True(data.Globals.TryFind("TXMPleft", out int left));
            Assert.Equal(0x1400, (int)Txmp.Read(new InstanceRef(data.Globals, left)).Flags);
            Assert.True(data.Globals.TryFind("TXMPleftRing", out int ring));
            Assert.Equal(0x1001, (int)Txmp.Read(new InstanceRef(data.Globals, ring)).Flags);

            // Ring art probes: the yellow compass ring all round; ammo marks upper left, cells lower left, nothing at 3 o'clock.
            var leftRing = ui.Art["TXMPleftRing"];
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                var (r, g, b, a) = Polar(leftRing, 48, degrees);
                Assert.True(a > 200 && r > 200 && g > 200 && b < 80, $"yellow at r 48, {degrees}°: {r},{g},{b},{a}");
            }
            Assert.True(Polar(leftRing, 57, -130) is { R: > 200, G: < 80, A: > 200 }, "red ammo mark");
            Assert.True(Polar(leftRing, 57, 140) is { G: > 200, R: < 150, A: > 200 }, "green cell mark");
            Assert.True(Polar(leftRing, 57, 0).A < 40, "clear at 3 o'clock");
            var rightRing = ui.Art["TXMPrightRing"];
            for (int degrees = -180; degrees < 180; degrees++)
            {
                bool gap = degrees is >= -182 and <= -169 || degrees >= 178;
                if (gap) continue;
                Assert.True(Polar(rightRing, 44, degrees).A > 128, $"health ring opaque at {degrees}°");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_tahoma_family_has_fifteen_fonts_with_the_documented_metrics()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var font = Load(data).Font;
            Assert.Equal(("Tahoma", "TSFLRoman", 15), (font.Name, font.Language, font.Fonts.Count));
            Assert.Equal(new[] { 7, 9, 10, 12, 14 }, font.Fonts.Select(f => f.Size).Distinct().OrderBy(s => s));

            var bold7 = font.Find(7, OniFontStyle.Bold)!;
            Assert.Equal((9, 2, 2, 2, 13), (bold7.Ascent, bold7.Descent, bold7.LeadingHeight, bold7.LeadingWidth, bold7.LineHeight));
            Assert.Equal(224, bold7.Glyphs.Count);
            Assert.Equal((0x20, 0xFF), (bold7.Glyphs.Keys.Min(), bold7.Glyphs.Keys.Max()));
            var a = bold7.Glyphs['A'];
            Assert.Equal((8, 8, 11, 0, 9), (a.Advance, a.Width, a.Height, a.OriginX, a.OriginY));
            Assert.Equal(3, bold7.Glyphs[' '].Advance);
            Assert.Contains(a.Alpha, v => v == 255);   // ink (stored as 0x00)
            Assert.Contains(a.Alpha, v => v == 0);     // clear (stored as 0xFF)
            Assert.All(bold7.Glyphs[' '].Alpha, v => Assert.Equal(0, v));

            var bold14 = font.Find(14, OniFontStyle.Bold)!;
            Assert.Equal((96, 0x7F), (bold14.Glyphs.Count, bold14.Glyphs.Keys.Max()));
            Assert.Equal((17, 17, 23), (bold14.Glyphs['M'].Advance, bold14.Glyphs['M'].Width, bold14.Glyphs['M'].Height));
            Assert.Equal(10, font.Find(12, OniFontStyle.Plain)!.Glyphs['A'].Advance);
            var italic7 = font.Find(7, OniFontStyle.Italic)!;
            Assert.Equal((192, 0xF8), (italic7.Glyphs.Count, italic7.Glyphs.Keys.Max()));

            // Cyrillic: 'Ж' is 0xC6 in Windows-1251 and has ink.
            Assert.Contains(bold7.Glyphs[0xC6].Alpha, v => v == 255);
            Assert.Same(bold14, font.Nearest(15, OniFontStyle.Bold));
            Assert.Equal(12, font.Nearest(13, OniFontStyle.Bold)!.Size);   // a tie takes the smaller
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_text_console_and_pause_screen_dialogs_have_their_layouts()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ui = Load(data);
            var console = ui.Dialog(Wmdd.TextConsole)!;
            Assert.Equal((71, new DialogRect(0, 0, 460, 410), 4), (console.Id, console.Rect, console.Items.Count));
            var text = console.Item(110)!;
            Assert.Equal(((int)DialogItemType.Text, new DialogRect(20, 30, 420, 315)), (text.Type, text.Rect));
            Assert.Equal(new FontInfo("TSFFTahoma", 1, 0xFFFF7F00, 7, FontInfoFields.Family | FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size),
                text.Font);
            Assert.Equal(new DialogRect(310, 355, 130, 40), console.Item(102)!.Rect);   // Next
            Assert.Equal(new DialogRect(310, 355, 130, 40), console.Item(2)!.Rect);     // Close
            Assert.Equal(10, console.Item(2)!.Font.Size);
            Assert.Equal("Закрыть", console.Item(2)!.TitleText(TextEncodings.Windows1251));
            Assert.Equal(new DialogRect(0, 0, 460, 410), console.Named("outline")!.Rect);

            var pause = ui.Dialog(Wmdd.PauseScreen)!;
            Assert.Equal((70, 14), (pause.Id, pause.Items.Count));
            Assert.Equal(new DialogRect(175, 30, 310, 260), pause.Named("main_area")!.Rect);
            Assert.Equal(new DialogRect(175, 335, 310, 60), pause.Named("sub_area")!.Rect);
            Assert.Equal(new DialogRect(165, 10, 330, 300), pause.Named("main_area_outline")!.Rect);
            Assert.Equal(new DialogRect(165, 315, 330, 100), pause.Named("sub_area_outline")!.Rect);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_help_labels_skin_and_health_ramp_match_the_data()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ui = Load(data);
            var help = ui.Help;
            Assert.Equal(("TXMPleft_help", "TXMPright_help", (55, 0), (-43, 0), 6, 13),
                (help.LeftPicture, help.RightPicture, help.LeftOffset, help.RightOffset, help.LeftCount, help.Labels.Count));
            Assert.Equal((77, 8), (help.Labels[0].X, help.Labels[0].Y));
            Assert.Equal((31, 120), (help.Labels[12].X, help.Labels[12].Y));
            Assert.Equal(HudHelpLabel.Wrapper, help.Labels[0].Text[0]);
            Assert.Equal("БАЛЛИСТИЧЕСКИЙ БОЕПРИПАС", help.Labels[0].TextOf(TextEncodings.Windows1251));

            var outline = ui.Part(Pspc.Outline)!;
            Assert.Equal("TXMPnavi", outline.Texture);
            Assert.Equal(new PartCell(1, 1, 46, 52), outline.Cell(0, 0));
            Assert.Equal(new PartCell(47, 53, 89, 93), outline.Cell(2, 2));
            Assert.Equal(new NineSlice(1, 1, 89, 93, 45, 51, 43, 41), outline.Slice());
            Assert.Equal(new NineSlice(1, 33, 127, 31, 54, 16, 72, 14), ui.Part(Pspc.ButtonOn)!.Slice());
            Assert.Equal("TXMPbuttons", ui.Part(Pspc.ButtonOff)!.Texture);

            var health = ui.Health;
            Assert.Equal((2f, 0.25f, 1f), (health.BoostedHealth, health.HypoAmount, health.HypoBoost));
            Assert.Equal(new[] { 0f, 0.66f, 0.98f, 1f }, health.Ramp.Select(p => MathF.Round(p.Fraction, 4)));
            Assert.Equal(new uint[] { 0xFFFF0000, 0xFFFFFF00, 0xFF13A12B, 0xFF00FF00 }, health.Ramp.Select(p => p.Argb));
            Assert.Equal(HealthSettings.Default.Ramp, health.Ramp);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Text_pages_carry_their_font_fields()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var text = GameTextLoader.Load(data, 1, options: Strict);
            var page = text.Console("level_1a")!.Pages[0];
            Assert.Equal("level_1_part", page.Picture);
            var heading = page.Text[0];
            Assert.Equal((14, 7, 1, 0xFFFF7F00u), (heading.Flags, heading.Size, heading.Style, heading.Colour));
            Assert.Equal(FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size, heading.Font.Fields);
            Assert.Equal(0, page.Text[1].Flags);   // body text inherits everything
            Assert.NotNull(page.Font);
        }
    }

    private static (int R, int G, int B, int A) Polar(Texture texture, float radius, float degrees)
    {
        float t = degrees * MathF.PI / 180;
        int x = (int)MathF.Floor(texture.Width / 2f + radius * MathF.Cos(t)), y = (int)MathF.Floor(texture.Height / 2f + radius * MathF.Sin(t));
        int i = (y * texture.Width + x) * 4;
        return (texture.Rgba[i], texture.Rgba[i + 1], texture.Rgba[i + 2], texture.Rgba[i + 3]);
    }
}
