using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §6.1, the bytes behind the version (final review I2): <see cref="StateFormatTests"/> pins the field list, but a change to
/// what is written (two writes swapped, a codec's encoding, the systems' order) keeps the fields and the version while older files
/// would be read with the new layout. This pins the bytes of a capture of one synthetic world, so any such change without a raised
/// <see cref="Snapshot.FormatVersion"/> fails here, and system sections name their system, so a reorder refuses cleanly.
/// </summary>
public class StateGoldenTests
{
    /// <summary>When this fails: what a capture writes changed. Raise Snapshot.FormatVersion, then set this to the value the test prints.</summary>
    private const string Expected = "6:c84ea686a068a728";

    /// <summary>A melee fight 240 ticks in: fighters, a brain mid-technique, tokens, particles, scripts and every system's state.</summary>
    private static LevelWorld Fight()
    {
        var (world, _, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        for (int i = 0; i < 240; i++) world.Step();
        return world;
    }

    [Fact]
    public void Format_version_moves_with_the_bytes_of_a_capture()
    {
        var snapshot = Fight().Capture("golden");
        ulong h = 14695981039346656037;
        void Add(byte b) => h = (h ^ b) * 1099511628211;
        foreach (var (tag, bytes) in snapshot.Sections)
        {
            foreach (char c in tag) Add((byte)c);
            foreach (byte b in BitConverter.GetBytes(bytes.Length)) Add(b);
            foreach (byte b in bytes) Add(b);
        }
        string actual = $"{Snapshot.FormatVersion}:{h:x16}";
        Assert.True(actual == Expected, $"what a capture writes changed (an order, an encoding, the systems' order). Raise Snapshot.FormatVersion, then set StateGoldenTests.Expected to the new value (this version's is {actual}). Older saves then restart from their carry record (spec §6.1).");
    }

    [Fact]
    public void A_capture_of_the_same_world_is_the_same_bytes()
    {
        Assert.Equal(Fight().Capture("golden").ToBytes(), Fight().Capture("golden").ToBytes());
    }

    [Fact]
    public void System_sections_swapped_refuse_by_name()
    {
        // As if the game's systems were reordered between two builds: the section bound by place now holds another system.
        var world = Fight();
        var snapshot = world.Capture("golden");
        var sections = snapshot.Sections.ToList();
        int a = sections.FindIndex(s => s.Tag == "S000"), b = sections.FindIndex(s => s.Tag == "S001");
        (sections[a], sections[b]) = ((sections[a].Tag, sections[b].Bytes), (sections[b].Tag, sections[a].Bytes));
        var swapped = new Snapshot { GameVersion = snapshot.GameVersion, Level = snapshot.Level, Edition = snapshot.Edition, Tick = snapshot.Tick, Sections = sections };
        var twin = LevelWorlds.World(world.Data, world.Options, BoxCollisionWorld.Flat());
        var error = Assert.Throws<SnapshotException>(() => twin.Restore(Snapshot.Parse(swapped.ToBytes())));
        Assert.Contains("holds the system", error.Message);
    }
}
