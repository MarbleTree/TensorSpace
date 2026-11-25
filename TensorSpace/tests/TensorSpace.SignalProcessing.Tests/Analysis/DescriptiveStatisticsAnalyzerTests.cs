using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Analysis;

public sealed class DescriptiveStatisticsAnalyzerTests
{
    [Theory]
    [MemberData(nameof(MemoryEstimateFixtures))]
    public void EstimateAdditionalMemoryBytes_UsesSelectedBuffersAndApprovedFixedAllowance(
        string fixture,
        DescriptiveStatisticSelection metrics,
        int observationCount,
        bool includeRange,
        bool includeNetChange,
        long expectedBytes)
    {
        long estimate = DescriptiveStatisticsAnalyzer.EstimateAdditionalMemoryBytes(
            metrics,
            observationCount,
            includeRange,
            includeNetChange);

        Assert.True(estimate == expectedBytes, $"{fixture}: expected {expectedBytes} bytes, found {estimate} bytes.");
    }

    [Fact]
    public void Analyze_AdjacentLargeObservationsMatchExactCentralMomentFixture()
    {
        double[] values = [9_007_199_254_740_992d, 9_007_199_254_740_994d];
        NumericResult<DescriptiveStatisticsResult> result = Analyze(values);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(9_007_199_254_740_992d, result.Value.Mean.Value);
        Assert.Equal(1d, result.Value.PopulationVariance.Value);
        Assert.Equal(2d, result.Value.SampleVariance.Value);
        Assert.Equal(1d, result.Value.PopulationStandardDeviation.Value);
        Assert.Equal(Math.Sqrt(2d), result.Value.SampleStandardDeviation.Value);
        Assert.Equal(1d, result.Value.MeanAbsoluteDeviation.Value);
    }

    [Fact]
    public void Analyze_SubnormalNormsAreRoundedIndependentlyAndWarnOnlyForNonzeroUnderflow()
    {
        NumericResult<DescriptiveStatisticsResult> result = Analyze(
            [0d, double.Epsilon],
            DescriptiveStatisticSelection.Mean
                | DescriptiveStatisticSelection.PopulationVariance
                | DescriptiveStatisticSelection.SampleVariance
                | DescriptiveStatisticSelection.PopulationStandardDeviation
                | DescriptiveStatisticSelection.SampleStandardDeviation
                | DescriptiveStatisticSelection.RootMeanSquare
                | DescriptiveStatisticSelection.MeanAbsoluteDeviation);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.PopulationVariance.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.SampleVariance.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.PopulationStandardDeviation.Value));
        Assert.Equal(1L, BitConverter.DoubleToInt64Bits(result.Value.SampleStandardDeviation.Value));
        Assert.Equal(1L, BitConverter.DoubleToInt64Bits(result.Value.RootMeanSquare.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.MeanAbsoluteDeviation.Value));
        Assert.Contains(result.Warnings, warning => warning.Code == AnalysisWarningCodes.NonzeroUnderflow);
    }

    [Fact]
    public void Analyze_MixedScaleCancellationRetainsSubnormalMeanAndScaleSafeRms()
    {
        double[] values = [double.MaxValue, double.Epsilon, -double.MaxValue, 3 * double.Epsilon];
        NumericResult<DescriptiveStatisticsResult> result = Analyze(
            values,
            DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        BigInteger exactSum = values.Select(StatisticsExactReference.ToUnits).Aggregate(BigInteger.Zero, (sum, value) => sum + value);
        Assert.Equal(StatisticsExactReference.RoundRationalUnits(exactSum, (ulong)values.Length, 0),
            BitConverter.DoubleToInt64Bits(result.Value.Mean.Value));
        BigInteger exactSquares = values.Select(StatisticsExactReference.ToUnits).Select(value => value * value)
            .Aggregate(BigInteger.Zero, (sum, value) => sum + value);
        Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(exactSquares, (ulong)values.Length),
            BitConverter.DoubleToInt64Bits(result.Value.RootMeanSquare.Value));
    }

    [Theory]
    [InlineData(false, 0L)]
    [InlineData(true, long.MinValue)]
    public void Analyze_AllSignedZeroRecordsPreserveExtremaAndCanonicalizeMean(bool negative, long expectedBits)
    {
        double zero = negative ? -0d : 0d;
        NumericResult<DescriptiveStatisticsResult> result = Analyze([zero, zero, zero]);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(result.Value.Minimum.Value));
        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(result.Value.Maximum.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Mean.Value));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Analyze_ExtremeConstantsRemainRepresentableAcrossSelectedMetrics()
    {
        NumericResult<DescriptiveStatisticsResult> result = Analyze([double.MaxValue, double.MaxValue, double.MaxValue]);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(double.MaxValue, result.Value.Minimum.Value);
        Assert.Equal(double.MaxValue, result.Value.Maximum.Value);
        Assert.Equal(double.MaxValue, result.Value.Mean.Value);
        Assert.Equal(double.MaxValue, result.Value.RootMeanSquare.Value);
        Assert.Equal(0d, result.Value.Range.Value);
        Assert.Equal(0d, result.Value.PopulationVariance.Value);
        Assert.Equal(0d, result.Value.SampleVariance.Value);
        Assert.Equal(0d, result.Value.PopulationStandardDeviation.Value);
        Assert.Equal(0d, result.Value.SampleStandardDeviation.Value);
        Assert.Equal(0d, result.Value.MeanAbsoluteDeviation.Value);
        Assert.Equal(0d, result.Value.NetChange.Value);
    }

    [Fact]
    public void Analyze_UnrequestedOverflowDoesNotInvalidateMeanAndRms()
    {
        NumericResult<DescriptiveStatisticsResult> selected = Analyze(
            [-double.MaxValue, double.MaxValue],
            DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare);

        Assert.True(selected.IsSuccess, selected.IsSuccess ? string.Empty : selected.ErrorCode + ": " + selected.ErrorMessage);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(selected.Value.Mean.Value));
        Assert.Equal(double.MaxValue, selected.Value.RootMeanSquare.Value);
        Assert.Equal(AnalysisMetricState.NotRequested, selected.Value.Range.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, selected.Value.Range.ReasonCode);
        Assert.False(selected.Value.Range.TryGetValue(out _));
        Assert.Throws<InvalidOperationException>(() => _ = selected.Value.Range.Value);

        NumericResult<DescriptiveStatisticsResult> range = Analyze(
            [-double.MaxValue, double.MaxValue],
            DescriptiveStatisticSelection.Range);
        AssertFailure(range, AnalysisErrorCodes.NumericalFailure);

        NumericResult<DescriptiveStatisticsResult> variance = Analyze(
            [-double.MaxValue, double.MaxValue],
            DescriptiveStatisticSelection.PopulationVariance);
        AssertFailure(variance, AnalysisErrorCodes.NumericalFailure);
    }

    [Fact]
    public void Analyze_DefaultMetricAndSingleObservationUndefinedStatesAreSafe()
    {
        AnalysisMetric defaultMetric = default;
        Assert.Equal(AnalysisMetricState.NotRequested, defaultMetric.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, defaultMetric.ReasonCode);
        Assert.False(defaultMetric.TryGetValue(out _));
        Assert.Throws<InvalidOperationException>(() => _ = defaultMetric.Value);

        NumericResult<DescriptiveStatisticsResult> result = Analyze([double.Epsilon]);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(1, result.Value.ObservationCount);
        AssertMetricUndefined(result.Value.SampleVariance);
        AssertMetricUndefined(result.Value.SampleStandardDeviation);
        Assert.Equal(0d, result.Value.PopulationVariance.Value);
        Assert.Equal(0d, result.Value.PopulationStandardDeviation.Value);
        Assert.Equal(double.Epsilon, result.Value.RootMeanSquare.Value);
    }

    [Fact]
    public void Analyze_MetadataOnlySupportsTimestampedAxisAndDoesNotAllocateMetricWorkspaces()
    {
        double[] values = [2d, -0d, 3d];
        DateTimeOffset[] timestamps =
        [
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(3),
            DateTimeOffset.UnixEpoch.AddMinutes(2)
        ];
        SampledSeries input = new(values, TimeAxis.FromTimestamps(timestamps), "m");
        NumericResult<DescriptiveStatisticsResult> result = new DescriptiveStatisticsAnalyzer().Analyze(
            input,
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None),
            new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(TimeAxisKind.Timestamped, result.Value.InputAxisKind);
        Assert.Equal(3, result.Value.ObservationCount);
        Assert.Equal(3L, result.Value.EstimatedWorkUnits);
        Assert.Equal(1_368L, result.Value.EstimatedAdditionalMemoryBytes);
        Assert.All(GetMetrics(result.Value), metric => Assert.Equal(AnalysisMetricState.NotRequested, metric.State));
    }

    [Fact]
    public void Analyze_UsesSignedZeroExtremaRulesAndCanonicalExactZeroMetrics()
    {
        NumericResult<DescriptiveStatisticsResult> result = Analyze([-0d, 0d, -0d]);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(result.Value.Minimum.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Maximum.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Range.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Mean.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.NetChange.Value));
    }

    [Fact]
    public void Analyze_UsesSelectionDependentWorkPreflightAndStableResourceMetadata()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1d, 2d, 3d, 4d]);
        DescriptiveStatisticsOptions options = new(DescriptiveStatisticSelection.Mean);
        NumericContext exactBudget = new(budget: new NumericBudget(8, 1, null));
        NumericResult<DescriptiveStatisticsResult> accepted = new DescriptiveStatisticsAnalyzer().Analyze(input, options, exactBudget);

        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorCode + ": " + accepted.ErrorMessage);
        Assert.Equal(8L, accepted.Value.EstimatedWorkUnits);
        Assert.Equal(1, accepted.Value.WorkEstimateVersion);
        Assert.Equal(1, accepted.Value.MemoryEstimateVersion);
        Assert.Equal(2_184L, accepted.Value.EstimatedAdditionalMemoryBytes);

        List<string> checkpoints = [];
        DescriptiveStatisticsAnalyzer analyzer = new(checkpoints.Add);
        NumericContext lowBudget = new(budget: new NumericBudget(7, 1, null));
        NumericResult<DescriptiveStatisticsResult> rejected = analyzer.Analyze(input, options, lowBudget);

        AssertFailure(rejected, AnalysisErrorCodes.ResourceBudgetExceeded);
        Assert.DoesNotContain("finite-input validation", checkpoints);
        Assert.Equal(8_589_934_590L,
            DescriptiveStatisticsAnalyzer.EstimateWorkUnits(int.MaxValue, true, true, true, true));
        Assert.Equal(4_328L,
            DescriptiveStatisticsAnalyzer.EstimateAdditionalMemoryBytes(
                DescriptiveStatisticSelection.All,
                int.MaxValue,
                includeRange: true,
                includeNetChange: true));
    }

    [Fact]
    public void Analyze_AllMetricsFitMinimumPublicMemoryBudgetAndMemoryEstimateRemainsSubMegabyte()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1d, 2d, 3d, 4d]);
        NumericContext context = new(budget: new NumericBudget(int.MaxValue, 1, null));

        NumericResult<DescriptiveStatisticsResult> result = new DescriptiveStatisticsAnalyzer().Analyze(
            input,
            DescriptiveStatisticsOptions.All,
            context);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(4_328L, result.Value.EstimatedAdditionalMemoryBytes);
        Assert.True(result.Value.EstimatedAdditionalMemoryBytes < 1024L * 1024L);
    }

    [Fact]
    public void Analyze_RejectsUnknownSelectionBitsAndNonfiniteValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DescriptiveStatisticsOptions((DescriptiveStatisticSelection)(1 << 14)));

        SampledSeries input = new(
            [1d, double.PositiveInfinity],
            TimeAxis.CreateUniform(2, 1d, "s"),
            "m",
            infiniteValuePolicy: InfiniteValuePolicy.AllowInfinity);
        NumericResult<DescriptiveStatisticsResult> result = new DescriptiveStatisticsAnalyzer().Analyze(
            input,
            DescriptiveStatisticsOptions.All,
            new NumericContext());

        AssertFailure(result, AnalysisErrorCodes.NonFiniteInput);

        SampledSeries nanInput = new(
            [double.NaN],
            TimeAxis.CreateUniform(1, 1d, "s"),
            "m",
            missingValuePolicy: MissingValuePolicy.AllowMissing);
        NumericResult<DescriptiveStatisticsResult> nanResult = new DescriptiveStatisticsAnalyzer().Analyze(
            nanInput,
            DescriptiveStatisticsOptions.All,
            new NumericContext());
        AssertFailure(nanResult, AnalysisErrorCodes.NonFiniteInput);
    }

    public static IEnumerable<object[]> MemoryEstimateFixtures()
    {
        yield return ["metadata only", DescriptiveStatisticSelection.None, 4, false, false, 1_368L];
        yield return ["minimum", DescriptiveStatisticSelection.Minimum, 4, false, false, 1_368L];
        yield return ["maximum", DescriptiveStatisticSelection.Maximum, 4, false, false, 1_368L];
        yield return ["minimum and maximum", DescriptiveStatisticSelection.Minimum | DescriptiveStatisticSelection.Maximum, 4, false, false, 1_368L];
        yield return ["range", DescriptiveStatisticSelection.Range, 4, true, false, 2_184L];
        yield return ["mean", DescriptiveStatisticSelection.Mean, 4, false, false, 2_184L];
        yield return ["population variance", DescriptiveStatisticSelection.PopulationVariance, 4, false, false, 4_056L];
        yield return ["sample variance", DescriptiveStatisticSelection.SampleVariance, 4, false, false, 4_056L];
        yield return ["population standard deviation", DescriptiveStatisticSelection.PopulationStandardDeviation, 4, false, false, 4_056L];
        yield return ["sample standard deviation", DescriptiveStatisticSelection.SampleStandardDeviation, 4, false, false, 4_056L];
        yield return ["RMS", DescriptiveStatisticSelection.RootMeanSquare, 4, false, false, 2_440L];
        yield return ["MAD", DescriptiveStatisticSelection.MeanAbsoluteDeviation, 4, false, false, 2_720L];
        yield return ["net change", DescriptiveStatisticSelection.NetChange, 4, false, true, 2_184L];
        yield return ["mean and RMS", DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare, 4, false, false, 2_984L];
        yield return ["variance and standard deviation", DescriptiveStatisticSelection.PopulationVariance | DescriptiveStatisticSelection.PopulationStandardDeviation, 4, false, false, 4_056L];
        yield return ["all metrics", DescriptiveStatisticSelection.All, 4, true, true, 4_328L];
        yield return ["all metrics at maximum count", DescriptiveStatisticSelection.All, int.MaxValue, true, true, 4_328L];
        yield return ["N=1 undefined sample metrics", DescriptiveStatisticSelection.SampleVariance | DescriptiveStatisticSelection.SampleStandardDeviation, 1, false, false, 1_368L];
    }

    [Fact]
    public void ExactConverters_RoundNormalMidpointsForEvenAndOddSignificands()
    {
        AssertSqrtMidpointRoundsTo(0x3ff0_0000_0000_0000UL, 0x3ff0_0000_0000_0000UL);
        AssertSqrtMidpointRoundsTo(0x3ff0_0000_0000_0001UL, 0x3ff0_0000_0000_0002UL);
        AssertRationalMidpointRoundsTo(0x3ff0_0000_0000_0000UL, 0x3ff0_0000_0000_0000UL);
        AssertRationalMidpointRoundsTo(0x3ff0_0000_0000_0001UL, 0x3ff0_0000_0000_0002UL);
        AssertRationalMidpointRoundsTo(0x3fff_ffff_ffff_ffffUL, 0x4000_0000_0000_0000UL);
        AssertRationalNearMidpoint(0x3ff0_0000_0000_0000UL);
        AssertSquareRootNearMidpoint(0x3ff0_0000_0000_0000UL);
    }

    [Fact]
    public void ExactConverters_HandleSubnormalBoundariesAndMaxFiniteRounding()
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs(BigInteger.One), 2, 0, workspace, out double halfSubnormal));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(halfSubnormal));
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(ToLimbs(BigInteger.One), 4, workspace, out double sqrtHalfway));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(sqrtHalfway));

        BigInteger largestSubnormalUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(0x000f_ffff_ffff_ffffL));
        BigInteger minimumNormalUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(0x0010_0000_0000_0000L));
        BigInteger transitionSum = largestSubnormalUnits + minimumNormalUnits;
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs(transitionSum), 2, 0, workspace, out double transitionTie));
        Assert.Equal(0x0010_0000_0000_0000L, BitConverter.DoubleToInt64Bits(transitionTie));
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs((transitionSum * 2) - 1), 4, 0, workspace, out double justBelowTransition));
        Assert.Equal(0x000f_ffff_ffff_ffffL, BitConverter.DoubleToInt64Bits(justBelowTransition));
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs((transitionSum * 2) + 1), 4, 0, workspace, out double justAboveTransition));
        Assert.Equal(0x0010_0000_0000_0000L, BitConverter.DoubleToInt64Bits(justAboveTransition));

        BigInteger maxUnits = StatisticsExactReference.ToUnits(double.MaxValue);
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs(maxUnits), 1, 0, workspace, out double maximum));
        Assert.Equal(BitConverter.DoubleToInt64Bits(double.MaxValue), BitConverter.DoubleToInt64Bits(maximum));
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(ToLimbs(maxUnits * maxUnits), 1, workspace, out double maximumRoot));
        Assert.Equal(BitConverter.DoubleToInt64Bits(double.MaxValue), BitConverter.DoubleToInt64Bits(maximumRoot));

        BigInteger overflowMidpoint = (maxUnits + (BigInteger.One << 2_098)) / 2;
        Assert.False(FixedBinary64Math.TryRoundRationalToDouble(
            ToLimbs(overflowMidpoint), 1, 0, workspace, out _));
        Assert.False(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            ToLimbs(overflowMidpoint * overflowMidpoint), 1, workspace, out _));
    }

    [Fact]
    public void FixedArithmetic_ProvenMaximumCapacitiesCoverRequiredMomentIntermediates()
    {
        BigInteger maxUnits = BigInteger.Abs(StatisticsExactReference.ToUnits(double.MaxValue));
        BigInteger maximumCount = int.MaxValue;
        BigInteger sumBound = maximumCount * maxUnits;
        BigInteger squaresBound = maximumCount * maxUnits * maxUnits;
        BigInteger centralBound = maximumCount * squaresBound;
        BigInteger madBound = maximumCount * (maximumCount * maxUnits + sumBound);

        Assert.True(sumBound.GetBitLength() <= FixedBinary64Math.SumLimbCount * 64);
        Assert.True(squaresBound.GetBitLength() <= FixedBinary64Math.MomentLimbCount * 64);
        Assert.True(centralBound.GetBitLength() <= FixedBinary64Math.MomentLimbCount * 64);
        Assert.True(madBound.GetBitLength() <= FixedBinary64Math.SumLimbCount * 64);

        ulong[] product = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] maximumUnitsLimbs = ToLimbs(maxUnits, FixedBinary64Math.SumLimbCount);
        Assert.True(FixedBinary64Math.TryMultiply(maximumUnitsLimbs, maximumUnitsLimbs, product));
        Assert.Equal(maxUnits * maxUnits, FromLimbs(product));
        ulong[] productCopy = (ulong[])product.Clone();
        Assert.True(FixedBinary64Math.TryMultiplyByUInt64(productCopy, (ulong)int.MaxValue, product));
        Assert.Equal(maxUnits * maxUnits * int.MaxValue, FromLimbs(product));
    }

    [Fact]
    public void Analyze_ObservesDeterministicCancellationAndElapsedTimeAtPassBoundaries()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1d, 2d, 3d]);
        using CancellationTokenSource cancellation = new();
        DescriptiveStatisticsAnalyzer cancelDuringMad = new(phase =>
        {
            if (phase == "mean absolute deviation pass")
            {
                cancellation.Cancel();
            }
        });
        NumericResult<DescriptiveStatisticsResult> cancelled = cancelDuringMad.Analyze(
            input,
            DescriptiveStatisticsOptions.All,
            new NumericContext(cancellationToken: cancellation.Token));
        AssertFailure(cancelled, AnalysisErrorCodes.CancellationRequested);

        DescriptiveStatisticsAnalyzer timeLimited = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == "numerical conversion" ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext timeBudget = new(budget: new NumericBudget(100, 1, TimeSpan.FromMilliseconds(10)));
        NumericResult<DescriptiveStatisticsResult> timedOut = timeLimited.Analyze(
            input,
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean),
            timeBudget);
        AssertFailure(timedOut, AnalysisErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void Analyze_MatchesIndependentBigIntegerRationalReferencesForDeterministicRandomInputs()
    {
        Random random = new(0x5eed);
        DescriptiveStatisticSelection selection = DescriptiveStatisticSelection.Mean
            | DescriptiveStatisticSelection.PopulationVariance
            | DescriptiveStatisticSelection.SampleVariance
            | DescriptiveStatisticSelection.PopulationStandardDeviation
            | DescriptiveStatisticSelection.SampleStandardDeviation
            | DescriptiveStatisticSelection.RootMeanSquare
            | DescriptiveStatisticSelection.MeanAbsoluteDeviation;

        for (int trial = 0; trial < 80; trial++)
        {
            int count = random.Next(2, 9);
            double[] values = new double[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = random.Next(-1_000_000, 1_000_001) / 128d;
            }

            NumericResult<DescriptiveStatisticsResult> result = Analyze(values, selection);
            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(
                    values.Select(StatisticsExactReference.ToUnits).Aggregate(BigInteger.Zero, (sum, value) => sum + value),
                    (ulong)count,
                    unitScaleDown: 0),
                BitConverter.DoubleToInt64Bits(result.Value.Mean.Value));

            StatisticsExactReference.Calculate(values, out BigInteger sum, out BigInteger squares, out BigInteger central, out BigInteger absoluteDeviation);
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(central, (ulong)count * (ulong)count, 1_074),
                BitConverter.DoubleToInt64Bits(result.Value.PopulationVariance.Value));
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(central, (ulong)count * (ulong)(count - 1), 1_074),
                BitConverter.DoubleToInt64Bits(result.Value.SampleVariance.Value));
            Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(central, (ulong)count * (ulong)count),
                BitConverter.DoubleToInt64Bits(result.Value.PopulationStandardDeviation.Value));
            Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(central, (ulong)count * (ulong)(count - 1)),
                BitConverter.DoubleToInt64Bits(result.Value.SampleStandardDeviation.Value));
            Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(squares, (ulong)count),
                BitConverter.DoubleToInt64Bits(result.Value.RootMeanSquare.Value));
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(absoluteDeviation, (ulong)count * (ulong)count, 0),
                BitConverter.DoubleToInt64Bits(result.Value.MeanAbsoluteDeviation.Value));
            Assert.Equal(sum, values.Select(StatisticsExactReference.ToUnits).Aggregate(BigInteger.Zero, (total, value) => total + value));
        }
    }

    [Fact]
    public void Analyze_MatchesIndependentReferencesForDeterministicRandomFiniteBinary64Bits()
    {
        Random random = new(0x71a5);
        DescriptiveStatisticSelection selection = DescriptiveStatisticSelection.All;

        for (int trial = 0; trial < 60; trial++)
        {
            int count = random.Next(2, 6);
            double[] values = new double[count];
            for (int i = 0; i < count; i++)
            {
                ulong exponent = (ulong)random.Next(523, 1_524);
                ulong fraction = (ulong)random.NextInt64(0, 1L << 52);
                ulong sign = random.Next(2) == 0 ? 0UL : 1UL << 63;
                values[i] = BitConverter.Int64BitsToDouble(unchecked((long)(sign | (exponent << 52) | fraction)));
            }

            NumericResult<DescriptiveStatisticsResult> result = Analyze(values, selection);
            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
            StatisticsExactReference.Calculate(values, out BigInteger sum, out BigInteger squares, out BigInteger central, out BigInteger absoluteDeviation);
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(sum, (ulong)count, 0),
                BitConverter.DoubleToInt64Bits(result.Value.Mean.Value));
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(central, (ulong)count * (ulong)count, 1_074),
                BitConverter.DoubleToInt64Bits(result.Value.PopulationVariance.Value));
            Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(central, (ulong)count * (ulong)count),
                BitConverter.DoubleToInt64Bits(result.Value.PopulationStandardDeviation.Value));
            Assert.Equal(StatisticsExactReference.RoundSquareRootRatio(squares, (ulong)count),
                BitConverter.DoubleToInt64Bits(result.Value.RootMeanSquare.Value));
            Assert.Equal(StatisticsExactReference.RoundRationalUnits(absoluteDeviation, (ulong)count * (ulong)count, 0),
                BitConverter.DoubleToInt64Bits(result.Value.MeanAbsoluteDeviation.Value));
        }
    }

    private static NumericResult<DescriptiveStatisticsResult> Analyze(
        double[] values,
        DescriptiveStatisticSelection metrics = DescriptiveStatisticSelection.All)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        return new DescriptiveStatisticsAnalyzer().Analyze(
            input,
            new DescriptiveStatisticsOptions(metrics),
            new NumericContext());
    }

    private static IEnumerable<AnalysisMetric> GetMetrics(DescriptiveStatisticsResult result)
    {
        yield return result.Minimum;
        yield return result.Maximum;
        yield return result.Range;
        yield return result.Mean;
        yield return result.PopulationVariance;
        yield return result.SampleVariance;
        yield return result.PopulationStandardDeviation;
        yield return result.SampleStandardDeviation;
        yield return result.RootMeanSquare;
        yield return result.MeanAbsoluteDeviation;
        yield return result.NetChange;
    }

    private static void AssertMetricUndefined(AnalysisMetric metric)
    {
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, metric.State);
        Assert.Equal(AnalysisMetricReasonCodes.InsufficientObservations, metric.ReasonCode);
        Assert.False(metric.TryGetValue(out _));
        Assert.Throws<InvalidOperationException>(() => _ = metric.Value);
    }

    private static void AssertFailure(NumericResult<DescriptiveStatisticsResult> result, string errorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(errorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out _));
    }

    private static void AssertSqrtMidpointRoundsTo(ulong lowerBits, ulong expectedBits)
    {
        BigInteger lowerUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)lowerBits)));
        BigInteger upperUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(lowerBits + 1))));
        BigInteger midpointUnits = (lowerUnits + upperUnits) / 2;
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];

        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            ToLimbs(midpointUnits * midpointUnits), 1, workspace, out double result));
        Assert.Equal(unchecked((long)expectedBits), BitConverter.DoubleToInt64Bits(result));
    }

    private static void AssertRationalNearMidpoint(ulong lowerBits)
    {
        BigInteger lowerUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)lowerBits)));
        BigInteger upperUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(lowerBits + 1))));
        BigInteger midpointUnits = (lowerUnits + upperUnits) / 2;
        BigInteger exactMidpointNumerator = midpointUnits << 1_074;
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];

        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(
            ToLimbs(exactMidpointNumerator - (BigInteger.One << 1_073)), 1, 1_074, workspace, out double below));
        Assert.Equal(unchecked((long)lowerBits), BitConverter.DoubleToInt64Bits(below));
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(
            ToLimbs(exactMidpointNumerator + (BigInteger.One << 1_073)), 1, 1_074, workspace, out double above));
        Assert.Equal(unchecked((long)(lowerBits + 1)), BitConverter.DoubleToInt64Bits(above));
    }

    private static void AssertSquareRootNearMidpoint(ulong lowerBits)
    {
        BigInteger lowerUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)lowerBits)));
        BigInteger upperUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(lowerBits + 1))));
        BigInteger midpointUnits = (lowerUnits + upperUnits) / 2;
        BigInteger midpointSquare = midpointUnits * midpointUnits;
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];

        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            ToLimbs(midpointSquare - 1), 1, workspace, out double below));
        Assert.Equal(unchecked((long)lowerBits), BitConverter.DoubleToInt64Bits(below));
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            ToLimbs(midpointSquare + 1), 1, workspace, out double above));
        Assert.Equal(unchecked((long)(lowerBits + 1)), BitConverter.DoubleToInt64Bits(above));
    }

    private static void AssertRationalMidpointRoundsTo(ulong lowerBits, ulong expectedBits)
    {
        BigInteger lowerUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)lowerBits)));
        BigInteger upperUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(lowerBits + 1))));
        BigInteger midpointUnits = (lowerUnits + upperUnits) / 2;
        BigInteger numerator = midpointUnits << 1_074;
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];

        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(
            ToLimbs(numerator), 1, 1_074, workspace, out double result));
        Assert.Equal(unchecked((long)expectedBits), BitConverter.DoubleToInt64Bits(result));
    }

    private static ulong[] ToLimbs(BigInteger value, int length = FixedBinary64Math.MomentLimbCount)
    {
        if (value.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        ulong[] result = new ulong[length];
        BigInteger remaining = value;
        for (int i = 0; i < result.Length && !remaining.IsZero; i++)
        {
            result[i] = (ulong)(remaining & ulong.MaxValue);
            remaining >>= 64;
        }

        Assert.True(remaining.IsZero);
        return result;
    }

    private static BigInteger FromLimbs(ReadOnlySpan<ulong> limbs)
    {
        BigInteger result = BigInteger.Zero;
        for (int i = limbs.Length - 1; i >= 0; i--)
        {
            result = (result << 64) | limbs[i];
        }

        return result;
    }
}

internal static class StatisticsExactReference
{
    private const ulong SignMask = 1UL << 63;
    private const ulong FractionMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong MaximumFiniteBits = 0x7fef_ffff_ffff_ffff;

    internal static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & FractionMask;
        if (exponent == 0x7ff)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        int shift = 0;
        if (exponent != 0)
        {
            significand |= HiddenBit;
            shift = exponent - 1;
        }

        BigInteger units = (BigInteger)significand << shift;
        return (bits & SignMask) == 0 ? units : -units;
    }

    internal static void Calculate(
        IReadOnlyList<double> values,
        out BigInteger sum,
        out BigInteger squares,
        out BigInteger central,
        out BigInteger absoluteDeviation)
    {
        sum = BigInteger.Zero;
        squares = BigInteger.Zero;
        foreach (double value in values)
        {
            BigInteger units = ToUnits(value);
            sum += units;
            squares += units * units;
        }

        central = ((BigInteger)values.Count * squares) - (sum * sum);
        Assert.True(central >= BigInteger.Zero);
        absoluteDeviation = BigInteger.Zero;
        foreach (double value in values)
        {
            absoluteDeviation += BigInteger.Abs(((BigInteger)values.Count * ToUnits(value)) - sum);
        }
    }

    internal static long RoundRationalUnits(BigInteger numerator, ulong denominator, int unitScaleDown)
    {
        if (denominator == 0 || unitScaleDown < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator));
        }

        bool negative = numerator.Sign < 0;
        BigInteger magnitude = BigInteger.Abs(numerator);
        ulong lower = FindRationalFloor(magnitude, denominator, unitScaleDown);
        if (lower == MaximumFiniteBits)
        {
            BigInteger overflowMidpoint = (UnitsFromBits(lower) + (BigInteger.One << 2_098)) * denominator;
            BigInteger scaledNumerator = magnitude << 1;
            if (scaledNumerator >= (overflowMidpoint << unitScaleDown))
            {
                throw new ArithmeticException("The exact rational result rounds beyond finite binary64.");
            }

            return ApplySign(lower, negative);
        }

        BigInteger midpointNumerator = (UnitsFromBits(lower) + UnitsFromBits(lower + 1)) * denominator;
        BigInteger left = magnitude << 1;
        BigInteger right = midpointNumerator << unitScaleDown;
        int comparison = left.CompareTo(right);
        ulong rounded = comparison > 0 || (comparison == 0 && (lower & 1) != 0) ? lower + 1 : lower;
        return ApplySign(rounded, negative && !magnitude.IsZero);
    }

    internal static long RoundSquareRootRatio(BigInteger numerator, ulong denominator)
    {
        if (numerator.Sign < 0 || denominator == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator));
        }

        ulong lower = FindSquareRootFloor(numerator, denominator);
        BigInteger upperUnits = lower == MaximumFiniteBits
            ? BigInteger.One << 2_098
            : UnitsFromBits(lower + 1);
        BigInteger midpointSum = UnitsFromBits(lower) + upperUnits;
        BigInteger comparisonLeft = numerator << 2;
        BigInteger comparisonRight = midpointSum * midpointSum * denominator;
        int comparison = comparisonLeft.CompareTo(comparisonRight);
        if (lower == MaximumFiniteBits)
        {
            if (comparison >= 0)
            {
                throw new ArithmeticException("The exact square-root result rounds beyond finite binary64.");
            }

            return unchecked((long)lower);
        }

        ulong rounded = comparison > 0 || (comparison == 0 && (lower & 1) != 0) ? lower + 1 : lower;
        if (rounded > MaximumFiniteBits)
        {
            throw new ArithmeticException("The exact square-root result rounds beyond finite binary64.");
        }

        return unchecked((long)rounded);
    }

    private static ulong FindRationalFloor(BigInteger numerator, ulong denominator, int unitScaleDown)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong middle = lower + (distance / 2) + (distance & 1);
            BigInteger candidate = UnitsFromBits(middle) * denominator;
            candidate <<= unitScaleDown;
            if (candidate <= numerator)
            {
                lower = middle;
            }
            else
            {
                upper = middle - 1;
            }
        }

        return lower;
    }

    private static long ApplySign(ulong bits, bool negative)
    {
        if (negative)
        {
            bits |= SignMask;
        }

        return unchecked((long)bits);
    }

    private static ulong FindSquareRootFloor(BigInteger numerator, ulong denominator)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong middle = lower + (distance / 2) + (distance & 1);
            BigInteger units = UnitsFromBits(middle);
            if (units * units * denominator <= numerator)
            {
                lower = middle;
            }
            else
            {
                upper = middle - 1;
            }
        }

        return lower;
    }

    private static BigInteger UnitsFromBits(ulong bits)
    {
        return ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)bits)));
    }
}
