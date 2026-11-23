using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Game;

/// <summary>
/// A character's motion blur (R-MotionBlur, <see cref="MotionBlurTrail"/>): copies of the masked bones' meshes left in the
/// world, each with its own opacity. At most <see cref="MaxCopies"/> a character; the nodes are reused, and a character
/// that never plays a blurred animation has none.
/// </summary>
public sealed class MotionBlurView
{
    /// <summary>The data's largest trail: 15 bones with five spaced copies, or six smeared.</summary>
    public const int MaxCopies = 96;

    private readonly Fighter _fighter;
    private readonly BuiltCharacter _built;
    private readonly Node _parent;
    private readonly List<Copy> _copies = new();
    private MoveAnimation? _lastAnimation;
    private int _lastFrame = -1;
    private int _next;

    public MotionBlurView(Fighter fighter, BuiltCharacter built, Node parent)
    {
        _fighter = fighter;
        _built = built;
        _parent = parent;
    }

    /// <summary>After a tick's pose has been applied: the copies its animation frame leaves.</summary>
    public void AfterPose()
    {
        var c = _fighter.Controller;
        var animation = c.Animation;
        int frame = c.Frame;
        if (animation == _lastAnimation && frame == _lastFrame) return;
        // A slow frame may have stepped several animation frames: every copy they owe is left at the pose of now.
        int from = animation == _lastAnimation && frame > _lastFrame ? _lastFrame + 1 : frame;
        (_lastAnimation, _lastFrame) = (animation, frame);
        if (animation.Source?.Gameplay.MotionBlur is not { Length: > 0 } records) return;
        foreach (ref readonly var record in records.AsSpan())
            for (int f = from; f <= frame; f++)
            {
                if (!MotionBlurTrail.Due(record, f)) continue;
                for (int bone = 0; bone < _built.Parts.Length; bone++)
                    if (((uint)record.Bones & (1u << bone)) != 0) Leave(bone, record);
            }
    }

    /// <summary>Ages the copies by <paramref name="ticks"/>; a finished copy hides until it is reused.</summary>
    public void Render(float ticks)
    {
        foreach (var copy in _copies)
        {
            if (!copy.Instance.Visible) continue;
            copy.Age += ticks;
            float opacity = MotionBlurTrail.Opacity(copy.Record, copy.Age);
            copy.Instance.Visible = opacity > 0;
            copy.Instance.Transparency = 1 - opacity;
        }
    }

    public void Free()
    {
        foreach (var copy in _copies) copy.Instance.QueueFree();
        _copies.Clear();
    }

    private void Leave(int bone, in TramMotionBlur record)
    {
        Copy copy;
        if (_copies.Count < MaxCopies)
        {
            copy = new Copy(new MeshInstance3D { Name = GodotNames.Of("Blur"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _parent.AddChild(copy.Instance);
            _copies.Add(copy);
        }
        else
        {
            copy = _copies[_next];
            _next = (_next + 1) % MaxCopies;
        }
        var part = _built.Instances[bone];
        copy.Instance.Mesh = part.Mesh;
        copy.Instance.MaterialOverride = part.MaterialOverride;
        copy.Instance.GlobalTransform = part.GlobalTransform;
        copy.Instance.Transparency = 1 - MotionBlurTrail.Opacity(record, 0);
        copy.Instance.Visible = true;
        copy.Record = record;
        copy.Age = 0;
    }

    private sealed class Copy(MeshInstance3D instance)
    {
        public MeshInstance3D Instance { get; } = instance;
        public TramMotionBlur Record;
        public float Age;
    }
}
