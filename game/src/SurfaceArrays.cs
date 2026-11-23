using System;
using System.Reflection;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// One <see cref="ArrayMesh"/> surface's arrays, built and handed to Godot with nothing left for .NET's finalizer thread
/// (see <see cref="GodotPin"/>). Two hidden leaks of the plain <c>arrays[i] = positions; mesh.AddSurfaceFromArrays(type,
/// arrays)</c> are closed here: each packed array put in makes a <see cref="Variant"/> that owns a native copy and has a
/// finalizer of its own (disposed here at once, pinned), and the call without blend shapes and LODs makes a new empty
/// <c>Array</c> and <c>Dictionary</c> per call in Godot's glue (shared empty ones are passed instead). Decals, corpses and
/// characters are built while the game runs, so these reached the finalizer by the thousand a minute, and a finalizer's
/// native call through an unpinned pointer is what crashed the headless checks with "Bus error: 10" (SIGBUS in .NET's
/// finalizer thread, 2026-11-23's crash reports).
/// </summary>
public sealed class SurfaceArrays : IDisposable
{
    private static readonly Godot.Collections.Array<Godot.Collections.Array> NoBlendShapes = new();
    private static readonly Godot.Collections.Dictionary NoLods = new();

    // The Variant's private finalizable owner of its native value; pinned while it is disposed (null: disposed unpinned).
    private static readonly FieldInfo? Disposer = typeof(Variant).GetField("_disposer", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly Godot.Collections.Array _arrays = new();

    public SurfaceArrays() => _arrays.Resize((int)Mesh.ArrayType.Max);

    /// <summary>Puts <paramref name="value"/> (a packed array, converted at the call) in as <paramref name="type"/>.</summary>
    public SurfaceArrays Set(Mesh.ArrayType type, Variant value)
    {
        try { _arrays[(int)type] = value; }
        finally { Release(value); }
        return this;
    }

    /// <summary>Adds the surface to <paramref name="mesh"/>.</summary>
    public void AddTo(ArrayMesh mesh, Mesh.PrimitiveType primitive) =>
        mesh.AddSurfaceFromArrays(primitive, _arrays, NoBlendShapes, NoLods);

    public void Dispose() => GodotPin.Scope(_arrays).Dispose();

    /// <summary>Disposes a Variant made on our side at once, its owner pinned.</summary>
    public static void Release(Variant value) => GodotPin.DisposePinned(Disposer?.GetValue(value), value);
}
