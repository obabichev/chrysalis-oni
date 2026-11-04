namespace OniNextgen.Simulation;

/// <summary>
/// A seeded <see cref="Random"/> whose state can be saved (mid-level saves spec §4.3): a port of the subtractive generator
/// .NET uses for <c>new Random(seed)</c> (Knuth's, "Net5CompatSeedImpl"), drawing the same sequence for the same seed.
/// Every method of <see cref="Random"/> the simulation calls is overridden; the sequence test
/// (<c>SimRandomTests</c>) proves them equal to <see cref="Random"/>. Anything else throws: it would silently draw from the
/// base class's own generator, which the snapshot cannot see.
/// </summary>
public sealed class SimRandom : Random
{
    private const int Size = 56;
    private const int Mbig = int.MaxValue;
    private const int Mseed = 161803398;

    private readonly int[] _seedArray = new int[Size];
    private int _inext;
    private int _inextp;

    public SimRandom(int seed) : base(seed)
    {
        int subtraction = seed == int.MinValue ? int.MaxValue : Math.Abs(seed);
        int mj = Mseed - subtraction;
        _seedArray[Size - 1] = mj;
        int mk = 1, ii = 0;
        for (int i = 1; i < Size - 1; i++)
        {
            if ((ii += 21) >= Size - 1) ii -= Size - 1;
            _seedArray[ii] = mk;
            mk = mj - mk;
            if (mk < 0) mk += Mbig;
            mj = _seedArray[ii];
        }
        for (int k = 1; k < 5; k++)
        {
            for (int i = 1; i < Size; i++)
            {
                int n = i + 30;
                if (n >= Size - 1) n -= Size - 1;
                _seedArray[i] = unchecked(_seedArray[i] - _seedArray[1 + n]);
                if (_seedArray[i] < 0) _seedArray[i] += Mbig;
            }
        }
        _inext = 0;
        _inextp = 21;
    }

    /// <summary>The generator's position: 56 words and two indices, for the snapshot's <see cref="IStateVisitor.Rng"/>.</summary>
    internal int[] SeedArray => _seedArray;

    internal int Inext { get => _inext; set => _inext = value; }

    internal int Inextp { get => _inextp; set => _inextp = value; }

    public override int Next() => InternalSample();

    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return (int)(Sample() * maxValue);
    }

    public override int Next(int minValue, int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        long range = (long)maxValue - minValue;
        return range <= int.MaxValue
            ? (int)(Sample() * range) + minValue
            : (int)((long)(LargeRangeSample() * range) + minValue);
    }

    public override double NextDouble() => Sample();

    public override float NextSingle() => (float)Sample();

    public override long NextInt64() => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override long NextInt64(long maxValue) => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override long NextInt64(long minValue, long maxValue) => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override void NextBytes(byte[] buffer) => throw new NotSupportedException("SimRandom does not port NextBytes: the simulation never calls it");

    public override void NextBytes(Span<byte> buffer) => throw new NotSupportedException("SimRandom does not port NextBytes: the simulation never calls it");

    protected override double Sample() => InternalSample() * (1.0 / Mbig);

    private double LargeRangeSample()
    {
        int result = InternalSample();
        bool negative = InternalSample() % 2 == 0;
        if (negative) result = -result;
        double d = result;
        d += Mbig - 1;
        d /= 2u * Mbig - 1;
        return d;
    }

    private int InternalSample()
    {
        int next = _inext, nextp = _inextp;
        if (++next >= Size) next = 1;
        if (++nextp >= Size) nextp = 1;
        int value = unchecked(_seedArray[next] - _seedArray[nextp]);
        if (value == Mbig) value--;
        if (value < 0) value += Mbig;
        _seedArray[next] = value;
        _inext = next;
        _inextp = nextp;
        return value;
    }
}
