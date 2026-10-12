using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class PlayerLoaderTests
{
    [Fact]
    public void Loads_the_player_start_with_its_class_and_moves()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0, CharacterFlags.NotInitiallyPresent),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer)));
        using var data = GameData.Open(dir.Path);

        var player = PlayerLoader.Load(data, 1)!;

        Assert.Equal("konoko_generic", player.Character.ClassName);
        Assert.Equal(new Vector3(10, 2, -3), player.Placement.Position);
        Assert.Equal(MathF.PI / 2, player.Facing, 5);
        Assert.Equal(new[] { "KONOKOidle1", "KONOKOrun" }, player.Moves.Animations.Select(a => a.ShortName));   // the overlay is left out
        Assert.Equal(new AirPhysics(0, 0, 0, 0, 0, 0, 0), player.Air);   // the synthetic class has a zero air block
        var controller = player.CreateController();
        Assert.Equal(player.Placement.Position, controller.Position);
        Assert.Equal("KONOKOidle1", controller.Animation.ShortName);
        Assert.Equal(1f, player.Settings.BodyScale, 5);
    }

    [Fact]
    public void A_level_without_a_player_start_has_no_player()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        Assert.Null(PlayerLoader.Load(data, 1));
    }
}
