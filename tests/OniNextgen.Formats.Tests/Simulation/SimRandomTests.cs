using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Mid-level saves spec §4.3: <see cref="SimRandom"/> draws exactly what <see cref="Random"/> draws for the same seed.</summary>
public class SimRandomTests
{
    /// <summary>The seeds the simulation derives (small, negative, xor'd with salts) and the edges of the seed's handling.</summary>
    public static readonly TheoryData<int> Seeds = new()
    {
        0, 1, -1, 2, 7919, 0x5B4C, 0x5B4C ^ 17, int.MaxValue, int.MinValue, int.MinValue + 1, 161803398, -161803398, 123456789,
    };

    private const int Draws = 200_000;

    [Theory, MemberData(nameof(Seeds))]
    public void Next_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(a.Next(), b.Next());
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Next_with_a_maximum_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        int[] limits = { 0, 1, 2, 3, 7, 100, 101, 1000, 65536, int.MaxValue };
        for (int i = 0; i < Draws; i++)
        {
            int max = limits[i % limits.Length];
            Assert.Equal(a.Next(max), b.Next(max));
        }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Next_with_a_range_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        (int Min, int Max)[] ranges =
        {
            (0, 0), (0, 1), (-1, 1), (5, 6), (-100, 100), (20, 80), (0, int.MaxValue),
            (int.MinValue, int.MaxValue), (int.MinValue, 0), (-1, int.MaxValue), (int.MinValue / 2, int.MaxValue / 2 + 2),
        };
        for (int i = 0; i < Draws; i++)
        {
            var (min, max) = ranges[i % ranges.Length];
            Assert.Equal(a.Next(min, max), b.Next(min, max));
        }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void NextDouble_equals_System_Random_bit_for_bit(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(BitConverter.DoubleToInt64Bits(a.NextDouble()), BitConverter.DoubleToInt64Bits(b.NextDouble()));
    }

    [Theory, MemberData(nameof(Seeds))]
    public void NextSingle_equals_System_Random_bit_for_bit(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(BitConverter.SingleToInt32Bits(a.NextSingle()), BitConverter.SingleToInt32Bits(b.NextSingle()));
    }

    /// <summary>The way the simulation really draws: the methods interleaved on one generator.</summary>
    [Theory, MemberData(nameof(Seeds))]
    public void Interleaved_draws_equal_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++)
        {
            switch (i % 5)
            {
                case 0: Assert.Equal(a.Next(), b.Next()); break;
                case 1: Assert.Equal(a.Next(100), b.Next(100)); break;
                case 2: Assert.Equal(a.Next(-3, 40), b.Next(-3, 40)); break;
                case 3: Assert.Equal(a.NextDouble(), b.NextDouble()); break;
                default: Assert.Equal(a.NextSingle(), b.NextSingle()); break;
            }
        }
    }

    [Fact]
    public void Bad_arguments_throw_as_System_Random_does()
    {
        var r = new SimRandom(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Next(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Next(2, 1));
    }

    [Fact]
    public void Methods_the_simulation_never_calls_refuse_rather_than_draw_from_a_hidden_generator()
    {
        var r = new SimRandom(1);
        Assert.Throws<NotSupportedException>(() => r.NextInt64());
        Assert.Throws<NotSupportedException>(() => r.NextBytes(new byte[1]));
    }
}
