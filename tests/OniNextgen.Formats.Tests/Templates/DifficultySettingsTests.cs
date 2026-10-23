using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class DifficultySettingsTests
{
    [Fact]
    public void Reads_the_three_columns()
    {
        var easy = new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f);
        var hard = new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1);
        var b = new DatFileBuilder();
        b.Add("ONGS", GameSettingsSounds.InstanceName, AiPayloads.GameSettings(easy, DifficultyFactors.Normal, hard));

        var read = DifficultySettings.Read(InstanceFile.Parse("level0_Final.dat", b.Build()));

        Assert.Equal(easy, read[Difficulty.Easy]);
        Assert.Equal(DifficultyFactors.Normal, read[Difficulty.Normal]);
        Assert.Equal(hard, read[Difficulty.Hard]);
        Assert.Equal(new DifficultyFactors(1, 1, 1, 1, 1, 1), DifficultyFactors.Normal);
    }

    [Fact]
    public void A_level0_without_game_settings_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => DifficultySettings.Read(InstanceFile.Parse("level0_Final.dat", new DatFileBuilder().Build())));

        Assert.Contains("ONGSgame_settings is missing", ex.Message);
    }
}
