using System;

namespace OniNextgen.Game;

/// <summary>
/// The Characters mode's play head, in frames (60 per second). When looping, <see cref="Frame"/> keeps growing so root
/// motion accumulates over loops; <see cref="DisplayFrame"/> is the frame within the animation. Pure C# for the tests.
/// </summary>
public sealed class Playback
{
    public const int FramesPerSecond = 60;
    public const float MinSpeed = 0.1f;
    public const float MaxSpeed = 2f;

    private float _speed = 1f;

    public double Frame { get; private set; }
    public int FrameCount { get; private set; }
    public bool Playing { get; set; } = true;
    public bool Loop { get; set; } = true;

    public float Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, MinSpeed, MaxSpeed);
    }

    /// <summary>The frame within the animation, 0..FrameCount − 1.</summary>
    public int DisplayFrame => FrameCount == 0 ? 0 : (int)(((long)Math.Floor(Frame) % FrameCount + FrameCount) % FrameCount);

    /// <summary>Starts a new animation at <paramref name="frame"/>.</summary>
    public void Reset(int frameCount, int frame = 0)
    {
        FrameCount = frameCount;
        Frame = Loop ? frame : Math.Clamp(frame, 0, Math.Max(0, frameCount - 1));
    }

    public void Advance(double seconds)
    {
        if (!Playing || FrameCount == 0) return;
        Frame += seconds * FramesPerSecond * Speed;
        if (!Loop && Frame >= FrameCount - 1)
        {
            Frame = FrameCount - 1;
            Playing = false;
        }
    }

    /// <summary>Pauses and moves to the next (or previous) whole frame.</summary>
    public void Step(int frames)
    {
        Playing = false;
        Frame = Math.Floor(Frame + 1e-6) + frames;
        if (!Loop) Frame = Math.Clamp(Frame, 0, Math.Max(0, FrameCount - 1));
    }
}
