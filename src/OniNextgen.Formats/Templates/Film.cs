using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Game buttons of a film record, bit n = game button n (docs/formats/cutscenes.md §1.1; OniSplit's names).</summary>
[Flags]
public enum FilmButtons : ulong
{
    None = 0,
    Escape = 1UL << 0, Console = 1UL << 1, Pause = 1UL << 2, Cutscene1 = 1UL << 3, Cutscene2 = 1UL << 4,
    F4 = 1UL << 5, F5 = 1UL << 6, F6 = 1UL << 7, F7 = 1UL << 8, F8 = 1UL << 9,
    StartRecord = 1UL << 10, StopRecord = 1UL << 11, PlayRecord = 1UL << 12, F12 = 1UL << 13,
    LookMode = 1UL << 15, Screenshot = 1UL << 16,
    Forward = 1UL << 21, Backward = 1UL << 22, TurnLeft = 1UL << 23, TurnRight = 1UL << 24, StepLeft = 1UL << 25,
    StepRight = 1UL << 26, Jump = 1UL << 27, Crouch = 1UL << 28, Punch = 1UL << 29, Kick = 1UL << 30, Block = 1UL << 31,
    Walk = 1UL << 32, Action = 1UL << 33, Hypo = 1UL << 34, Reload = 1UL << 35, Swap = 1UL << 36, Drop = 1UL << 37,
    Fire1 = 1UL << 38, Fire2 = 1UL << 39, Fire3 = 1UL << 40,
}

/// <summary>
/// One sparse film record (R-FILM-FMT): the mouse deltas (turn up/down, turn left/right; they apply on this record's
/// tick only), the buttons held from this tick on, and the tick.
/// </summary>
public readonly record struct FilmKey(float TurnUpDown, float TurnLeftRight, FilmButtons Keys, int Frame);

/// <summary>
/// A FILM: recorded input with a start pose (feet position, facings, aim) and a length in ticks. <see cref="Special1"/>
/// and <see cref="Special2"/> are the instance names of the TRAMs the Cutscene1/2 buttons play (null = no link).
/// </summary>
public sealed record FilmRecord(string Name, Vector3 Position, float Facing, float DesiredFacing, float AimLeftRight,
    float AimUpDown, int FrameCount, string? Special1, string? Special2, IReadOnlyList<FilmKey> Keys);

public static class Film
{
    public static readonly Tag Id = Tag.Parse("FILM");

    /// <summary>The instance name prefix scripts leave out (<c>playback 0 KonokoSet</c> → <c>FILMKonokoSet</c>).</summary>
    public const string Prefix = "FILM";

    public static FilmRecord Read(InstanceRef instance, LevelFiles files)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x3C, 0x40, 24);
        var keys = new FilmKey[count];
        for (int i = 0; i < count; i++)
        {
            int at = 0x40 + i * 24;
            keys[i] = new FilmKey(r.ReadSingle(at), r.ReadSingle(at + 4),
                (FilmButtons)((ulong)r.ReadUInt32(at + 8) | (ulong)r.ReadUInt32(at + 12) << 32), r.ReadInt32(at + 16));
        }
        string name = instance.Descriptor.Name ?? "";
        return new FilmRecord(name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name,
            r.ReadVector3(0x08), r.ReadSingle(0x14), r.ReadSingle(0x18), r.ReadSingle(0x1C), r.ReadSingle(0x20),
            r.ReadInt32(0x24), files.LinkedDescriptor(instance, r.ReadInt32(0x28))?.Name,
            files.LinkedDescriptor(instance, r.ReadInt32(0x2C))?.Name, keys);
    }
}
