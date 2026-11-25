using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public sealed class SmaBinary64FixtureTests
{
    [Theory]
    [MemberData(nameof(AnalyticalMeanFixtures))]
    public void Smooth_MatchesIndependentlyDerivedBinary64Bits(string fixture, double[] values, int windowSize, long expectedBits)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"{fixture}: {result.ErrorCode}: {result.ErrorMessage}");
        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[0]));
    }

    [Fact]
    public void Accumulator_CarryAndBorrowCrossA64BitLimbBoundary()
    {
        ExactBinary64Accumulator accumulator = new();
        for (int bit = 0; bit < 64; bit++)
        {
            Assert.True(accumulator.TryAdd(Math.ScaleB(double.Epsilon, bit)));
        }

        Assert.Equal(ulong.MaxValue, accumulator.Magnitude[0]);
        Assert.Equal(0UL, accumulator.Magnitude[1]);

        Assert.True(accumulator.TryAdd(double.Epsilon));
        Assert.Equal(0UL, accumulator.Magnitude[0]);
        Assert.Equal(1UL, accumulator.Magnitude[1]);

        Assert.True(accumulator.TryRemove(double.Epsilon));
        Assert.Equal(ulong.MaxValue, accumulator.Magnitude[0]);
        Assert.Equal(0UL, accumulator.Magnitude[1]);
    }

    [Fact]
    public void RollingWindows_RemoveLargeOutgoingValuesBeforeSmallInputsAcrossSignChanges()
    {
        double[] values =
        [
            double.MaxValue,
            double.Epsilon,
            -double.MaxValue,
            -double.Epsilon,
            1d,
            -1d,
            double.MaxValue,
            -double.MaxValue,
            double.Epsilon
        ];
        const int windowSize = 3;
        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(SeriesFactory.CreateUniformSeries(values), new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        for (int outputIndex = 0; outputIndex < result.Value.SmoothedSeries.Count; outputIndex++)
        {
            double expectedMean = ExactSmaReference.Mean(values, outputIndex, windowSize);
            double expectedResidual = values[outputIndex + windowSize - 1] - expectedMean;
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedMean),
                BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[outputIndex]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedResidual),
                BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[outputIndex]));
        }
    }

    public static IEnumerable<object[]> AnalyticalMeanFixtures()
    {
        double one = 1d;
        double nextOne = Math.BitIncrement(one);
        double nextTwo = Math.BitIncrement(nextOne);
        double minimumNormal = Math.ScaleB(1d, -1_022);
        double largestSubnormal = Math.BitDecrement(minimumNormal);
        double maximumFinite = double.MaxValue;
        double previousMaximum = Math.BitDecrement(maximumFinite);

        yield return ["non-power-of-two one-third", new double[] { 1, 0, 0 }, 3, 0x3fd5_5555_5555_5555L];
        yield return ["immediately below halfway", new[] { one, one, nextOne }, 3, 0x3ff0_0000_0000_0000L];
        yield return ["halfway with even retained significand", new[] { one, one, nextOne, nextOne }, 4, 0x3ff0_0000_0000_0000L];
        yield return ["immediately above halfway", new[] { one, nextOne, nextOne }, 3, 0x3ff0_0000_0000_0001L];
        yield return ["halfway with odd retained significand", new[] { nextOne, nextOne, nextTwo, nextTwo }, 4, 0x3ff0_0000_0000_0002L];
        yield return ["negative halfway with even retained significand", new[] { -one, -one, -nextOne, -nextOne }, 4, unchecked((long)0xbff0_0000_0000_0000UL)];
        yield return ["negative halfway with odd retained significand", new[] { -nextOne, -nextOne, -nextTwo, -nextTwo }, 4, unchecked((long)0xbff0_0000_0000_0002UL)];
        yield return ["positive subnormal halfway rounds to positive zero", new[] { double.Epsilon, 0d }, 2, 0L];
        yield return ["negative subnormal halfway rounds to negative zero", new[] { -double.Epsilon, 0d }, 2, long.MinValue];
        yield return ["subnormal mean below halfway", new[] { double.Epsilon, 0d, 0d }, 3, 0L];
        yield return ["subnormal mean above halfway", new[] { double.Epsilon, double.Epsilon, 0d }, 3, 1L];
        yield return ["subnormal-to-normal halfway", new[] { largestSubnormal, minimumNormal }, 2, 0x0010_0000_0000_0000L];
        yield return ["just below subnormal-to-normal halfway", new[] { largestSubnormal, largestSubnormal, minimumNormal }, 3, 0x000f_ffff_ffff_ffffL];
        yield return ["significand carry at exponent boundary", new[] { Math.BitDecrement(2d), 2d }, 2, 0x4000_0000_0000_0000L];
        yield return ["maximum finite average", new[] { maximumFinite, maximumFinite }, 2, 0x7fef_ffff_ffff_ffffL];
        yield return ["maximum finite halfway rounds to even predecessor", new[] { maximumFinite, previousMaximum }, 2, 0x7fef_ffff_ffff_fffeL];
        yield return ["large cancellation leaves one subnormal", new[] { maximumFinite, double.Epsilon, -maximumFinite, 3 * double.Epsilon }, 4, 1L];
        yield return ["large cancellation leaves minimum normal", new[] { maximumFinite, 3 * minimumNormal, -maximumFinite }, 3, 0x0010_0000_0000_0000L];
        yield return ["negative nonzero underflow preserves negative zero", new[] { -double.Epsilon, -0d }, 2, long.MinValue];
        yield return ["exact cancellation produces positive zero", new[] { maximumFinite, -maximumFinite }, 2, 0L];
    }
}
