using System.Numerics;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>The oracle itself: it must find what it is there to find (spec §8.1).</summary>
[Collection(StateManifestCollection.Name)]
public class DeepCompareTests
{
    private sealed class Inner { public int Value; public float Real; public Inner? Next; }

    private sealed class Lists
    {
        public IReadOnlyList<int> Behind = Array.Empty<int>();
        public object Boxed = Array.Empty<int>();
    }

    [Fact]
    public void A_list_behind_its_interface_may_be_an_array_on_one_side_but_not_other_contents_or_an_object_field()
    {
        Assert.Empty(DeepCompare.Diff(new Lists { Behind = new[] { 1, 2 } }, new Lists { Behind = new List<int> { 1, 2 } }));
        Assert.Contains("Behind[1]: 2 != 3", DeepCompare.Diff(new Lists { Behind = new[] { 1, 2 } }, new Lists { Behind = new List<int> { 1, 3 } }));
        Assert.Contains("Boxed: Int32[] != List`1", DeepCompare.Diff(new Lists { Boxed = new[] { 1 } }, new Lists { Boxed = new List<int> { 1 } }));
    }

    private sealed class Outer
    {
        public int Number { get; set; }
        public readonly List<Inner> Items = new();
        public readonly Dictionary<int, Inner> ById = new();
        public readonly HashSet<string> Names = new();
        public Inner? A, B;
        public Vector3 At;
        public Action? Wired;
    }

    private static IReadOnlyList<string> Diff(Outer a, Outer b) => DeepCompare.Diff(a, b);

    [Fact]
    public void Equal_graphs_have_no_differences()
    {
        Outer Make()
        {
            var o = new Outer { Number = 3, At = new Vector3(1, 2, 3) };
            o.Items.Add(new Inner { Value = 1 });
            o.ById[5] = new Inner { Value = 2 };
            o.Names.Add("x");
            return o;
        }
        Assert.Empty(Diff(Make(), Make()));
    }

    [Fact]
    public void A_difference_is_reported_by_its_path_through_properties_lists_and_dictionaries()
    {
        var a = new Outer { Number = 1 };
        var b = new Outer { Number = 2 };
        a.Items.Add(new Inner { Value = 1 });
        b.Items.Add(new Inner { Value = 9 });
        a.ById[5] = new Inner { Next = new Inner { Value = 7 } };
        b.ById[5] = new Inner { Next = new Inner { Value = 8 } };
        var diffs = Diff(a, b);
        Assert.Contains("Number: 1 != 2", diffs);
        Assert.Contains("Items[0].Value: 1 != 9", diffs);
        Assert.Contains("ById[00000000005].Next.Value: 7 != 8", diffs);
    }

    [Fact]
    public void Floats_compare_by_their_bits()
    {
        Assert.Empty(Diff(new Outer { A = new Inner { Real = float.NaN } }, new Outer { A = new Inner { Real = float.NaN } }));
        Assert.NotEmpty(Diff(new Outer { A = new Inner { Real = 0f } }, new Outer { A = new Inner { Real = -0f } }));
    }

    [Fact]
    public void Lists_differ_by_order_and_sets_do_not()
    {
        var a = new Outer();
        var b = new Outer();
        a.Items.Add(new Inner { Value = 1 });
        a.Items.Add(new Inner { Value = 2 });
        b.Items.Add(new Inner { Value = 2 });
        b.Items.Add(new Inner { Value = 1 });
        Assert.NotEmpty(Diff(a, b));
        var c = new Outer();
        var d = new Outer();
        c.Names.Add("x");
        c.Names.Add("y");
        d.Names.Add("y");
        d.Names.Add("x");
        Assert.Empty(Diff(c, d));
    }

    /// <summary>Three bodies share one generator in the game: two copies that compare equal are still a different world.</summary>
    [Fact]
    public void A_shared_object_on_one_side_only_is_a_difference()
    {
        var shared = new Inner();
        var a = new Outer { A = shared, B = shared };
        var b = new Outer { A = new Inner(), B = new Inner() };
        Assert.Contains(Diff(a, b), d => d.StartsWith("B: this Inner is shared", StringComparison.Ordinal));
    }

    [Fact]
    public void Delegates_are_not_compared()
    {
        Assert.Empty(Diff(new Outer { Wired = () => { } }, new Outer { Wired = () => { } }));
    }

    [Fact]
    public void Cycles_end()
    {
        var a = new Inner { Value = 1 };
        a.Next = a;
        var b = new Inner { Value = 1 };
        b.Next = b;
        Assert.Empty(DeepCompare.Diff(a, b));
    }

    /// <summary>Mirror of the test above: the loaded side shares an object the original kept as two.</summary>
    [Fact]
    public void A_shared_object_on_the_other_side_only_is_a_difference()
    {
        var shared = new Inner();
        var a = new Outer { A = new Inner(), B = new Inner() };
        var b = new Outer { A = shared, B = shared };
        Assert.Contains(Diff(a, b), d => d.StartsWith("B: this Inner is shared", StringComparison.Ordinal));
    }

    [Fact]
    public void Sharing_the_same_way_on_both_sides_is_no_difference()
    {
        var sa = new Inner();
        var sb = new Inner();
        Assert.Empty(Diff(new Outer { A = sa, B = sa }, new Outer { A = sb, B = sb }));
    }

    private static string K(string field) => $"{nameof(DeepCompareTests)}.{nameof(Inner)}.{field}";

    [Fact]
    public void Null_against_a_thing_and_unequal_counts_and_types_are_differences()
    {
        Assert.Contains("A: null != Inner", Diff(new Outer(), new Outer { A = new Inner() }));
        Assert.Contains("A: Inner != null", Diff(new Outer { A = new Inner() }, new Outer()));

        var one = new Outer();
        one.Items.Add(new Inner());
        one.ById[1] = new Inner();
        var diffs = Diff(one, new Outer());
        Assert.Contains("Items: 1 items != 0 items", diffs);
        Assert.Contains("ById: 1 entries != 0 entries", diffs);

        Assert.Contains("Thing: Int32 != String", DeepCompare.Diff(new Boxed { Thing = 1 }, new Boxed { Thing = "x" }));
    }

    private sealed class Boxed { public object? Thing; }
    private class Base { public int BaseValue; }
    private sealed class Derived : Base { public int Own; }
    private sealed class WithArray { public int[] Numbers = new int[3]; }
    private sealed class Doubles { public double D; }
    private sealed record Level(string Name);
    private sealed class Holder { public Level? Data; public Inner? Part; }

    [Fact]
    public void Base_class_fields_arrays_and_doubles_are_compared()
    {
        Assert.Contains("BaseValue: 1 != 2", DeepCompare.Diff(new Derived { BaseValue = 1 }, new Derived { BaseValue = 2 }));
        Assert.Contains("Own: 3 != 4", DeepCompare.Diff(new Derived { Own = 3 }, new Derived { Own = 4 }));
        var a = new WithArray();
        var b = new WithArray();
        b.Numbers[1] = 3;
        Assert.Equal(new[] { "Numbers[1]: 0 != 3" }, DeepCompare.Diff(a, b));
        Assert.Empty(DeepCompare.Diff(new Doubles { D = double.NaN }, new Doubles { D = double.NaN }));
        Assert.NotEmpty(DeepCompare.Diff(new Doubles { D = 0d }, new Doubles { D = -0d }));
    }

    [Fact]
    public void The_limit_stops_the_list()
    {
        var a = new WithArray();
        var b = new WithArray();
        for (int i = 0; i < 3; i++) b.Numbers[i] = 1;
        Assert.Equal(2, DeepCompare.Diff(a, b, limit: 2).Count);
    }

    [Fact]
    public void Ignored_and_pending_fields_and_types_are_skipped()
    {
        Outer Make(int value) => new() { A = new Inner { Value = value } };
        Assert.NotEmpty(Diff(Make(1), Make(2)));
        using (new ManifestScope().Add(StateManifest.Ignored, K("Value"), "test"))
            Assert.Empty(Diff(Make(1), Make(2)));
        using (new ManifestScope().Add(StateManifest.PendingFields, K("Value"), "test"))
            Assert.Empty(Diff(Make(1), Make(2)));
        using (new ManifestScope().Add(StateManifest.PendingTypes, typeof(Inner), "test"))
            Assert.Empty(Diff(Make(1), Make(2)));
        Assert.NotEmpty(Diff(Make(1), Make(2)));   // the scopes put the lists back
    }

    [Fact]
    public void Static_types_must_be_the_same_object_or_equal()
    {
        using var scope = new ManifestScope().Add(StateManifest.Static, typeof(Level), "test");
        Assert.Empty(DeepCompare.Diff(new Holder { Data = new Level("a") }, new Holder { Data = new Level("a") }));
        Assert.Equal(new[] { "Data: a different Level" }, DeepCompare.Diff(new Holder { Data = new Level("a") }, new Holder { Data = new Level("b") }));
    }

    [Fact]
    public void Static_keys_compare_by_the_key_alone()
    {
        using var scope = new ManifestScope().Add(StateManifest.StaticKeys, typeof(Inner), o => ((Inner)o).Value);
        Assert.Empty(DeepCompare.Diff(new Holder { Part = new Inner { Value = 1, Real = 5f } }, new Holder { Part = new Inner { Value = 1, Real = 9f } }));
        Assert.Equal(new[] { "Part: 1 != 2" }, DeepCompare.Diff(new Holder { Part = new Inner { Value = 1 } }, new Holder { Part = new Inner { Value = 2 } }));
    }

    [Fact]
    public void Copied_by_value_types_need_no_matching_identity()
    {
        var shared = new Inner { Value = 4 };
        var a = new Outer { A = shared, B = shared };
        var b = new Outer { A = new Inner { Value = 4 }, B = new Inner { Value = 4 } };
        Assert.NotEmpty(Diff(a, b));
        using var scope = new ManifestScope().Add(StateManifest.CopiedByValue, typeof(Inner));
        Assert.Empty(Diff(a, b));
        Assert.Contains("B.Value: 4 != 5", Diff(a, new Outer { A = new Inner { Value = 4 }, B = new Inner { Value = 5 } }));
    }

    private sealed class Person { public int Id; public int Health; public int Secret; }
    private sealed class Crowd { public Person? Gone, Here; }

    [Fact]
    public void A_ghost_is_compared_by_its_ghost_fields_only()
    {
        Crowd Make(int secret) => new() { Gone = new Person { Id = 1, Health = 5, Secret = secret }, Here = new Person { Id = 2, Health = 6, Secret = secret } };
        var a = Make(1);
        var b = Make(2);
        using var scope = new ManifestScope().Add(StateManifest.GhostFields, typeof(Person), new[] { "Id", "Health" });
        var diffs = DeepCompare.Diff(a, b, new object[] { a.Gone! });
        Assert.Equal(new[] { "Here.Secret: 1 != 2" }, diffs);   // the living one is compared whole
        b.Gone!.Health = 7;
        Assert.Contains("Gone.Health: 5 != 7", DeepCompare.Diff(a, b, new object[] { a.Gone! }));
    }
}
