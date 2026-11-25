using System.Collections.Generic;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public class SimpleMovingAverageSmootherTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Options_RejectNonpositiveWindowSizes(int windowSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimpleMovingAverageOptions(windowSize));
    }

    [Fact]
    public void Options_AreImmutableValueObjects()
    {
        SimpleMovingAverageOptions options = new(3);

        Assert.Equal(3, options.WindowSize);
        Assert.Equal(new SimpleMovingAverageOptions(3), options);
        Assert.Equal(new SimpleMovingAverageOptions(3).GetHashCode(), options.GetHashCode());
    }

    [Fact]
    public void Constructor_RejectsNullOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new SimpleMovingAverageSmoother(null!));
    }

    [Fact]
    public void Smooth_KnownSequenceReturnsTrailingEndpointsAndResiduals()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([10, 20, 30, 40, 50], 0.25, "seconds", "volts");
        SimpleMovingAverageSmoother smoother = new(new SimpleMovingAverageOptions(3));

        NumericResult<SmoothingResult> result = smoother.Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal([20d, 30d, 40d], result.Value.SmoothedSeries.Values);
        Assert.Equal([10d, 10d, 10d], result.Value.ResidualSeries.Values);
        SmoothingDiagnostics diagnostics = result.Value.Diagnostics;
        Assert.Same(smoother.AlgorithmDescriptor, diagnostics.AlgorithmDescriptor);
        Assert.Equal("tensorspace.signal.smoothing.simple-moving-average.trailing", diagnostics.AlgorithmDescriptor.Id);
        Assert.Equal(new Version(1, 0, 0), diagnostics.AlgorithmDescriptor.Version);
        Assert.Equal(AlgorithmCapability.Transform, diagnostics.AlgorithmDescriptor.Capability);
        Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OptionsSchemaVersion);
        Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OutputSchemaVersion);
        Assert.Equal(5, diagnostics.InputSampleCount);
        Assert.Equal(3, diagnostics.OutputSampleCount);
        Assert.Equal(3, diagnostics.WindowSize);
        Assert.Equal(2, diagnostics.FirstValidInputIndex);
        Assert.Equal(4, diagnostics.LastValidInputIndex);
        Assert.Equal(2, diagnostics.WarmupSampleCount);
        Assert.Equal(2, diagnostics.OutputToInputIndexOffset);
        Assert.Equal("trailing-window-endpoint", diagnostics.EndpointAlignmentConvention);
        Assert.True(diagnostics.IsCausal);
        Assert.Equal(1, diagnostics.TheoreticalGroupDelaySamples);
        Assert.Equal(0.25, diagnostics.SampleInterval);
        Assert.Equal("seconds", diagnostics.SampleIntervalUnit);
        Assert.Equal("volts", diagnostics.ValueUnit);
    }

    [Fact]
    public void Smooth_PreservesSeriesPoliciesAndUsesLocalUniformOutputAxis()
    {
        SampledSeries input = new(
            [1, 3, 5, 7],
            TimeAxis.CreateUniform(4, 2.5, "ms"),
            "mV",
            MissingValuePolicy.AllowMissing,
            InfiniteValuePolicy.AllowInfinity);

        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2))
            .Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.SmoothedSeries.Axis.Count);
        Assert.Equal(2.5, result.Value.SmoothedSeries.Axis.SampleInterval);
        Assert.Equal("ms", result.Value.SmoothedSeries.Axis.SampleIntervalUnit);
        Assert.Equal("mV", result.Value.SmoothedSeries.ValueUnit);
        Assert.Equal(MissingValuePolicy.AllowMissing, result.Value.SmoothedSeries.MissingValuePolicy);
        Assert.Equal(InfiniteValuePolicy.AllowInfinity, result.Value.SmoothedSeries.InfiniteValuePolicy);
        Assert.Equal(result.Value.SmoothedSeries.Axis.SampleInterval, result.Value.ResidualSeries.Axis.SampleInterval);
        Assert.Equal(result.Value.SmoothedSeries.Axis.SampleIntervalUnit, result.Value.ResidualSeries.Axis.SampleIntervalUnit);
        Assert.Equal("mV", result.Value.ResidualSeries.ValueUnit);
        Assert.Equal(MissingValuePolicy.AllowMissing, result.Value.ResidualSeries.MissingValuePolicy);
        Assert.Equal(InfiniteValuePolicy.AllowInfinity, result.Value.ResidualSeries.InfiniteValuePolicy);
        Assert.Equal(1, result.Value.Diagnostics.FirstValidInputIndex);
        Assert.Equal(3, result.Value.Diagnostics.LastValidInputIndex);
        Assert.Equal(1, result.Value.Diagnostics.OutputToInputIndexOffset);
        Assert.Equal(0.5, result.Value.Diagnostics.TheoreticalGroupDelaySamples);
    }

    [Fact]
    public void Smooth_WindowOnePreservesAllInputBitsAndUsesSmaMetadata()
    {
        double[] values = [BitConverter.Int64BitsToDouble(long.MinValue), double.Epsilon, -double.Epsilon, double.MaxValue];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(1))
            .Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal("tensorspace.signal.smoothing.simple-moving-average.trailing", result.Value.Diagnostics.AlgorithmDescriptor.Id);
        Assert.Equal("trailing-window-endpoint", result.Value.Diagnostics.EndpointAlignmentConvention);
        Assert.Equal(0, result.Value.Diagnostics.WarmupSampleCount);
        Assert.Equal(0, result.Value.Diagnostics.OutputToInputIndexOffset);
        Assert.Equal(0, result.Value.Diagnostics.TheoreticalGroupDelaySamples);
        for (int i = 0; i < values.Length; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(input[i]), BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[i]));
            Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[i]));
        }
    }

    [Fact]
    public void Smooth_WindowEqualToInputReturnsExactlyOneCompleteWindow()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([3, 6, 9]);

        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3))
            .Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal([6d], result.Value.SmoothedSeries.Values);
        Assert.Equal([3d], result.Value.ResidualSeries.Values);
        Assert.Equal(1, result.Value.Diagnostics.OutputSampleCount);
        Assert.Equal(2, result.Value.Diagnostics.FirstValidInputIndex);
        Assert.Equal(2, result.Value.Diagnostics.LastValidInputIndex);
    }

    [Fact]
    public void Smooth_RejectsWindowLargerThanInputWithoutResult()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);

        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3))
            .Smooth(input, new NumericContext());

        AssertFailure(result, SmoothingErrorCodes.WindowExceedsInput);
    }

    [Fact]
    public void Smooth_RejectsTimestampedAndNonfiniteInputsRegardlessOfPolicies()
    {
        NumericResult<SmoothingResult> timestamped = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2))
            .Smooth(SeriesFactory.CreateTimestampedSeries([1, 2]), new NumericContext());
        AssertFailure(timestamped, SmoothingErrorCodes.InvalidAxisKind);

        foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            SampledSeries input = SeriesFactory.CreateUniformSeries([1, value, 3]);
            NumericContext permissiveContext = new(
                missingValuePolicy: MissingValuePolicy.AllowMissing,
                infiniteValuePolicy: InfiniteValuePolicy.AllowInfinity);
            NumericResult<SmoothingResult> invalid = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2))
                .Smooth(input, permissiveContext);
            AssertFailure(invalid, SmoothingErrorCodes.NonFiniteInput);
        }
    }

    [Theory]
    [MemberData(nameof(AnalyticalSequences))]
    public void Smooth_AnalyticalSequencesAgreeWithIndependentOracle(double[] values, int windowSize)
    {
        AssertMatchesOracle(values, windowSize);
    }

    public static IEnumerable<object[]> AnalyticalSequences()
    {
        yield return [new double[] { 4, 4, 4, 4, 4 }, 2];
        yield return [new double[] { -3, -3, -3, -3 }, 3];
        yield return [new double[] { 0, 2, 4, 6, 8, 10 }, 4];
        yield return [new double[] { 0, 0, 12, 0, 0 }, 3];
        yield return [new double[] { 2, 2, 2, -4, -4, -4 }, 3];
        yield return [new double[] { 1, -1, 1, -1, 1, -1 }, 2];
        yield return [new double[] { 2.5, -2.5, 2.5, -2.5, 2.5 }, 3];
        yield return [new double[] { 9 }, 1];
    }

    [Fact]
    public void Smooth_AveragesMaximumFiniteValuesWithoutIntermediateOverflow()
    {
        AssertMatchesOracle([double.MaxValue, double.MaxValue], 2);
        AssertMatchesOracle([-double.MaxValue, -double.MaxValue], 2);
        NumericResult<SmoothingResult> result = Smooth([double.MaxValue, double.MaxValue], 2);
        Assert.True(result.IsSuccess);
        Assert.Equal(BitConverter.DoubleToInt64Bits(double.MaxValue), BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[0]));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[0]));

        NumericResult<SmoothingResult> negativeResult = Smooth([-double.MaxValue, -double.MaxValue], 2);
        Assert.True(negativeResult.IsSuccess);
        Assert.Equal(BitConverter.DoubleToInt64Bits(-double.MaxValue), BitConverter.DoubleToInt64Bits(negativeResult.Value.SmoothedSeries[0]));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(negativeResult.Value.ResidualSeries[0]));
    }

    [Fact]
    public void Smooth_RoundsTiesCorrectlyAtNormalAndSubnormalBoundaries()
    {
        double minimumNormal = Math.ScaleB(1d, -1_022);
        double largestSubnormal = Math.BitDecrement(minimumNormal);

        AssertMatchesOracle([largestSubnormal, minimumNormal], 2);
        AssertMatchesOracle([Math.BitDecrement(2d), 2d], 2);
        AssertMatchesOracle([-Math.BitDecrement(2d), -2d], 2);
    }

    [Fact]
    public void Smooth_HandlesMixedScaleCancellationAndExactZeroSign()
    {
        AssertMatchesOracle([double.MaxValue, -double.MaxValue, double.Epsilon], 3);
        NumericResult<SmoothingResult> exactZero = Smooth([double.MaxValue, -double.MaxValue], 2);

        Assert.True(exactZero.IsSuccess);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(exactZero.Value.SmoothedSeries[0]));
    }

    [Fact]
    public void Smooth_PreservesNegativeZeroForNegativeNonzeroUnderflow()
    {
        NumericResult<SmoothingResult> result = Smooth([-double.Epsilon, -0d], 2);

        Assert.True(result.IsSuccess);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[0]));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[0]));
    }

    [Fact]
    public void Smooth_MatchesOracleAcrossSubnormalAndExponentBoundaries()
    {
        double[] values =
        [
            double.Epsilon,
            Math.BitIncrement(double.Epsilon),
            Math.BitDecrement(Math.ScaleB(1d, -1_022)),
            Math.ScaleB(1d, -1_022),
            Math.BitIncrement(Math.ScaleB(1d, -1_022)),
            Math.BitDecrement(1d),
            1d,
            Math.BitIncrement(1d),
            Math.BitDecrement(double.MaxValue),
            double.MaxValue,
            -double.MaxValue,
            -double.Epsilon,
        ];

        AssertMatchesOracle(values, 3);
        AssertMatchesOracle(values, 4);
    }

    [Fact]
    public void Smooth_DeterministicRandomBinary64InputsMatchEveryIndependentWindow()
    {
        Random random = new(0x71a4);
        for (int iteration = 0; iteration < 300; iteration++)
        {
            double[] values = new double[random.Next(1, 25)];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = CreateRandomFiniteDouble(random);
            }

            int windowSize = random.Next(1, values.Length + 1);
            AssertMatchesOracle(values, windowSize);
        }
    }

    [Fact]
    public void Smooth_LongRollingSequenceMatchesIndependentBeginningMiddleAndEndWindows()
    {
        const int inputCount = 100_000;
        const int windowSize = 1_000;
        double[] values = new double[inputCount];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Math.Sin(i * 0.0007) * 1e100;
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        NumericContext context = new(budget: new NumericBudget(int.MaxValue, 64, TimeSpan.FromMinutes(1)));
        NumericResult<SmoothingResult> result = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(input, context);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        foreach (int outputIndex in new[] { 0, 1, 49_000, 98_000, result.Value.SmoothedSeries.Count - 1 })
        {
            double expectedMean = ExactSmaReference.Mean(values, outputIndex, windowSize);
            double expectedResidual = values[outputIndex + windowSize - 1] - expectedMean;
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedMean), BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[outputIndex]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedResidual), BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[outputIndex]));
        }
    }

    [Fact]
    public void Smooth_FailsAtomicallyWhenEndpointResidualOverflows()
    {
        NumericResult<SmoothingResult> result = Smooth([-double.MaxValue, -double.MaxValue, double.MaxValue], 3);

        AssertFailure(result, SmoothingErrorCodes.NumericalFailure);
    }

    [Fact]
    public void Smooth_IsPrefixInvariantAndDoesNotMutateInput()
    {
        double[] prefix = [1.25, -2.5, 3.75, -4.125, 5.5];
        double[] complete = [.. prefix, 1e100, -1e100, 8.25];
        double[] modifiedFuture = [.. prefix, -1e100, 1e100, -9.5];
        double[] originalCopy = (double[])complete.Clone();
        const int windowSize = 3;

        NumericResult<SmoothingResult> first = Smooth(complete, windowSize);
        NumericResult<SmoothingResult> second = Smooth(modifiedFuture, windowSize);
        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);

        int prefixOutputCount = prefix.Length - windowSize + 1;
        for (int i = 0; i < prefixOutputCount; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(first.Value.SmoothedSeries[i]), BitConverter.DoubleToInt64Bits(second.Value.SmoothedSeries[i]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(first.Value.ResidualSeries[i]), BitConverter.DoubleToInt64Bits(second.Value.ResidualSeries[i]));
        }

        Assert.Equal(originalCopy, complete);
    }

    [Fact]
    public void Smooth_IsDeterministicAndReturnsImmutableOwnedOutputs()
    {
        double[] source = [1, 2, 3, 4, 5];
        SampledSeries input = SeriesFactory.CreateUniformSeries(source);
        SimpleMovingAverageSmoother smoother = new(new SimpleMovingAverageOptions(2));

        NumericResult<SmoothingResult> first = smoother.Smooth(input, new NumericContext());
        NumericResult<SmoothingResult> second = smoother.Smooth(input, new NumericContext());

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.SmoothedSeries.Values, second.Value.SmoothedSeries.Values);
        Assert.Equal(first.Value.ResidualSeries.Values, second.Value.ResidualSeries.Values);
        Assert.Equal(first.Value.Diagnostics.EstimatedWorkUnits, second.Value.Diagnostics.EstimatedWorkUnits);
        source[0] = 100;
        IList<double> resultValues = Assert.IsAssignableFrom<IList<double>>(first.Value.SmoothedSeries.Values);
        Assert.Throws<NotSupportedException>(() => resultValues[0] = 100);
        Assert.Equal(1d, input[0]);
    }

    [Fact]
    public void Smooth_EnforcesExactWorkAndMemoryBudgetEquality()
    {
        const int windowSize = 2;
        const int exactOutputCount = (1024 * 1024 - 2_048) / 32;
        int inputCount = exactOutputCount + windowSize - 1;
        double[] values = new double[inputCount];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        long workEstimate = SimpleMovingAverageSmoother.EstimateWorkUnits(inputCount, windowSize);
        long memoryEstimate = SimpleMovingAverageSmoother.EstimateAdditionalMemoryBytes(exactOutputCount);
        Assert.Equal(1024 * 1024, memoryEstimate);

        NumericContext exactContext = CreateContext(checked((int)workEstimate), 1);
        NumericResult<SmoothingResult> accepted = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(input, exactContext);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(workEstimate, accepted.Value.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(memoryEstimate, accepted.Value.Diagnostics.EstimatedAdditionalMemoryBytes);

        List<string> checkpoints = [];
        NumericContext insufficientContext = CreateContext(checked((int)workEstimate - 1), 1);
        NumericResult<SmoothingResult> rejected = new SimpleMovingAverageSmoother(
            new SimpleMovingAverageOptions(windowSize), checkpoints.Add)
            .Smooth(input, insufficientContext);
        AssertFailure(rejected, SmoothingErrorCodes.ResourceBudgetExceeded);
        Assert.DoesNotContain("output allocation", checkpoints);

        SampledSeries overMemoryInput = SeriesFactory.CreateUniformSeries(new double[inputCount + 1]);
        checkpoints.Clear();
        NumericResult<SmoothingResult> memoryRejected = new SimpleMovingAverageSmoother(
            new SimpleMovingAverageOptions(windowSize), checkpoints.Add)
            .Smooth(overMemoryInput, CreateContext(int.MaxValue, 1));
        AssertFailure(memoryRejected, SmoothingErrorCodes.ResourceBudgetExceeded);
        Assert.DoesNotContain("output allocation", checkpoints);
    }

    [Fact]
    public void EstimateArithmetic_IsSafeAtMaximumIntSizedInput()
    {
        long work = SimpleMovingAverageSmoother.EstimateWorkUnits(int.MaxValue, 2);
        long memory = SimpleMovingAverageSmoother.EstimateAdditionalMemoryBytes(int.MaxValue - 1);

        Assert.InRange(work, (long)int.MaxValue + 1, long.MaxValue);
        Assert.InRange(memory, (long)int.MaxValue + 1, long.MaxValue);
    }

    [Fact]
    public void Estimates_AccountForValidationUpdatesConversionResidualsAndOwnedCopies()
    {
        Assert.Equal(40, SimpleMovingAverageSmoother.EstimateWorkUnits(5, 1));
        Assert.Equal(36, SimpleMovingAverageSmoother.EstimateWorkUnits(5, 3));
        Assert.Equal(2_144, SimpleMovingAverageSmoother.EstimateAdditionalMemoryBytes(3));
    }

    [Fact]
    public void Smooth_ObservesCancellationDuringValidationInitializationUpdatesAndFinalization()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3, 4]);
        foreach (string targetPhase in new[]
        {
            "input validation",
            "output allocation",
            "output construction",
            "accumulator initialization",
            "outgoing sample removal",
            "incoming sample addition",
            "mean conversion",
            "residual calculation",
            "result construction",
            "result finalization",
        })
        {
            using CancellationTokenSource cancellation = new();
            int windowSize = targetPhase == "output construction" ? 1 : 2;
            SimpleMovingAverageSmoother smoother = new(
                new SimpleMovingAverageOptions(windowSize),
                phase =>
                {
                    if (phase == targetPhase)
                    {
                        cancellation.Cancel();
                    }
                });

            NumericResult<SmoothingResult> result = smoother.Smooth(
                input,
                new NumericContext(cancellationToken: cancellation.Token));

            AssertFailure(result, SmoothingErrorCodes.CancellationRequested);
        }
    }

    [Theory]
    [InlineData("input validation")]
    [InlineData("output construction")]
    [InlineData("accumulator initialization")]
    [InlineData("mean conversion completion")]
    [InlineData("residual calculation")]
    [InlineData("result construction")]
    [InlineData("result finalization")]
    public void Smooth_ObservesElapsedTimeAtCheckpoints(string targetPhase)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3]);
        int windowSize = targetPhase == "output construction" ? 1 : 2;
        SimpleMovingAverageSmoother smoother = new(
            new SimpleMovingAverageOptions(windowSize),
            null,
            phase => phase == targetPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext context = CreateContext(10_000, 1, TimeSpan.FromMilliseconds(10));

        NumericResult<SmoothingResult> result = smoother.Smooth(input, context);

        AssertFailure(result, SmoothingErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void Smooth_NullArgumentsThrow()
    {
        SimpleMovingAverageSmoother smoother = new(new SimpleMovingAverageOptions(1));
        SampledSeries input = SeriesFactory.CreateUniformSeries([1]);

        Assert.Throws<ArgumentNullException>(() => smoother.Smooth(null!, new NumericContext()));
        Assert.Throws<ArgumentNullException>(() => smoother.Smooth(input, null!));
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

    private static NumericResult<SmoothingResult> Smooth(double[] values, int windowSize)
    {
        return new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(SeriesFactory.CreateUniformSeries(values), new NumericContext());
    }

    private static void AssertMatchesOracle(double[] values, int windowSize)
    {
        NumericResult<SmoothingResult> result = Smooth(values, windowSize);
        double[] expectedSmoothed = new double[values.Length - windowSize + 1];
        double[] expectedResiduals = new double[expectedSmoothed.Length];
        for (int j = 0; j < expectedSmoothed.Length; j++)
        {
            expectedSmoothed[j] = ExactSmaReference.Mean(values, j, windowSize);
            expectedResiduals[j] = values[j + windowSize - 1] - expectedSmoothed[j];
        }

        if (expectedResiduals.Any(static value => !double.IsFinite(value)))
        {
            AssertFailure(result, SmoothingErrorCodes.NumericalFailure);
            return;
        }

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.Equal(expectedSmoothed.Length, result.Value.SmoothedSeries.Count);
        for (int i = 0; i < expectedSmoothed.Length; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedSmoothed[i]), BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[i]));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedResiduals[i]), BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[i]));
        }
    }

    private static NumericContext CreateContext(int maxIterations, int maxMemoryMegabytes, TimeSpan? maxWallClockTime = null)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, maxWallClockTime));
    }

    private static void AssertFailure(NumericResult<SmoothingResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out SmoothingResult? value));
        Assert.Null(value);
    }
}
