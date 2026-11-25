using System.Collections.Generic;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public class IdentitySmootherTests
{
    [Fact]
    public void Smooth_PreservesInputBitsAndReturnsPositiveZeroResiduals()
    {
        double[] sourceValues =
        [
            BitConverter.Int64BitsToDouble(long.MinValue),
            double.Epsilon,
            -double.Epsilon,
            double.MaxValue,
            -double.MaxValue,
        ];
        SampledSeries input = SeriesFactory.CreateUniformSeries(
            sourceValues,
            sampleInterval: 0.25,
            sampleIntervalUnit: "seconds",
            valueUnit: "volts");
        sourceValues[1] = 42;
        IdentitySmoother smoother = new();

        NumericResult<SmoothingResult> result = smoother.Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Same(input, result.Value.SmoothedSeries);
        Assert.Equal(input.Count, result.Value.SmoothedSeries.Count);
        Assert.Equal(0.25, result.Value.SmoothedSeries.Axis.SampleInterval);
        Assert.Equal("seconds", result.Value.SmoothedSeries.Axis.SampleIntervalUnit);
        Assert.Equal("volts", result.Value.SmoothedSeries.ValueUnit);
        Assert.Equal(MissingValuePolicy.AllowMissing, result.Value.ResidualSeries.MissingValuePolicy);
        Assert.Equal(InfiniteValuePolicy.AllowInfinity, result.Value.ResidualSeries.InfiniteValuePolicy);

        for (int i = 0; i < input.Count; i++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(input[i]),
                BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[i]));
            Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[i]));
        }

        Assert.Equal(BitConverter.DoubleToInt64Bits(double.Epsilon), BitConverter.DoubleToInt64Bits(input[1]));
    }

    [Fact]
    public void Smooth_SingleSamplePreservesIdentityAndReportsCompleteMetadata()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([-0.0], sampleInterval: 2.5, sampleIntervalUnit: "ms", valueUnit: "mV");
        IdentitySmoother smoother = new();

        NumericResult<SmoothingResult> result = smoother.Smooth(input, new NumericContext());

        Assert.True(result.IsSuccess);
        SmoothingDiagnostics diagnostics = result.Value.Diagnostics;
        Assert.Same(smoother.AlgorithmDescriptor, diagnostics.AlgorithmDescriptor);
        Assert.Equal("tensorspace.signal.identity", diagnostics.AlgorithmDescriptor.Id);
        Assert.Equal(new Version(1, 0, 0), diagnostics.AlgorithmDescriptor.Version);
        Assert.Equal(AlgorithmCapability.Transform, diagnostics.AlgorithmDescriptor.Capability);
        Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OptionsSchemaVersion);
        Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OutputSchemaVersion);
        Assert.Equal(1, diagnostics.InputSampleCount);
        Assert.Equal(1, diagnostics.OutputSampleCount);
        Assert.Equal(1, diagnostics.WindowSize);
        Assert.Equal(0, diagnostics.FirstValidInputIndex);
        Assert.Equal(0, diagnostics.LastValidInputIndex);
        Assert.Equal(0, diagnostics.WarmupSampleCount);
        Assert.Equal(0, diagnostics.OutputToInputIndexOffset);
        Assert.Equal("input-sample", diagnostics.EndpointAlignmentConvention);
        Assert.True(diagnostics.IsCausal);
        Assert.Equal(0, diagnostics.TheoreticalGroupDelaySamples);
        Assert.Equal(2.5, diagnostics.SampleInterval);
        Assert.Equal("ms", diagnostics.SampleIntervalUnit);
        Assert.Equal("mV", diagnostics.ValueUnit);
        Assert.Equal(1, diagnostics.WorkEstimateVersion);
        Assert.Equal(4, diagnostics.EstimatedWorkUnits);
        Assert.Equal(1, diagnostics.MemoryEstimateVersion);
        Assert.Equal(272, diagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(BitConverter.DoubleToInt64Bits(input[0]), BitConverter.DoubleToInt64Bits(result.Value.SmoothedSeries[0]));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[0]));
    }

    [Fact]
    public void Smooth_PreservesValuesForMultipleSamplesAndIsDeterministic()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1.25, -2.5, 0, 19], sampleInterval: 0.5, sampleIntervalUnit: "seconds");
        IdentitySmoother smoother = new();
        NumericContext context = new();

        NumericResult<SmoothingResult> first = smoother.Smooth(input, context);
        NumericResult<SmoothingResult> second = smoother.Smooth(input, context);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.SmoothedSeries.Values, second.Value.SmoothedSeries.Values);
        Assert.Equal(first.Value.ResidualSeries.Values, second.Value.ResidualSeries.Values);
        Assert.Equal(first.Value.Diagnostics.EstimatedWorkUnits, second.Value.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(first.Value.Diagnostics.EstimatedAdditionalMemoryBytes, second.Value.Diagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(input.Values, first.Value.SmoothedSeries.Values);
    }

    [Fact]
    public void Smooth_ResultSeriesAreImmutableAndDoNotExposeTemporaryBuffers()
    {
        double[] sourceValues = [3, 4, 5];
        SampledSeries input = SeriesFactory.CreateUniformSeries(sourceValues);
        NumericResult<SmoothingResult> result = new IdentitySmoother().Smooth(input, new NumericContext());
        Assert.True(result.IsSuccess);

        sourceValues[0] = 100;
        IList<double> residualValues = Assert.IsAssignableFrom<IList<double>>(result.Value.ResidualSeries.Values);

        Assert.Equal(3, result.Value.SmoothedSeries[0]);
        Assert.Throws<NotSupportedException>(() => residualValues[0] = 7);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.ResidualSeries[0]));
    }

    [Fact]
    public void Smooth_RejectsTimestampedAxisWithoutPublishingAResult()
    {
        SampledSeries input = SeriesFactory.CreateTimestampedSeries([1, 2, 3]);

        NumericResult<SmoothingResult> result = new IdentitySmoother().Smooth(input, new NumericContext());

        AssertFailure(result, SmoothingErrorCodes.InvalidAxisKind);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Smooth_RejectsNonFiniteValuesDespitePermissivePolicies(double invalidValue)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, invalidValue, 3]);
        NumericContext context = new(
            missingValuePolicy: MissingValuePolicy.AllowMissing,
            infiniteValuePolicy: InfiniteValuePolicy.AllowInfinity);

        NumericResult<SmoothingResult> result = new IdentitySmoother().Smooth(input, context);

        AssertFailure(result, SmoothingErrorCodes.NonFiniteInput);
    }

    [Fact]
    public void Smooth_ThrowsForNullArguments()
    {
        IdentitySmoother smoother = new();
        SampledSeries input = SeriesFactory.CreateUniformSeries([1]);

        Assert.Throws<ArgumentNullException>(() => smoother.Smooth(null!, new NumericContext()));
        Assert.Throws<ArgumentNullException>(() => smoother.Smooth(input, null!));
    }

    [Fact]
    public void Smooth_EnforcesExactWorkBudgetEquality()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);
        NumericContext exactBudget = CreateContext(maxIterations: 8, maxMemoryMegabytes: 1);
        List<string> checkpoints = [];
        IdentitySmoother smoother = new(checkpoints.Add);

        NumericResult<SmoothingResult> accepted = smoother.Smooth(input, exactBudget);
        NumericContext insufficientBudget = CreateContext(maxIterations: 7, maxMemoryMegabytes: 1);
        checkpoints.Clear();
        NumericResult<SmoothingResult> rejected = smoother.Smooth(input, insufficientBudget);

        Assert.True(accepted.IsSuccess);
        AssertFailure(rejected, SmoothingErrorCodes.ResourceBudgetExceeded);
        Assert.DoesNotContain("residual allocation", checkpoints);
    }

    [Fact]
    public void Smooth_EnforcesMemoryBudgetAtExactMiBBoundary()
    {
        double[] acceptedValues = new double[65_520];
        SampledSeries acceptedInput = SeriesFactory.CreateUniformSeries(acceptedValues);
        NumericContext budget = CreateContext(maxIterations: 300_000, maxMemoryMegabytes: 1);
        NumericResult<SmoothingResult> accepted = new IdentitySmoother().Smooth(acceptedInput, budget);

        Assert.True(accepted.IsSuccess);
        Assert.Equal(1024L * 1024, accepted.Value.Diagnostics.EstimatedAdditionalMemoryBytes);

        SampledSeries rejectedInput = SeriesFactory.CreateUniformSeries(new double[65_521]);
        NumericResult<SmoothingResult> rejected = new IdentitySmoother().Smooth(rejectedInput, budget);

        AssertFailure(rejected, SmoothingErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void Smooth_ObservesCancellationBeforeWorkAndDuringValidationAndOutputConstruction()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3]);
        CancellationTokenSource initialCancellation = new();
        initialCancellation.Cancel();

        NumericResult<SmoothingResult> initialResult = new IdentitySmoother().Smooth(
            input,
            new NumericContext(cancellationToken: initialCancellation.Token));
        AssertFailure(initialResult, SmoothingErrorCodes.CancellationRequested);

        foreach (string targetPhase in new[] { "input validation", "residual construction", "result finalization" })
        {
            using CancellationTokenSource cancellation = new();
            IdentitySmoother smoother = new(
                checkpointObserver: phase =>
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
    [InlineData("residual construction")]
    [InlineData("result construction")]
    [InlineData("result finalization")]
    public void Smooth_ObservesElapsedTimeAtExecutionCheckpoints(string targetPhase)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3]);
        IdentitySmoother smoother = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == targetPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext context = CreateContext(
            maxIterations: 100,
            maxMemoryMegabytes: 1,
            maxWallClockTime: TimeSpan.FromMilliseconds(10));

        NumericResult<SmoothingResult> result = smoother.Smooth(input, context);

        AssertFailure(result, SmoothingErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void Smooth_RejectsResourceBudgetBeforeAllocatingResidualStorage()
    {
        List<string> checkpoints = [];
        IdentitySmoother smoother = new(checkpoints.Add);
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);

        NumericResult<SmoothingResult> result = smoother.Smooth(input, CreateContext(maxIterations: 7, maxMemoryMegabytes: 1));

        AssertFailure(result, SmoothingErrorCodes.ResourceBudgetExceeded);
        Assert.DoesNotContain("residual allocation", checkpoints);
    }

    private static NumericContext CreateContext(
        int maxIterations,
        int maxMemoryMegabytes,
        TimeSpan? maxWallClockTime = null)
    {
        return new NumericContext(
            budget: new NumericBudget(maxIterations, maxMemoryMegabytes, maxWallClockTime));
    }

    private static void AssertFailure(NumericResult<SmoothingResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out SmoothingResult? value));
        Assert.Null(value);
    }
}
