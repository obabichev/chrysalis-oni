#pragma warning disable CS0169, CS0649, CS0414, CS1717   // the samples exist to be looked at, not run

using System.Reflection;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §8.2. A failure prints every unsaved field and what to do about it.</summary>
[Collection(StateManifestCollection.Name)]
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

    // ---- following helpers and lambdas -------------------------------------------------------------------------------

    private sealed class Followed
    {
        private int _viaHelper, _viaLambda, _viaProperty, _missed;
        private int Prop { get => _viaProperty; set => _viaProperty = value; }

        public void VisitState(Pretend v)
        {
            Helper(v);
            Action act = () => _viaLambda = v.Int(_viaLambda);
            act();
            Prop = v.Int(Prop);
        }

        private void Helper(Pretend v) => _viaHelper = v.Int(_viaHelper);
    }

    [Fact]
    public void Helpers_lambdas_and_accessors_called_from_VisitState_count()
    {
        var problems = FieldGuard.ProblemsOf(typeof(Followed));
        string name = $"{nameof(FieldGuardTests)}.{nameof(Followed)}";
        Assert.StartsWith($"UNSAVED {name}._missed", Assert.Single(problems));
    }

    // ---- the manifest's lists ----------------------------------------------------------------------------------------

    private sealed class Skips
    {
        private int _ignored, _elsewhere, _pending;
        private Dictionary<int, int> _lookup = new();
        public void VisitState(Pretend v) { }
    }

    private static string Key(Type t, string field) => $"{nameof(FieldGuardTests)}.{t.Name}.{field}";

    [Fact]
    public void Ignored_SavedElsewhere_PendingFields_and_LookupOnly_lines_silence_their_field()
    {
        Assert.Equal(5, FieldGuard.ProblemsOf(typeof(Skips)).Count);   // three unsaved, and the dictionary both unsaved and unordered
        using var scope = new ManifestScope()
            .Add(StateManifest.Ignored, Key(typeof(Skips), "_ignored"), "test")
            .Add(StateManifest.SavedElsewhere, Key(typeof(Skips), "_elsewhere"), "test")
            .Add(StateManifest.PendingFields, Key(typeof(Skips), "_pending"), "test")
            .Add(StateManifest.LookupOnly, Key(typeof(Skips), "_lookup"), "test");
        var left = FieldGuard.ProblemsOf(typeof(Skips));
        Assert.StartsWith("UNSAVED FieldGuardTests.Skips._lookup", Assert.Single(left));   // LookupOnly allows the order, not forgetting it
    }

    private sealed class Host
    {
        private readonly Part _part = new();
        public void VisitState(Pretend v) => _part.X = v.Int(_part.X);
    }

    private sealed class Part { public int X; }

    [Fact]
    public void An_inlined_type_is_judged_by_its_hosts_VisitState()
    {
        Assert.StartsWith("NO STATE", Assert.Single(FieldGuard.ProblemsOf(typeof(Part))));
        using var scope = new ManifestScope().Add(StateManifest.InlinedIn, typeof(Part), typeof(Host));
        Assert.Empty(FieldGuard.ProblemsOf(typeof(Part)));
    }

    // ---- a small world: the walk ------------------------------------------------------------------------------------

    private interface IShape { }
    private enum Colour { Red }
    private sealed class Circle : IShape { public int Radius; public void VisitState(Pretend v) => Radius = v.Int(Radius); }
    private sealed class Leaf { public int Size; public void VisitState(Pretend v) => Size = v.Int(Size); }
    private sealed class Child { public Leaf[] Leaves = Array.Empty<Leaf>(); public Colour Tint; public int Id; public void VisitState(Pretend v) { Tint = (Colour)v.Int((int)Tint); Id = v.Int(Id); Leaves = Leaves; } }
    private sealed class Cache { public int Junk; }
    private sealed class Pending { public Leaf? Deep; public int Unsaved; }
    private sealed class Fixed { public int Level; }

    private sealed class SampleRoot
    {
        public Child Child = new();
        public List<IShape> Shapes = new();
        public Cache? Cache;
        public Pending? Waiting;
        public Fixed? Data;
        public Action? Wired;
        public Func<Leaf>? WiredToo;
        public int Count;
        public void VisitState(Pretend v)
        {
            Count = v.Int(Count);
            Child = Child;
            Shapes = Shapes;
            Cache = Cache;
            Waiting = Waiting;
            Data = Data;
        }
    }

    private static readonly Assembly Samples = typeof(FieldGuardTests).Assembly;

    private static IEnumerable<string> Names(IReadOnlyCollection<Type> types) => types.Select(StateGraph.TypeName).OrderBy(n => n, StringComparer.Ordinal);

    [Fact]
    public void The_walk_follows_fields_generics_arrays_and_interface_implementations()
    {
        string n = nameof(FieldGuardTests);
        using var scope = new ManifestScope()
            .Add(StateManifest.Static, typeof(Fixed), "test")
            .Add(StateManifest.Ignored, Key(typeof(SampleRoot), "Cache"), "test")
            .Add(StateManifest.PendingTypes, typeof(Pending), "test");
        var owners = Names(StateGraph.Owners(typeof(SampleRoot), Samples)).ToArray();
        // Cache is ignored, Fixed is static, Pending is waiting (and so is what hangs off it); the enum and the delegates are no owners
        Assert.Equal(new[] { $"{n}.Child", $"{n}.Circle", $"{n}.IShape", $"{n}.Leaf", $"{n}.Pending", $"{n}.SampleRoot" }, owners);
    }

    [Fact]
    public void The_guard_judges_every_owner_of_a_small_world()
    {
        using var scope = new ManifestScope().Cleared()
            .Add(StateManifest.Static, typeof(Fixed), "test")
            .Add(StateManifest.Ignored, Key(typeof(SampleRoot), "Cache"), "test")
            .Add(StateManifest.PendingTypes, typeof(Pending), "test");
        Assert.Empty(FieldGuard.Problems(typeof(SampleRoot), Samples));
    }

    [Fact]
    public void An_unlisted_type_the_walk_reaches_is_reported_and_a_pending_one_is_not()
    {
        using var scope = new ManifestScope().Cleared()
            .Add(StateManifest.Static, typeof(Fixed), "test")
            .Add(StateManifest.PendingTypes, typeof(Pending), "test");
        var problems = FieldGuard.Problems(typeof(SampleRoot), Samples);
        Assert.StartsWith("NO STATE FieldGuardTests.Cache: 1 field(s)", Assert.Single(problems));
    }

    [Fact]
    public void Stale_lines_of_every_list_are_found_in_a_real_walk()
    {
        using var scope = new ManifestScope().Cleared()
            .Add(StateManifest.Static, typeof(Fixed), "test")
            .Add(StateManifest.Ignored, Key(typeof(SampleRoot), "Cache"), "test")
            .Add(StateManifest.Ignored, Key(typeof(Leaf), "Gone"), "test")
            .Add(StateManifest.GhostFields, typeof(Leaf), new[] { "Size", "Vanished" })
            .Add(StateManifest.PendingTypes, typeof(Pending), "test");
        var problems = FieldGuard.Problems(typeof(SampleRoot), Samples);
        Assert.Contains("STALE FieldGuardTests.Leaf.Gone: StateManifest.Ignored names a field that does not exist. Remove the line.", problems);
        Assert.Contains("STALE FieldGuardTests.Leaf.Vanished: StateManifest.GhostFields names a field that does not exist. Remove the line.", problems);
        Assert.Equal(2, problems.Count);
    }

    // ---- value codecs ------------------------------------------------------------------------------------------------

    private sealed record SampleRecord(int Kept, int Dropped = 0);

    private static class RecordCodecs
    {
        /// <summary><c>with</c> clones the record, whose copy constructor reads every field: it must not count as saving them.</summary>
        public static SampleRecord WithCodec(Pretend v, SampleRecord s) => s with { Kept = v.Int(s.Kept) };

        public static SampleRecord NewCodec(Pretend v, SampleRecord s) => new(v.Int(s.Kept), v.Int(s.Dropped));
    }

    [Fact]
    public void A_codec_using_with_does_not_save_the_fields_the_clone_copies()
    {
        string name = $"{nameof(FieldGuardTests)}.{nameof(SampleRecord)}";
        var problems = FieldGuard.ProblemsOf(typeof(SampleRecord), (typeof(RecordCodecs), nameof(RecordCodecs.WithCodec)));
        Assert.StartsWith($"UNSAVED {name}.Dropped (Int32): the codec RecordCodecs.WithCodec never reads it", Assert.Single(problems));
        Assert.Empty(FieldGuard.ProblemsOf(typeof(SampleRecord), (typeof(RecordCodecs), nameof(RecordCodecs.NewCodec))));
    }
}
