using System.Numerics;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>The oracle itself: it must find what it is there to find (spec §8.1).</summary>
public class DeepCompareTests
{
    private sealed class Inner { public int Value; public float Real; public Inner? Next; }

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
}
