using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The text commands of levels 1 and 2 against their data, both sets (sound.md §5, §11; R-Message, R-TextConsole, R-Objective).</summary>
public class TextCommandRealDataTests(ITestOutputHelper output)
{
    /// <summary>Level <paramref name="number"/>'s world on a flat floor, not started (no script has run).</summary>
    private static IEnumerable<(string Set, LevelWorld World)> Worlds(int number)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            yield return (set, new LevelWorld(level, collision, collision, new LevelWorldOptions()));
        }
    }

    /// <summary>The distinct literal first arguments of the scripts' calls to <paramref name="command"/>, in order.</summary>
    private static List<string> Names(LevelWorld world, string command) =>
        world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name == command && c.Args.Count > 0)
            .Select(c => c.Args[0] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" })
            .Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_message_text_console_and_objective_of_level_1_exists()
    {
        foreach (var (set, world) in Worlds(1))
        {
            var messages = Names(world, "message");
            Assert.Equal(95, messages.Count);
            Assert.All(messages, m => Assert.True(world.Text.ShowMessage(m, 10), m));
            var shown = world.Text.Messages[^1];
            Assert.True(shown.Text.Any(ch => ch is >= 'А' and <= 'я'), "Cyrillic text");

            var consoles = Names(world, "text_console");
            Assert.Equal(13, consoles.Count);
            Assert.Equal(Enumerable.Range(0, 13).Select(i => $"level_1{(char)('a' + i)}").Order(StringComparer.Ordinal),
                consoles.Order(StringComparer.Ordinal));
            foreach (var name in consoles)
            {
                world.Scripts.Execute($"text_console {name}");
                Assert.Equal((ModalKind.TextConsole, name), (world.Modal!.Kind, world.Modal.Name));
                Assert.NotEmpty(world.Modal.Console!.Pages);
                world.DismissModal();
            }
            Assert.Equal(new[] { "training_splash_screen", "warehouse_splash_screen" }, Names(world, "splash_screen").Order(StringComparer.Ordinal));

            Assert.Equal(4, world.Text.Pages!.Pages.Count);
            Assert.Equal(new[] { 1, 2, 3, 4 }, Names(world, "objective_set").Select(int.Parse).Order());
            var targets = Names(world, "target_set").Select(int.Parse).ToList();
            Assert.All(targets, id => Assert.True(world.Data.Objects.Flags.ContainsKey(id), $"flag {id}"));
            Assert.Empty(world.Log.MissingObjects);
            Assert.Equal(0, world.Log.Errors);
            output.WriteLine($"{set} L1: {messages.Count} messages, {consoles.Count} consoles, target flags {string.Join(' ', targets)}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_text_console_and_objective_of_level_2_exists()
    {
        foreach (var (set, world) in Worlds(2))
        {
            Assert.Empty(Names(world, "message"));
            var consoles = Names(world, "text_console");
            Assert.Equal(new[] { "level_2a", "level_2b", "level_2c", "level_2d", "level_2e" }, consoles.Order(StringComparer.Ordinal));
            Assert.All(consoles, c => Assert.NotNull(world.Data.Text.Console(c)));
            Assert.Equal(4, world.Text.Pages!.Pages.Count);
            var targets = Names(world, "target_set").Select(int.Parse).ToList();
            Assert.All(targets, id => Assert.True(world.Data.Objects.Flags.ContainsKey(id), $"flag {id}"));
            output.WriteLine($"{set} L2: {consoles.Count} consoles, objective pages {string.Join(' ', Names(world, "objective_set"))}, target flags {string.Join(' ', targets)}");
        }
    }
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Splash_screens_portraits_and_pictures_are_found_by_name()
    {
        foreach (int number in new[] { 1, 2 })
            foreach (var (set, world) in Worlds(number))
            {
                var data = world.Data;
                var names = LevelDataLoader.PresentationTextures(data.Scripts, data.Text).ToList();
                var named = names.Where(n => !n.StartsWith("PSpc", StringComparison.Ordinal) && !IsPicture(data, n)).ToList();
                var pictures = data.Text.Consoles.SelectMany(c => c.Pages).Concat(data.Text.Objectives?.Pages ?? Array.Empty<Formats.Templates.TextPage>())
                    .Select(p => p.Picture).OfType<string>().Distinct().ToList();
                output.WriteLine($"{set} L{number}: {named.Count} splash/portrait textures ({string.Join(" ", named)}), pictures {string.Join(" ", pictures)}");
                Assert.All(named, n => Assert.True(data.NamedTextures.ContainsKey(n), n));
                Assert.All(pictures, p => Assert.True(data.NamedTextures.ContainsKey("TXMP" + p) || data.NamedTextures.ContainsKey("PSpc" + p), p));
                Assert.Contains(names, n => n.StartsWith("TXMP", StringComparison.Ordinal));
                if (number == 1)   // level 2 shows no splash screen
                {
                    Assert.Equal(2, named.Count(n => n.StartsWith("TXMB", StringComparison.Ordinal)));
                    var splash = data.NamedTextures["TXMBtraining_splash_screen"];
                    Assert.Equal((640, 480), (splash.Width, splash.Height));
                }
            }
    }

    private static bool IsPicture(LevelData data, string name) =>
        data.Text.Consoles.SelectMany(c => c.Pages).Concat(data.Text.Objectives?.Pages ?? Array.Empty<Formats.Templates.TextPage>())
            .Any(p => p.Picture is { } picture && name.Equals("TXMP" + picture, StringComparison.OrdinalIgnoreCase));
}
