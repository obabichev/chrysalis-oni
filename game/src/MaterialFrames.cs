using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Animated textures on whole materials (textures.md, Animation): the level's quads and scenery, where every user of a
/// material shows one frame, so a frame change is one texture swap on that material and nothing per triangle. Only a few
/// materials in the levels that have any: no per-frame cost for the others.
/// </summary>
public sealed class MaterialFrames
{
    private readonly List<Entry> _entries = new();

    /// <summary>Makes <paramref name="material"/> run through <paramref name="source"/>'s frames; a texture that does not animate adds nothing.</summary>
    public void Add(StandardMaterial3D material, OniTexture source, Func<OniTexture, Texture2D> upload)
    {
        if (source.Animation is not { IsStill: false } animation) return;
        var frames = new Texture2D[animation.FrameCount];
        for (int i = 0; i < frames.Length; i++) frames[i] = upload(source.Frame(i));
        // One material, so "random start" gives it one start: fixed per texture, it stops two textures playing in unison.
        _entries.Add(new Entry(material, frames, animation, (uint)StringComparer.Ordinal.GetHashCode(source.Name ?? "") >> 8));
    }

    /// <summary>Shows the frames of <paramref name="clock"/> (game ticks). A material a debug view has stripped (F3) stays stripped.</summary>
    public void Apply(long clock)
    {
        foreach (var e in _entries)
        {
            int frame = e.Animation.Frame(clock, e.Seed);
            if (frame == e.Shown) continue;
            e.Shown = frame;
            if (e.Material.AlbedoTexture is not null) e.Material.AlbedoTexture = e.Frames[frame];
        }
    }

    private sealed class Entry(StandardMaterial3D material, Texture2D[] frames, TextureAnimation animation, uint seed)
    {
        public StandardMaterial3D Material { get; } = material;
        public Texture2D[] Frames { get; } = frames;
        public TextureAnimation Animation { get; } = animation;
        public uint Seed { get; } = seed;
        public int Shown { get; set; }
    }
}
