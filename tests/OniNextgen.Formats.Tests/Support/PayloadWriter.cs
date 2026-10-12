using System.Text;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Builds an instance payload. Offsets passed to <see cref="At"/> are instance offsets, which count the
/// 8-byte instance header written by <see cref="DatFileBuilder"/>; payload position = offset - 8.
/// </summary>
public sealed class PayloadWriter
{
    private readonly List<byte> _bytes = new();

    public PayloadWriter At(int instanceOffset)
    {
        int target = instanceOffset - 8;
        if (target < _bytes.Count) throw new InvalidOperationException($"cannot move back to 0x{instanceOffset:X}");
        while (_bytes.Count < target) _bytes.Add(0);
        return this;
    }

    public PayloadWriter Int32(int value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter UInt32(uint value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter UInt16(ushort value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Int16(short value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Byte(byte value) => Append(new[] { value });
    public PayloadWriter Single(float value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Vector2(float x, float y) => Single(x).Single(y);
    public PayloadWriter Vector3(float x, float y, float z) => Single(x).Single(y).Single(z);

    public PayloadWriter FixedString(string text, int length)
    {
        var bytes = new byte[length];
        Encoding.Latin1.GetBytes(text).CopyTo(bytes, 0);
        return Append(bytes);
    }

    public byte[] ToArray() => _bytes.ToArray();

    private PayloadWriter Append(byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }
}
