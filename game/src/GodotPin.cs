using System;
using System.Runtime.CompilerServices;

namespace OniNextgen.Game;

/// <summary>
/// Disposes a Godot container (<c>Godot.Collections.Dictionary</c>, <c>Array</c>) with the managed object pinned. Godot's
/// C# glue hands native code a raw, unpinned pointer to the container's field inside the managed object
/// (<c>NativeValue.DangerousSelfRef</c>, then <c>CustomUnsafe.AsPointer</c> in the generated <c>NativeFuncs</c>), and native
/// code writes null through it. If a garbage collection moves the object during that call, the write lands on whatever now
/// occupies the old address. Pinning closes that window for a dispose on our side. A container left to .NET's finalizer has
/// no such protection, which is why nothing here may leave one behind in a loop.
/// </summary>
public static class GodotPin
{
    /// <summary><c>using var release = GodotPin.Scope(container);</c> disposes it pinned at the end of the scope.</summary>
    public static Release<T> Scope<T>(T container) where T : class, IDisposable => new(container);

    public readonly struct Release<T> : IDisposable where T : class, IDisposable
    {
        private readonly T _container;

        public Release(T container) => _container = container;

        public unsafe void Dispose()
        {
            // A pinned pointer to any field pins the whole object.
            fixed (byte* pinned = &Unsafe.As<FirstField>(_container).Value) _container.Dispose();
        }
    }

    /// <summary>Disposes <paramref name="disposable"/> with <paramref name="owner"/> (the object native code is handed a
    /// pointer into; null: nothing to pin) pinned.</summary>
    public static unsafe void DisposePinned(object? owner, IDisposable disposable)
    {
        if (owner is null)
        {
            disposable.Dispose();
            return;
        }
        fixed (byte* pinned = &Unsafe.As<FirstField>(owner).Value) disposable.Dispose();
    }

    private sealed class FirstField
    {
        public byte Value;
    }
}
