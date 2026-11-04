using System;
using System.Runtime.CompilerServices;
using OniNextgen.Game;
using Xunit;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>
/// Godot's glue gives native code a raw pointer into a container during its Dispose; a collection that moves the object
/// then makes native code write to the wrong place. These stand in for that call: Dispose collects, as another thread's
/// allocation could, and reports whether the object moved.
/// </summary>
public class GodotPinTests
{
    private sealed class Probe : IDisposable
    {
        public int Disposed;
        public bool Moved;

        public void Dispose()
        {
            Disposed++;
            nint before = Address(this);
            for (int i = 0; i < 4; i++)
            {
                Churn();
                GC.Collect(0, GCCollectionMode.Forced, blocking: true, compacting: true);
            }
            Moved = Address(this) != before;
        }
    }

    private static unsafe nint Address(object o) => *(nint*)Unsafe.AsPointer(ref o);

    private static readonly object?[] Kept = new object?[64];

    private static void Churn()
    {
        for (int i = 0; i < 2000; i++) Kept[i % Kept.Length] = new byte[64];
    }

    // Garbage before the object, so that compaction has something to close up.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Probe Young()
    {
        Churn();
        var probe = new Probe();
        Churn();
        return probe;
    }

    [Fact]
    public void UnpinnedObjectMovesDuringDispose()
    {
        // The hazard itself: if this stopped holding, the next test would prove nothing.
        var probe = Young();
        probe.Dispose();
        Assert.True(probe.Moved);
    }

    [Fact]
    public void ScopeDisposesOncePinned()
    {
        var probe = Young();
        using (GodotPin.Scope(probe))
        {
            Assert.Equal(0, probe.Disposed);
        }
        Assert.Equal(1, probe.Disposed);
        Assert.False(probe.Moved);
    }
}
