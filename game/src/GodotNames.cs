using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// Kept <see cref="StringName"/>s for node names, audio buses and shader parameters. Passing a C# string where Godot
/// wants a StringName makes a new finalizable StringName per call, and the finalizer thread then destroys it through an
/// unpinned pointer while the game allocates (see <see cref="GodotPin"/>, <see cref="SurfaceArrays"/>): with a node per
/// sound and per character part that was thousands a minute, and with the finalizer thread's native call the cause of
/// the headless checks' "Bus error: 10". Names are few (level content, classes, buses), so they are kept for good.
/// </summary>
public static class GodotNames
{
    private static readonly Dictionary<string, StringName> Kept = new();

    /// <summary>The kept StringName for <paramref name="name"/>.</summary>
    public static StringName Of(string name)
    {
        lock (Kept)
        {
            if (!Kept.TryGetValue(name, out var kept)) Kept[name] = kept = name;
            return kept;
        }
    }

    /// <summary><c>material.SetShaderParameter(name, value)</c> through the kept name; a value of ours that owns a
    /// native copy (a texture, a packed array) is disposed at once, pinned.</summary>
    public static void SetShader(ShaderMaterial material, string name, Variant value)
    {
        try { material.SetShaderParameter(Of(name), value); }
        finally { SurfaceArrays.Release(value); }
    }
}
