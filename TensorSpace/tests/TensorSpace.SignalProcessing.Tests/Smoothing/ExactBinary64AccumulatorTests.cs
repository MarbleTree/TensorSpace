using System.Numerics;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public class ExactBinary64AccumulatorTests
{
    [Fact]
    public void CapacityProof_CoversMaximumFiniteInputTimesMaximumIntWindow()
    {
        BigInteger maximumFiniteUnits = ExactSmaReference.DecodeUnits(double.MaxValue);
        BigInteger maximumWindowMagnitude = maximumFiniteUnits * int.MaxValue;

        Assert.Equal(2_098, checked((int)maximumFiniteUnits.GetBitLength()));
        Assert.True(maximumWindowMagnitude.GetBitLength() <= 2_129);
        Assert.Equal(2_176, ExactBinary64Accumulator.LimbCount * 64);
        Assert.True(2_130 <= ExactBinary64Accumulator.LimbCount * 64);
    }

    [Fact]
    public void Updates_HandleCarryAcrossManyLimbsAndBorrowBackToSubnormal()
    {
        ExactBinary64Accumulator accumulator = new();
        BigInteger expected = BigInteger.Zero;
        for (int bit = 0; bit <= 1_073; bit++)
        {
            double value = Math.ScaleB(double.Epsilon, bit);
            Assert.True(accumulator.TryAdd(value));
            expected += BigInteger.One << bit;
            Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));
        }

        Assert.Equal((BigInteger.One << 1_074) - 1, expected);
        Assert.True(accumulator.TryAdd(double.Epsilon));
        expected++;
        Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));

        Assert.True(accumulator.TryAdd(double.Epsilon));
        expected++;
        Assert.True(accumulator.TryRemove(1d));
        expected -= BigInteger.One << 1_074;

        Assert.Equal(BigInteger.One, expected);
        Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));
        Assert.Equal(1_075, accumulator.TermCount);
    }

    [Fact]
    public void Updates_HandleOppositeSignsCancellationAndActiveCount()
    {
        ExactBinary64Accumulator accumulator = new();

        Assert.True(accumulator.TryAdd(-double.MaxValue));
        Assert.True(accumulator.TryAdd(double.MaxValue));
        Assert.Equal(0, accumulator.Sign);
        Assert.Equal(BigInteger.Zero, ExactSmaReference.DecodeAccumulator(accumulator));
        Assert.Equal(2, accumulator.TermCount);

        Assert.True(accumulator.TryRemove(double.MaxValue));
        Assert.Equal(-ExactSmaReference.DecodeUnits(double.MaxValue), ExactSmaReference.DecodeAccumulator(accumulator));
        Assert.Equal(1, accumulator.TermCount);
        Assert.True(accumulator.TryAdd(double.Epsilon));
        Assert.Equal(-ExactSmaReference.DecodeUnits(double.MaxValue) + BigInteger.One, ExactSmaReference.DecodeAccumulator(accumulator));
    }

    [Fact]
    public void SlidingUpdates_RemoveBeforeAddingAndMatchIndependentExactSums()
    {
        double[] values =
        [
            double.MaxValue,
            double.Epsilon,
            -double.MaxValue,
            -double.Epsilon,
            1d,
            -1d,
            Math.ScaleB(1d, -1_022),
            -Math.ScaleB(1d, -1_022),
        ];
        const int windowSize = 3;
        ExactBinary64Accumulator accumulator = new();
        BigInteger expected = BigInteger.Zero;
        for (int i = 0; i < windowSize; i++)
        {
            Assert.True(accumulator.TryAdd(values[i]));
            expected += ExactSmaReference.DecodeUnits(values[i]);
        }

        Assert.Equal(windowSize, accumulator.TermCount);
        Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));

        for (int outputIndex = 1; outputIndex <= values.Length - windowSize; outputIndex++)
        {
            Assert.True(accumulator.TryRemove(values[outputIndex - 1]));
            expected -= ExactSmaReference.DecodeUnits(values[outputIndex - 1]);
            Assert.Equal(windowSize - 1, accumulator.TermCount);
            Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));

            Assert.True(accumulator.TryAdd(values[outputIndex + windowSize - 1]));
            expected += ExactSmaReference.DecodeUnits(values[outputIndex + windowSize - 1]);
            Assert.Equal(windowSize, accumulator.TermCount);
            Assert.Equal(expected, ExactSmaReference.DecodeAccumulator(accumulator));
            Assert.True(BigInteger.Abs(expected).GetBitLength() <= 2_129);
        }
    }

    [Fact]
    public void AccumulatorRejectsNonFiniteInputsAndRemovingFromEmptyState()
    {
        ExactBinary64Accumulator accumulator = new();

        Assert.False(accumulator.TryRemove(1));
        Assert.False(accumulator.TryAdd(double.NaN));
        Assert.False(accumulator.TryAdd(double.PositiveInfinity));
        Assert.False(accumulator.TryAdd(double.NegativeInfinity));
        Assert.Equal(0, accumulator.TermCount);
        Assert.Equal(BigInteger.Zero, ExactSmaReference.DecodeAccumulator(accumulator));
    }

    [Fact]
    public void MeanConverter_MatchesIndependentBigIntegerRoundingForDeterministicRandomSums()
    {
        Random random = new(0x4a17);
        for (int iteration = 0; iteration < 3_000; iteration++)
        {
            int count = random.Next(2, 20);
            double[] values = new double[count];
            ExactBinary64Accumulator accumulator = new();
            for (int i = 0; i < count; i++)
            {
                values[i] = CreateRandomFiniteDouble(random);
                Assert.True(accumulator.TryAdd(values[i]));
            }

            double expected = ExactSmaReference.Mean(values, 0, count);
            Assert.True(CorrectlyRoundedMeanConverter.TryConvert(
                accumulator.Magnitude,
                accumulator.Sign,
                count,
                out double actual));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
        }
    }

    [Theory]
    [InlineData(double.Epsilon, 0d, 2, 0L)]
    [InlineData(double.Epsilon, 2d * double.Epsilon, 2, 2L)]
    [InlineData(1d, 1.0000000000000002d, 2, 4607182418800017408L)]
    [InlineData(1.0000000000000002d, 1.0000000000000004d, 2, 4607182418800017410L)]
    public void MeanConverter_UsesTiesToEven(double first, double second, int divisor, long expectedBits)
    {
        ExactBinary64Accumulator accumulator = new();
        Assert.True(accumulator.TryAdd(first));
        Assert.True(accumulator.TryAdd(second));

        Assert.True(CorrectlyRoundedMeanConverter.TryConvert(accumulator.Magnitude, accumulator.Sign, divisor, out double actual));

        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(actual));
    }

    [Fact]
    public void MeanConverter_MatchesIndependentLiteralBitsAcrossBinary64Boundaries()
    {
        (double[] Values, long ExpectedBits)[] fixtures =
        [
            ([-0d, +0d], 0x0000_0000_0000_0000L),
            ([double.Epsilon, 0d], 0x0000_0000_0000_0000L),
            ([0d, -double.Epsilon], long.MinValue),
            ([double.Epsilon, double.Epsilon], 0x0000_0000_0000_0001L),
            ([double.Epsilon, 2d * double.Epsilon], 0x0000_0000_0000_0002L),
            ([2d * double.Epsilon, 3d * double.Epsilon], 0x0000_0000_0000_0002L),
            ([3d * double.Epsilon, 4d * double.Epsilon], 0x0000_0000_0000_0004L),
            ([Math.BitDecrement(2d), 2d], 0x4000_0000_0000_0000L),
            ([double.MaxValue, double.MaxValue], 0x7fef_ffff_ffff_ffffL)
        ];

        foreach ((double[] values, long expectedBits) in fixtures)
        {
            ExactBinary64Accumulator accumulator = new();
            foreach (double value in values)
            {
                Assert.True(accumulator.TryAdd(value));
            }

            Assert.True(CorrectlyRoundedMeanConverter.TryConvert(
                accumulator.Magnitude,
                accumulator.Sign,
                values.Length,
                out double actual));
            Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(actual));
        }
    }

    private static double CreateRandomFiniteDouble(Random random)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        random.NextBytes(bytes);
        ulong bits = unchecked((ulong)BitConverter.ToInt64(bytes));
        if (((bits >> 52) & 0x7ff) == 0x7ff)
        {
            bits &= ~(0x7ffUL << 52);
            bits |= 0x7feUL << 52;
        }

        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }
}
