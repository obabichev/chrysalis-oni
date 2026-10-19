using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Builds a synthetic TRAM: <see cref="Build"/> writes the variable parts into a <see cref="RawBlob"/> and returns the
/// .dat payload (without the 8-byte instance header) for <see cref="DatFileBuilder.Add"/>. Defaults: a 3-frame Stand
/// animation (Standing → Standing, no variant) at 60 fps with Euler keys, identity rotations, height 9, no motion and
/// no action frame (0xFFFF, as in the data).
/// </summary>
public sealed class TramWriter
{
    private readonly byte[] _header = new byte[0x1A0 - 8];
    private readonly List<(int Field, byte[] Data)> _parts = new();
    private readonly (int Frame, short X, short Y, short Z)[]?[] _euler = new (int, short, short, short)[]?[19];
    private readonly (int Frame, float X, float Y, float Z, float W)[]?[] _quaternion = new (int, float, float, float, float)[]?[19];

    public TramWriter(int frames = 3)
    {
        Frames = frames;
        U16(0x15E, 60);
        U16(0x16A, 19);
        U16(0x16C, (ushort)frames);
        U16(0x16E, (ushort)frames);
        U16(0x17C, 0xFFFF);
        Type = AnimationType.Stand;
        FromState = AnimationState.Standing;
        ToState = AnimationState.Standing;
        Heights = Enumerable.Repeat(9f, frames).ToArray();
        Velocities = new Vector2[frames];
    }

    public int Frames { get; }
    public AnimationType Type { set => U16(0x162, (ushort)value); }
    public AnimationState FromState { set => U16(0x166, (ushort)value); }
    public AnimationState ToState { set => U16(0x168, (ushort)value); }
    public AnimationVarient Varient { set => U16(0x170, (ushort)value); }
    public AnimationFlags Flags { set => U32(0x3C, (uint)value); }
    public BoneMask UsedBones { set => U32(0x48, (uint)value); }
    public BoneMask ReplacedBones { set => U32(0x4C, (uint)value); }
    public ushort ActionFrame { set => U16(0x17C, value); }

    /// <summary>Null writes a 0 heights offset (RealWorld animations).</summary>
    public float[]? Heights { get; set; }
    public Vector2[] Velocities { get; set; }

    /// <summary>The position track (x, z, toe-to-head height, floor-to-toe offset per frame, in units); null writes zeros.</summary>
    public TramPosition[]? Positions { get; set; }

    /// <summary>Euler keys of one bone as raw int16 angles (65535 = 360°). Frames must start at 0 and end at Frames − 1.</summary>
    public TramWriter EulerKeys(Bone bone, params (int Frame, short X, short Y, short Z)[] keys)
    {
        _euler[(int)bone] = keys;
        return this;
    }

    /// <summary>Quaternion keys of one bone as stored (x, y, z, w). Any quaternion key switches the TRAM to key size 16.</summary>
    public TramWriter QuaternionKeys(Bone bone, params (int Frame, float X, float Y, float Z, float W)[] keys)
    {
        _quaternion[(int)bone] = keys;
        return this;
    }

    /// <summary>A throw part: the victim's offset and turn (character frame), the range and the victim's animation type.</summary>
    public TramWriter Throw(Vector3 position, float angle, float distance, AnimationType target) =>
        Part(0x24, new PayloadWriter().Single(position.X).Single(position.Y).Single(position.Z).Single(angle)
            .Single(distance).UInt16((ushort)target).UInt16(0).ToArray());

    /// <summary>Puts <paramref name="data"/> in the .raw and stores its offset in the header field at <paramref name="field"/>.</summary>
    public TramWriter Part(int field, byte[] data)
    {
        _parts.Add((field, data));
        return this;
    }

    public TramWriter U16(int offset, ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter U32(int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter F32(int offset, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter Byte(int offset, byte value)
    {
        _header[offset - 8] = value;
        return this;
    }

    public TramWriter Text(int offset, string text)
    {
        Encoding.Latin1.GetBytes(text).CopyTo(_header, offset - 8);
        return this;
    }

    public byte[] Build(RawBlob raw)
    {
        bool quaternions = _quaternion.Any(k => k is not null);
        U16(0x160, (ushort)(quaternions ? 16 : 6));
        if (Heights is not null) U32(0x0C, raw.Add(Floats(Heights)));
        U32(0x10, raw.Add(Floats(Velocities.SelectMany(v => new[] { v.X, v.Y }).ToArray())));
        U32(0x30, raw.Add(Positions is null ? new byte[8 * Frames] : PositionTrack(Positions)));
        U32(0x34, raw.Add(Rotations(quaternions)));
        foreach (var (field, data) in _parts) U32(field, raw.Add(data));
        return (byte[])_header.Clone();
    }

    private byte[] Rotations(bool quaternions)
    {
        var tracks = new List<byte[]>();
        for (int bone = 0; bone < 19; bone++)
        {
            var w = new PayloadWriter();
            if (quaternions)
            {
                var keys = _quaternion[bone] ?? new[] { (0, 0f, 0f, 0f, 1f), (Frames - 1, 0f, 0f, 0f, 1f) };
                for (int k = 0; k < keys.Length; k++)
                {
                    if (k > 0) w.Byte((byte)(keys[k].Frame - keys[k - 1].Frame));
                    w.Single(keys[k].X).Single(keys[k].Y).Single(keys[k].Z).Single(keys[k].W);
                }
            }
            else
            {
                var keys = _euler[bone] ?? new[] { (0, (short)0, (short)0, (short)0), (Frames - 1, (short)0, (short)0, (short)0) };
                for (int k = 0; k < keys.Length; k++)
                {
                    if (k > 0) w.Byte((byte)(keys[k].Frame - keys[k - 1].Frame));
                    w.Int16(keys[k].X).Int16(keys[k].Y).Int16(keys[k].Z);
                }
            }
            tracks.Add(w.ToArray());
        }

        var table = new PayloadWriter();
        int at = 19 * 2;
        foreach (var t in tracks)
        {
            table.UInt16((ushort)at);
            at += t.Length;
        }
        return table.ToArray().Concat(tracks.SelectMany(t => t)).ToArray();
    }

    private static byte[] PositionTrack(TramPosition[] positions)
    {
        var w = new PayloadWriter();
        foreach (var p in positions)
            w.Int16((short)MathF.Round(p.X * 100)).Int16((short)MathF.Round(p.Z * 100))
                .UInt16((ushort)MathF.Round(p.Height * 100)).Int16((short)MathF.Round(p.YOffset * 100));
        return w.ToArray();
    }

    private static byte[] Floats(float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
}
