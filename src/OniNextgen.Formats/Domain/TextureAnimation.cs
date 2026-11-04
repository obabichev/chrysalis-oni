using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// How an animated texture (TXMP + TXAN, textures.md, Animation) picks its frame: from a clock in game ticks and, for the
/// random flags, a number fixed per user of the texture. No state and no random draws, so drawing cannot touch the simulation.
/// </summary>
public sealed record TextureAnimation(int TicksPerFrame, int FrameCount, TextureFlags Flags)
{
    /// <summary>Every user shows frame 0 for good: nothing to choose per user or per tick.</summary>
    public bool IsStill => FrameCount <= 1
        || (Flags & (TextureFlags.AnimDontAnimate | TextureFlags.AnimRandomStart)) == TextureFlags.AnimDontAnimate;

    /// <summary>The frame at <paramref name="clock"/> ticks for the user numbered <paramref name="seed"/> (any fixed number).</summary>
    public int Frame(long clock, uint seed)
    {
        if (FrameCount <= 1) return 0;
        bool randomStart = (Flags & TextureFlags.AnimRandomStart) != 0;
        if ((Flags & TextureFlags.AnimDontAnimate) != 0) return randomStart ? (int)(seed % (uint)FrameCount) : 0;
        long step = Math.Max(clock, 0) / Math.Max(TicksPerFrame, 1);
        if ((Flags & TextureFlags.AnimRandomOrder) != 0)
        {
            // A number from (user, step) alone: the same frame however often it is asked for.
            ulong mixed = ((ulong)step + 1) * 0x9E3779B97F4A7C15ul ^ ((randomStart ? seed : 0) + 1ul) * 0xC2B2AE3D27D4EB4Ful;
            return (int)(((mixed ^ (mixed >> 29)) * 0xBF58476D1CE4E5B9ul >> 40) % (ulong)FrameCount);
        }
        // Ping-pong turns on its first and last frames without showing them twice: 0 1 2 3 2 1 0 1…
        int period = (Flags & TextureFlags.AnimPingPong) != 0 ? 2 * FrameCount - 2 : FrameCount;
        int at = (int)((step + (randomStart ? seed % (uint)period : 0)) % period);
        return at < FrameCount ? at : period - at;
    }
}
