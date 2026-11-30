using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §6.1: a save names the format it was written in, and a change to what is saved must raise that number, or an older
/// file would be misread. This pins the saved field list to <see cref="Snapshot.FormatVersion"/>.
/// </summary>
[Collection(StateManifestCollection.Name)]
public class StateFormatTests
{
    /// <summary>When this fails: the state's fields changed. Raise Snapshot.FormatVersion and set this to the value the test prints.</summary>
    private const string Expected = "7:4c60031f7a7de5e7";

    [Fact]
    public void Format_version_moves_with_the_field_list()
    {
        var keys = StateGraph.Owners().SelectMany(StateGraph.FieldsOf)
            .Where(f => !StateManifest.Ignored.ContainsKey(StateGraph.Key(f)) && !typeof(Delegate).IsAssignableFrom(f.FieldType))
            .Select(f => $"{StateGraph.Key(f)}:{f.FieldType.Name}").Order(StringComparer.Ordinal);
        ulong h = 14695981039346656037;
        foreach (char c in string.Join('\n', keys)) h = (h ^ c) * 1099511628211;
        string actual = $"{Snapshot.FormatVersion}:{h:x16}";
        Assert.True(actual == Expected, $"the saved fields changed. Raise Snapshot.FormatVersion, then set StateFormatTests.Expected to the new value (this version's is {actual}). Older saves then restart from their carry record (spec §6.1).");
    }
}
