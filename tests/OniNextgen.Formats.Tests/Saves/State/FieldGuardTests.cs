#pragma warning disable CS0169, CS0649   // the samples exist to be looked at, not run

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §8.2. A failure prints every unsaved field and what to do about it.</summary>
public class FieldGuardTests
{
    private sealed class Pretend
    {
        public int Int(int value) => value;
    }

    private sealed class Sample
    {
        private int _saved, _lost, _notLoaded;
        private readonly List<int> _inPlace = new();
        public int Auto { get; private set; }
        public Action? Wired;
        private Dictionary<int, int> _unordered = new();

        public void VisitState(Pretend v)
        {
            _saved = v.Int(_saved);
            v.Int(_notLoaded);
            Auto = v.Int(Auto);
            v.Int(_inPlace.Count);
            Helper(v);
            _unordered = _unordered.Count > v.Int(0) ? _unordered : _unordered;
        }

        private void Helper(Pretend v) { }

        public int Lost => _lost;
    }

    private readonly record struct SampleValue(int Kept, int Dropped = 0);

    private static class SampleCodecs
    {
        public static SampleValue Codec(Pretend v, SampleValue s) => new(v.Int(s.Kept));
    }

    /// <summary>The guard's words are what a worker reads: they are pinned here and quoted in the plan.</summary>
    [Fact]
    public void A_sample_owner_gets_its_three_kinds_of_message()
    {
        var problems = FieldGuard.ProblemsOf(typeof(Sample));
        string name = $"{nameof(FieldGuardTests)}.{nameof(Sample)}";
        Assert.Contains(problems, p => p.StartsWith($"UNSAVED {name}._lost (Int32): {name}.VisitState neither reads nor writes it.", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith($"NOT LOADED {name}._notLoaded (Int32): {name}.VisitState reads it but never assigns it", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith($"UNORDERED {name}._unordered (Dictionary<Int32,Int32>):", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("._saved") || p.Contains(".Auto") || p.Contains("._inPlace") || p.Contains("Wired"));
    }

    [Fact]
    public void An_owner_without_a_VisitState_is_reported()
    {
        var problems = FieldGuard.ProblemsOf(typeof(Pretend2));
        Assert.StartsWith($"NO STATE {nameof(FieldGuardTests)}.{nameof(Pretend2)}: 1 field(s)", Assert.Single(problems));
    }

    private sealed class Pretend2
    {
        public int Field;
    }

    /// <summary>Spec §8.2: <c>new SampleValue(...)</c> writes every field through the constructor, so only a read shows the codec saved it.</summary>
    [Fact]
    public void A_value_codec_must_read_every_field()
    {
        string name = $"{nameof(FieldGuardTests)}.{nameof(SampleValue)}";
        var problems = FieldGuard.ProblemsOf(typeof(SampleValue), (typeof(SampleCodecs), nameof(SampleCodecs.Codec)));
        Assert.StartsWith($"UNSAVED {name}.Dropped (Int32): the codec {nameof(SampleCodecs)}.{nameof(SampleCodecs.Codec)} never reads it", Assert.Single(problems));
    }

    [Fact]
    public void A_manifest_line_naming_nothing_is_stale()
    {
        var problems = FieldGuard.StaleLines("Ignored", new[] { "NoSuchOwner._gone", "NoSuchOwner.Here" }, new HashSet<string> { "NoSuchOwner.Here" });
        Assert.Equal("STALE NoSuchOwner._gone: StateManifest.Ignored names a field that does not exist. Remove the line.", Assert.Single(problems));
    }

    [Fact]
    public void Every_field_of_every_state_owner_is_saved_or_listed()
    {
        var problems = FieldGuard.Problems();
        Assert.True(problems.Count == 0, FieldGuard.Report(problems));
    }
}
