using System.Collections.Immutable;
using System.Collections.Generic;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Smoothing;

namespace TensorSpace.SignalProcessing.Tests.Analysis.Trends;

public sealed class TrendAnalyzerTests
{
    [Fact]
    public void AnalyzeGlobal_ExactLinearSignalReportsEndpointAndRegressionMetrics()
    {
        SampledSeries input = CreateSeries([1d, 3d, 5d, 7d], 0.5d, "s");

        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(input, new NumericContext());

        AssertSuccess(result);
        Assert.Equal(4, result.Value.ObservationCount);
        Assert.Equal(3, result.Value.EarliestAvailabilityIndex);
        Assert.True(result.Value.RequiresWholeRecord);
        Assert.Equal(1.5d, result.Value.FitCenterSampleIndex);
        Assert.Equal(6d, result.Value.EndpointNetChange);
        Assert.Equal(2d, result.Value.EndpointSlopePerSample);
        Assert.Equal(4d, result.Value.EndpointSlopePerInterval);
        Assert.Equal(4d, result.Value.CenteredIntercept, 10);
        Assert.Equal(2d, result.Value.RegressionSlopePerSample, 10);
        Assert.Equal(4d, result.Value.RegressionSlopePerInterval, 10);
        Assert.InRange(result.Value.ResidualRootMeanSquare, 0d, 1e-12);
        Assert.True(result.Value.CoefficientOfDetermination.TryGetValue(out double rSquared));
        Assert.Equal(1d, rSquared, 12);
        Assert.Equal("m/sample", result.Value.SlopePerSampleUnit);
        Assert.Equal("m/s", result.Value.SlopePerIntervalUnit);
        Assert.Equal(AlgorithmCapability.Fit, result.Value.AlgorithmDescriptor.Capability);
        Assert.Equal("tensorspace.signal.analysis.trends.global-linear", result.Value.AlgorithmDescriptor.Id);
        Assert.Equal(2, result.Value.FitDiagnostics.ParameterCount);
        NumericResult<LinearDetrendResult> detrended = new SignalPreprocessor().DetrendLinear(input, new NumericContext());
        Assert.True(detrended.IsSuccess, detrended.IsSuccess ? string.Empty : detrended.ErrorCode);
        Assert.Equal(result.Value.RegressionSlopePerSample, detrended.Value.Slope, 10);
        Assert.Equal(result.Value.CenteredIntercept,
            detrended.Value.Intercept + detrended.Value.Slope * result.Value.FitCenterSampleIndex, 10);
    }

    [Fact]
    public void AnalyzeGlobal_QuadraticSignalUsesExactSourceMomentsForRSquared()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([0d, 1d, 4d, 9d, 16d]),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(6d, result.Value.CenteredIntercept, 10);
        Assert.Equal(4d, result.Value.RegressionSlopePerSample, 10);
        Assert.Equal(4d, result.Value.EndpointSlopePerSample);
        Assert.Equal(80d / 87d, result.Value.CoefficientOfDetermination.Value, 12);
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            CreateSeries([0d, 1d, 4d, 9d, 16d]),
            new HarmonicFitOptions(Array.Empty<double>(), includeLinearTrend: true),
            new NumericContext()).Value;
        Assert.Equal(
            ReferenceRSquaredBits([0d, 1d, 4d, 9d, 16d], fit.ResidualSeries.Values),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    [Fact]
    public void AnalyzeGlobal_EndpointSlopeAndRegressionSlopeRemainDistinct()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([0d, 0d, 0d, 10d]),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(10d / 3d, result.Value.EndpointSlopePerSample, 14);
        Assert.Equal(3d, result.Value.RegressionSlopePerSample, 12);
        Assert.Equal(2.5d, result.Value.CenteredIntercept, 12);
        Assert.NotEqual(result.Value.EndpointSlopePerSample, result.Value.RegressionSlopePerSample);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-3.5d)]
    [InlineData(1e200)]
    public void AnalyzeGlobal_ConstantSignalHasUndefinedRSquared(double value)
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([value, value, value]),
            new NumericContext());

        AssertSuccess(result);
        if (value == 0d)
        {
            Assert.Equal(0d, result.Value.CenteredIntercept);
        }
        else
        {
            Assert.InRange(Math.Abs(result.Value.CenteredIntercept / value - 1d), 0d, 1e-14);
        }

        Assert.Equal(0d, result.Value.EndpointNetChange);
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, result.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, result.Value.CoefficientOfDetermination.ReasonCode);
    }

    [Fact]
    public void AnalyzeTrailing_UsesCompleteRightAlignedWindowsAndLocalCenters()
    {
        NumericResult<RollingTrendResult> result = new TrendAnalyzer().AnalyzeTrailing(
            CreateSeries([0d, 0d, 0d, 10d]),
            new TrailingTrendOptions(3),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(2, result.Value.OutputCount);
        Assert.Equal(2, result.Value.WarmupObservationCount);
        Assert.Equal(2, result.Value.FirstAvailabilityIndex);
        Assert.Equal(3, result.Value.LastAvailabilityIndex);
        Assert.Equal(2, result.Value.OutputToInputIndexOffset);
        Assert.Equal(1d, result.Value.EvaluationCenterOffset);
        Assert.True(result.Value.IsCausalAtRightEndpoint);
        Assert.Equal("tensorspace.signal.analysis.trends.trailing-linear", result.Value.AlgorithmDescriptor.Id);

        TrendWindowSummary first = result.Value.Windows[0];
        TrendWindowSummary second = result.Value.Windows[1];
        Assert.Equal(0, first.OutputIndex);
        Assert.Equal(0, first.InputStartIndex);
        Assert.Equal(2, first.InputEndpointIndex);
        Assert.Equal(1d, first.EvaluationCenterSampleIndex);
        Assert.Equal(2, first.EarliestAvailabilityIndex);
        Assert.Equal(0d, first.RegressionSlopePerSample, 12);
        Assert.Equal(1, second.OutputIndex);
        Assert.Equal(1, second.InputStartIndex);
        Assert.Equal(3, second.InputEndpointIndex);
        Assert.Equal(2d, second.EvaluationCenterSampleIndex);
        Assert.Equal(3, second.EarliestAvailabilityIndex);
        Assert.Equal(5d, second.RegressionSlopePerSample, 12);
        Assert.Equal(10d / 3d, second.CenteredIntercept, 10);
    }

    [Fact]
    public void AnalyzeTrailing_PrefixWindowsDoNotDependOnFutureObservations()
    {
        TrendAnalyzer analyzer = new();
        TrailingTrendOptions options = new(3);
        SampledSeries prefix = CreateSeries([1d, 4d, 2d, 7d]);
        SampledSeries extended = CreateSeries([1d, 4d, 2d, 7d, -100d]);

        NumericResult<RollingTrendResult> prefixResult = analyzer.AnalyzeTrailing(prefix, options, new NumericContext());
        NumericResult<RollingTrendResult> extendedResult = analyzer.AnalyzeTrailing(extended, options, new NumericContext());

        AssertSuccess(prefixResult);
        AssertSuccess(extendedResult);
        Assert.Equal(prefixResult.Value.OutputCount, extendedResult.Value.OutputCount - 1);
        for (int i = 0; i < prefixResult.Value.OutputCount; i++)
        {
            Assert.Equal(prefixResult.Value.Windows[i], extendedResult.Value.Windows[i]);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    public void AnalyzeTrailing_OddEvenMinimumAndFullLengthWindowsMatchStandaloneT2(int windowLength)
    {
        SampledSeries input = CreateSeries([0d, 1d, 3d, 6d, 6d, 4d, 1d, -3d], 0.25d, "s");
        NumericResult<RollingTrendResult> result = new TrendAnalyzer().AnalyzeTrailing(
            input,
            new TrailingTrendOptions(windowLength),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(input.Count - windowLength + 1, result.Value.OutputCount);
        Assert.Equal(windowLength - 1, result.Value.WarmupObservationCount);
        Assert.Equal(0, result.Value.Windows[0].InputStartIndex);
        Assert.Equal(windowLength - 1, result.Value.Windows[0].InputEndpointIndex);
        if (windowLength == input.Count)
        {
            Assert.Single(result.Value.Windows);
        }

        int[] representativeIndices = [0, result.Value.OutputCount / 2, result.Value.OutputCount - 1];
        foreach (int outputIndex in representativeIndices.Distinct())
        {
            double[] windowValues = new double[windowLength];
            for (int i = 0; i < windowLength; i++)
            {
                windowValues[i] = input[outputIndex + i];
            }

            SampledSeries windowInput = CreateSeries(windowValues, input.Axis.SampleInterval, "s");
            HarmonicFitResult fit = new HarmonicRegressor().Fit(
                windowInput,
                new HarmonicFitOptions(Array.Empty<double>(), includeLinearTrend: true),
                new NumericContext()).Value;
            TrendWindowSummary summary = result.Value.Windows[outputIndex];

            Assert.Equal(fit.InterceptAtCenter, summary.CenteredIntercept);
            Assert.Equal(fit.LinearTrendSlopePerSample!.Value, summary.RegressionSlopePerSample);
            Assert.Equal(fit.ResidualRootMeanSquare, summary.ResidualRootMeanSquare);
            if (windowValues.All(value => value == windowValues[0]))
            {
                Assert.Equal(AnalysisMetricState.MathematicallyUndefined, summary.CoefficientOfDetermination.State);
            }
            else
            {
                Assert.Equal(
                    ReferenceRSquaredBits(windowValues, fit.ResidualSeries.Values),
                    BitConverter.DoubleToInt64Bits(summary.CoefficientOfDetermination.Value));
            }
        }
    }

    [Fact]
    public void AnalyzeGlobalAndTrailing_AfterIdentityAndSmaComposeOriginalCoordinatesExplicitly()
    {
        SampledSeries original = CreateSeries([0d, 1d, 4d, 2d, 8d, 3d, 9d, 5d, 12d, 7d, 15d, 10d], 0.5d, "s");
        TrendAnalyzer analyzer = new();

        foreach (int smoothingWindow in new[] { 1, 2, 3, 5 })
        {
            ISignalSmoother smoother = smoothingWindow == 1
                ? new IdentitySmoother()
                : new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(smoothingWindow));
            SmoothingResult smoothed = smoother.Smooth(original, new NumericContext()).Value;
            int upstreamEndpointOffset = smoothed.Diagnostics.OutputToInputIndexOffset;
            Assert.Equal(smoothingWindow - 1, upstreamEndpointOffset);

            NumericResult<LinearTrendResult> global = analyzer.AnalyzeGlobal(smoothed.SmoothedSeries, new NumericContext());
            NumericResult<RollingTrendResult> trailing = analyzer.AnalyzeTrailing(
                smoothed.SmoothedSeries,
                new TrailingTrendOptions(3),
                new NumericContext());
            AssertSuccess(global);
            AssertSuccess(trailing);

            const int outputIndex = 1;
            TrendWindowSummary summary = trailing.Value.Windows[outputIndex];
            int originalEndpoint = summary.InputEndpointIndex + upstreamEndpointOffset;
            double originalCenter = summary.EvaluationCenterSampleIndex + upstreamEndpointOffset;
            Assert.Equal(outputIndex + smoothingWindow + 3 - 2, originalEndpoint);
            Assert.Equal(outputIndex + smoothingWindow - 1 + (3 - 1) / 2d, originalCenter);
            if (smoothingWindow > 1 && smoothed.Diagnostics.TheoreticalGroupDelaySamples.HasValue)
            {
                Assert.NotEqual(
                    outputIndex + smoothed.Diagnostics.TheoreticalGroupDelaySamples.Value + (3 - 1) / 2d,
                    originalCenter);
            }
        }
    }

    [Fact]
    public void AnalyzeGlobalAndTrailing_PiecewiseLinearWindowsRetainIncreasingFlatAndDecreasingSlopes()
    {
        SampledSeries input = CreateSeries([0d, 1d, 2d, 3d, 3d, 3d, 3d, 2d, 1d, 0d]);
        TrendAnalyzer analyzer = new();
        NumericResult<LinearTrendResult> global = analyzer.AnalyzeGlobal(input, new NumericContext());
        NumericResult<RollingTrendResult> rolling = analyzer.AnalyzeTrailing(
            input,
            new TrailingTrendOptions(3),
            new NumericContext());

        AssertSuccess(global);
        AssertSuccess(rolling);
        Assert.Equal(1d, rolling.Value.Windows[0].RegressionSlopePerSample, 12);
        Assert.Equal(0d, rolling.Value.Windows[4].RegressionSlopePerSample, 12);
        Assert.Equal(-1d, rolling.Value.Windows[^1].RegressionSlopePerSample, 12);
        Assert.NotEqual(rolling.Value.Windows[0].RegressionSlopePerSample, global.Value.RegressionSlopePerSample);
    }

    [Fact]
    public void AnalyzeGlobalAndTrailing_IndependentConcurrentCallsAreDeterministic()
    {
        SampledSeries input = CreateSeries([0d, 1d, 4d, 2d, 8d, 3d, 9d, 5d, 12d, 7d]);
        long[] inputBits = input.Values.Select(BitConverter.DoubleToInt64Bits).ToArray();
        TrendAnalyzer analyzer = new();
        TrailingTrendOptions options = new(4);
        NumericResult<LinearTrendResult> expectedGlobal = analyzer.AnalyzeGlobal(input, new NumericContext());
        NumericResult<RollingTrendResult> expectedTrailing = analyzer.AnalyzeTrailing(input, options, new NumericContext());
        AssertSuccess(expectedGlobal);
        AssertSuccess(expectedTrailing);
        LinearTrendResult[] concurrentGlobal = new LinearTrendResult[4];
        NumericWarning[][] concurrentGlobalWarnings = new NumericWarning[4][];
        RollingTrendResult[] concurrentTrailing = new RollingTrendResult[4];
        NumericWarning[][] concurrentTrailingWarnings = new NumericWarning[4][];

        Parallel.For(0, 8, index =>
        {
            if (index % 2 == 0)
            {
                NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(input, new NumericContext());
                AssertSuccess(result);
                concurrentGlobal[index / 2] = result.Value;
                concurrentGlobalWarnings[index / 2] = result.Warnings.ToArray();
            }
            else
            {
                NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(
                    input,
                    options,
                    new NumericContext());
                AssertSuccess(result);
                concurrentTrailing[index / 2] = result.Value;
                concurrentTrailingWarnings[index / 2] = result.Warnings.ToArray();
            }
        });

        for (int index = 0; index < concurrentGlobal.Length; index++)
        {
            AssertGlobalTrendEqual(expectedGlobal.Value, concurrentGlobal[index]);
            Assert.Equal(expectedGlobal.Warnings.Select(warning => (warning.Code, warning.Message)),
                concurrentGlobalWarnings[index].Select(warning => (warning.Code, warning.Message)));
        }

        for (int index = 0; index < concurrentTrailing.Length; index++)
        {
            AssertRollingTrendEqual(expectedTrailing.Value, concurrentTrailing[index]);
            Assert.Equal(expectedTrailing.Warnings.Select(warning => (warning.Code, warning.Message)),
                concurrentTrailingWarnings[index].Select(warning => (warning.Code, warning.Message)));
        }

        Assert.Equal(inputBits, input.Values.Select(BitConverter.DoubleToInt64Bits));
    }

    private static void AssertGlobalTrendEqual(LinearTrendResult expected, LinearTrendResult actual)
    {
        Assert.Equal(expected.AlgorithmDescriptor, actual.AlgorithmDescriptor);
        Assert.Equal(expected.FitAlgorithmDescriptor, actual.FitAlgorithmDescriptor);
        Assert.Equal(expected.ObservationCount, actual.ObservationCount);
        Assert.Equal(expected.OutputCount, actual.OutputCount);
        Assert.Equal(expected.InputAxisKind, actual.InputAxisKind);
        Assert.Equal(expected.ValueUnit, actual.ValueUnit);
        Assert.Equal(expected.SampleIntervalUnit, actual.SampleIntervalUnit);
        Assert.Equal(expected.SlopePerSampleUnit, actual.SlopePerSampleUnit);
        Assert.Equal(expected.SlopePerIntervalUnit, actual.SlopePerIntervalUnit);
        Assert.Equal(expected.SampleInterval, actual.SampleInterval);
        Assert.Equal(expected.FitCenterSampleIndex, actual.FitCenterSampleIndex);
        Assert.Equal(expected.EarliestAvailabilityIndex, actual.EarliestAvailabilityIndex);
        Assert.Equal(expected.RequiresWholeRecord, actual.RequiresWholeRecord);
        Assert.Equal(expected.EndpointNetChange, actual.EndpointNetChange);
        Assert.Equal(expected.EndpointSlopePerSample, actual.EndpointSlopePerSample, 12);
        Assert.Equal(expected.EndpointSlopePerInterval, actual.EndpointSlopePerInterval, 12);
        Assert.Equal(expected.CenteredIntercept, actual.CenteredIntercept, 12);
        Assert.Equal(expected.RegressionSlopePerSample, actual.RegressionSlopePerSample, 12);
        Assert.Equal(expected.RegressionSlopePerInterval, actual.RegressionSlopePerInterval, 12);
        Assert.Equal(expected.ResidualRootMeanSquare, actual.ResidualRootMeanSquare, 12);
        AssertMetricEqual(expected.CoefficientOfDetermination, actual.CoefficientOfDetermination);
        Assert.Equal(expected.FitDiagnostics, actual.FitDiagnostics);
        Assert.Equal(expected.WorkEstimateVersion, actual.WorkEstimateVersion);
        Assert.Equal(expected.EstimatedWorkUnits, actual.EstimatedWorkUnits);
        Assert.Equal(expected.MemoryEstimateVersion, actual.MemoryEstimateVersion);
        Assert.Equal(expected.EstimatedAdditionalMemoryBytes, actual.EstimatedAdditionalMemoryBytes);
    }

    private static void AssertRollingTrendEqual(RollingTrendResult expected, RollingTrendResult actual)
    {
        Assert.Equal(expected.AlgorithmDescriptor, actual.AlgorithmDescriptor);
        Assert.Equal(expected.FitAlgorithmDescriptor, actual.FitAlgorithmDescriptor);
        Assert.Equal(expected.InputObservationCount, actual.InputObservationCount);
        Assert.Equal(expected.WindowLength, actual.WindowLength);
        Assert.Equal(expected.OutputCount, actual.OutputCount);
        Assert.Equal(expected.WarmupObservationCount, actual.WarmupObservationCount);
        Assert.Equal(expected.FirstAvailabilityIndex, actual.FirstAvailabilityIndex);
        Assert.Equal(expected.LastAvailabilityIndex, actual.LastAvailabilityIndex);
        Assert.Equal(expected.OutputToInputIndexOffset, actual.OutputToInputIndexOffset);
        Assert.Equal(expected.EvaluationCenterOffset, actual.EvaluationCenterOffset);
        Assert.Equal(expected.ValueUnit, actual.ValueUnit);
        Assert.Equal(expected.SampleIntervalUnit, actual.SampleIntervalUnit);
        Assert.Equal(expected.SlopePerSampleUnit, actual.SlopePerSampleUnit);
        Assert.Equal(expected.SlopePerIntervalUnit, actual.SlopePerIntervalUnit);
        Assert.Equal(expected.SampleInterval, actual.SampleInterval);
        Assert.Equal(expected.IsCausalAtRightEndpoint, actual.IsCausalAtRightEndpoint);
        Assert.Equal(expected.WorkEstimateVersion, actual.WorkEstimateVersion);
        Assert.Equal(expected.EstimatedWorkUnits, actual.EstimatedWorkUnits);
        Assert.Equal(expected.MemoryEstimateVersion, actual.MemoryEstimateVersion);
        Assert.Equal(expected.EstimatedAdditionalMemoryBytes, actual.EstimatedAdditionalMemoryBytes);
        for (int i = 0; i < expected.Windows.Length; i++)
        {
            TrendWindowSummary left = expected.Windows[i];
            TrendWindowSummary right = actual.Windows[i];
            Assert.Equal(left.OutputIndex, right.OutputIndex);
            Assert.Equal(left.InputStartIndex, right.InputStartIndex);
            Assert.Equal(left.InputEndpointIndex, right.InputEndpointIndex);
            Assert.Equal(left.EvaluationCenterSampleIndex, right.EvaluationCenterSampleIndex);
            Assert.Equal(left.EarliestAvailabilityIndex, right.EarliestAvailabilityIndex);
            Assert.Equal(left.CenteredIntercept, right.CenteredIntercept, 12);
            Assert.Equal(left.RegressionSlopePerSample, right.RegressionSlopePerSample, 12);
            Assert.Equal(left.RegressionSlopePerInterval, right.RegressionSlopePerInterval, 12);
            Assert.Equal(left.ResidualRootMeanSquare, right.ResidualRootMeanSquare, 12);
            AssertMetricEqual(left.CoefficientOfDetermination, right.CoefficientOfDetermination);
            Assert.Equal(left.FitDiagnostics, right.FitDiagnostics);
        }
    }

    private static void AssertMetricEqual(AnalysisMetric expected, AnalysisMetric actual)
    {
        Assert.Equal(expected.State, actual.State);
        Assert.Equal(expected.ReasonCode, actual.ReasonCode);
        if (expected.TryGetValue(out double expectedValue))
        {
            Assert.True(actual.TryGetValue(out double actualValue));
            Assert.Equal(expectedValue, actualValue, 12);
        }
    }

    [Fact]
    public void AnalyzeGlobal_RejectsTimestampedAndNonfiniteInputs()
    {
        DateTimeOffset[] timestamps =
        [
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(1)
        ];
        SampledSeries timestamped = new([1d, 2d], TimeAxis.FromTimestamps(timestamps), "m");
        NumericResult<LinearTrendResult> timestampedResult = new TrendAnalyzer().AnalyzeGlobal(timestamped, new NumericContext());
        AssertFailure(timestampedResult, AnalysisErrorCodes.InvalidAxisKind);

        SampledSeries nonfiniteInput = new([1d, double.NaN], TimeAxis.CreateUniform(2, 1d, "s"), "m", MissingValuePolicy.AllowMissing);
        NumericResult<LinearTrendResult> nonfiniteResult = new TrendAnalyzer().AnalyzeGlobal(nonfiniteInput, new NumericContext());
        AssertFailure(nonfiniteResult, AnalysisErrorCodes.NonFiniteInput);

        foreach (double nonfinite in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            SampledSeries permissiveNonfiniteInput = new(
                [1d, nonfinite],
                TimeAxis.CreateUniform(2, 1d, "s"),
                "m",
                MissingValuePolicy.AllowMissing,
                InfiniteValuePolicy.AllowInfinity);
            AssertFailure(
                new TrendAnalyzer().AnalyzeGlobal(permissiveNonfiniteInput, new NumericContext()),
                AnalysisErrorCodes.NonFiniteInput);
            AssertFailure(
                new TrendAnalyzer().AnalyzeTrailing(permissiveNonfiniteInput, new TrailingTrendOptions(2), new NumericContext()),
                AnalysisErrorCodes.NonFiniteInput);
        }
    }

    [Fact]
    public void AnalyzeTrailing_CancellationAfterCompletedWindowFailsAtomically()
    {
        using CancellationTokenSource cancellation = new();
        TrendAnalyzer analyzer = new(
            phase =>
            {
                if (phase == "trailing window copy 1")
                {
                    cancellation.Cancel();
                }
            });

        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(
            CreateSeries([0d, 1d, 2d, 3d]),
            new TrailingTrendOptions(2),
            new NumericContext(cancellationToken: cancellation.Token));

        AssertFailure(result, AnalysisErrorCodes.CancellationRequested);
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void AnalyzeTrailing_ElapsedTimeExpiresDuringLaterWindowAtomically()
    {
        TrendAnalyzer analyzer = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == "trailing window copy 1"
                ? TimeSpan.FromMilliseconds(11)
                : TimeSpan.Zero);

        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(
            CreateSeries([0d, 1d, 2d, 3d, 4d]),
            new TrailingTrendOptions(2),
            new NumericContext(budget: new NumericBudget(10_000, 16, TimeSpan.FromMilliseconds(10))));

        AssertFailure(result, AnalysisErrorCodes.TimeBudgetExceeded);
        Assert.Contains("trailing window copy 1", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("global exact source-moment pass")]
    [InlineData("global exact residual-norm pass")]
    public void AnalyzeGlobal_ElapsedTimeExpiresDuringExactMetricPass(string expiredPhase)
    {
        TrendAnalyzer analyzer = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == expiredPhase
                ? TimeSpan.FromMilliseconds(11)
                : TimeSpan.Zero);

        NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(
            CreateSeries([0d, 1d, 3d, 2d]),
            new NumericContext(budget: new NumericBudget(10_000, 16, TimeSpan.FromMilliseconds(10))));

        AssertFailure(result, AnalysisErrorCodes.TimeBudgetExceeded);
        Assert.Contains(expiredPhase, result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void AnalyzeTrailing_NestedT2FitUsesRemainingOuterWallClockBudget()
    {
        TrendAnalyzer analyzer = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase switch
            {
                "trailing window 1 T2 fit resource reservation" => TimeSpan.FromMilliseconds(9),
                "T2 fit start for trailing window 1" => TimeSpan.FromMilliseconds(9),
                "nested T2 fit preflight" => TimeSpan.FromMilliseconds(11),
                _ => TimeSpan.Zero
            });

        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(
            CreateSeries([0d, 1d, 2d, 3d]),
            new TrailingTrendOptions(2),
            new NumericContext(budget: new NumericBudget(10_000, 16, TimeSpan.FromMilliseconds(10))));

        AssertFailure(result, HarmonicFitErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void EstimateTrailingWork_UsesSaturatingArithmetic()
    {
        long estimate = TrendResourceEstimator.EstimateTrailingWork(int.MaxValue, int.MaxValue / 2);

        Assert.Equal(long.MaxValue, estimate);
    }

    [Fact]
    public void AnalyzeGlobal_UnrepresentableRequiredNetChangeFailsAtomically()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([-double.MaxValue, 0d, 0d, 0d, 0d, 0d, 0d, 0d, 0d, double.MaxValue]),
            new NumericContext());

        AssertFailure(result, AnalysisErrorCodes.NumericalFailure);
    }

    [Fact]
    public void AnalyzeTrailing_FailingLaterWindowDoesNotPublishEarlierSummaries()
    {
        NumericResult<RollingTrendResult> result = new TrendAnalyzer().AnalyzeTrailing(
            CreateSeries([0d, 0d, double.MaxValue]),
            new TrailingTrendOptions(2),
            new NumericContext());

        Assert.False(result.TryGetValue(out RollingTrendResult? partial));
        Assert.Null(partial);
        Assert.Contains("window 1", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void ResourceEstimatesMatchApprovedVersionOneFormulas()
    {
        Assert.Equal(29L * 5 + 36, TrendResourceEstimator.EstimateGlobalWork(5));
        Assert.Equal(5L + 3L * (30L * 3 + 34), TrendResourceEstimator.EstimateTrailingWork(5, 3));
        Assert.Equal(26L * 5 + 32, TrendResourceEstimator.EstimateT2Work(5));
        Assert.Equal(8L * (12L * 5 + 196), TrendResourceEstimator.EstimateT2Memory(5));

        long expectedGlobalMemory = TrendResourceEstimator.EstimateT2Memory(5) + 4_032 + 4_096
            + 48 + (2L * ("m/sample".Length + "m/s".Length));
        Assert.Equal(expectedGlobalMemory, TrendResourceEstimator.EstimateGlobalMemory(5, 1, 1));

        long outputCount = 3;
        long expectedTrailingMemory = TrendResourceEstimator.EstimateT2Memory(3)
            + 16L * 3
            + (2L * outputCount * TrendResourceEstimator.TrendWindowSummarySizeBytes)
            + 4_032 + 4_096
            + 48 + (2L * ("m/sample".Length + "m/s".Length));
        Assert.Equal(expectedTrailingMemory, TrendResourceEstimator.EstimateTrailingMemory(5, 3,
            TrendResourceEstimator.TrendWindowSummarySizeBytes, 1, 1));

        long fitMemory = TrendResourceEstimator.EstimateT2Memory(5);
        long aggregateMemory = TrendResourceEstimator.EstimateGlobalMemory(5, 1, 1);
        Assert.Equal(1L, TrendResourceEstimator.MinimumNestedFitMemoryMegabytes(fitMemory));
        Assert.Equal(2L, TrendResourceEstimator.MinimumOuterMemoryMegabytes(aggregateMemory, fitMemory));
    }

    [Fact]
    public void NestedMemoryReservation_PublicMinimumBudgetsAreActionableAndAccepted()
    {
        SampledSeries globalInput = CreateSeries([0d, 1d, 2d]);
        long globalFit = TrendResourceEstimator.EstimateT2Memory(globalInput.Count);
        long globalAggregate = TrendResourceEstimator.EstimateGlobalMemory(
            globalInput.Count,
            globalInput.ValueUnit.Length,
            globalInput.Axis.SampleIntervalUnit!.Length);
        long globalMinimum = TrendResourceEstimator.MinimumOuterMemoryMegabytes(globalAggregate, globalFit);

        NumericResult<LinearTrendResult> globalTooSmall = new TrendAnalyzer().AnalyzeGlobal(
            globalInput,
            new NumericContext(budget: new NumericBudget(int.MaxValue, 1, null)));
        AssertFailure(globalTooSmall, AnalysisErrorCodes.ResourceBudgetExceeded);
        Assert.Contains($"at least {globalMinimum} MiB", globalTooSmall.ErrorMessage, StringComparison.Ordinal);
        AssertSuccess(new TrendAnalyzer().AnalyzeGlobal(
            globalInput,
            new NumericContext(budget: new NumericBudget(int.MaxValue, checked((int)globalMinimum), null))));

        SampledSeries rollingInput = CreateSeries([0d, 1d, 2d, 3d]);
        const int windowLength = 2;
        long rollingFit = TrendResourceEstimator.EstimateT2Memory(windowLength);
        long rollingAggregate = TrendResourceEstimator.EstimateTrailingMemory(
            rollingInput.Count,
            windowLength,
            TrendResourceEstimator.TrendWindowSummarySizeBytes,
            rollingInput.ValueUnit.Length,
            rollingInput.Axis.SampleIntervalUnit!.Length);
        long rollingMinimum = TrendResourceEstimator.MinimumOuterMemoryMegabytes(rollingAggregate, rollingFit);

        NumericResult<RollingTrendResult> rollingTooSmall = new TrendAnalyzer().AnalyzeTrailing(
            rollingInput,
            new TrailingTrendOptions(windowLength),
            new NumericContext(budget: new NumericBudget(int.MaxValue, 1, null)));
        AssertFailure(rollingTooSmall, AnalysisErrorCodes.ResourceBudgetExceeded);
        Assert.Contains($"at least {rollingMinimum} MiB", rollingTooSmall.ErrorMessage, StringComparison.Ordinal);
        AssertSuccess(new TrendAnalyzer().AnalyzeTrailing(
            rollingInput,
            new TrailingTrendOptions(windowLength),
            new NumericContext(budget: new NumericBudget(int.MaxValue, checked((int)rollingMinimum), null))));
    }

    [Fact]
    public void NestedMemoryReservation_CrossingT2WholeMiBBoundaryRequiresNextOuterMiB()
    {
        const int windowLength = 10_907;
        const long mebibyte = 1_048_576;
        long fitMemory = TrendResourceEstimator.EstimateT2Memory(windowLength);
        Assert.True(fitMemory > mebibyte);
        Assert.Equal(2L, TrendResourceEstimator.MinimumNestedFitMemoryMegabytes(fitMemory));

        double[] values = new double[windowLength];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = i;
        }

        SampledSeries input = CreateSeries(values);
        long aggregateMemory = TrendResourceEstimator.EstimateTrailingMemory(
            windowLength,
            windowLength,
            TrendResourceEstimator.TrendWindowSummarySizeBytes,
            input.ValueUnit.Length,
            input.Axis.SampleIntervalUnit!.Length);
        long minimumOuterMemory = TrendResourceEstimator.MinimumOuterMemoryMegabytes(aggregateMemory, fitMemory);
        Assert.Equal(3L, minimumOuterMemory);

        NumericResult<RollingTrendResult> belowMinimum = new TrendAnalyzer().AnalyzeTrailing(
            input,
            new TrailingTrendOptions(windowLength),
            new NumericContext(budget: new NumericBudget(int.MaxValue, checked((int)minimumOuterMemory - 1), null)));
        AssertFailure(belowMinimum, AnalysisErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("at least 3 MiB", belowMinimum.ErrorMessage, StringComparison.Ordinal);

        AssertSuccess(new TrendAnalyzer().AnalyzeTrailing(
            input,
            new TrailingTrendOptions(windowLength),
            new NumericContext(budget: new NumericBudget(int.MaxValue, checked((int)minimumOuterMemory), null))));
    }

    [Fact]
    public void AggregateWorkBudgetsArePreflighted()
    {
        SampledSeries globalInput = CreateSeries([0d, 1d, 2d, 3d]);
        long globalWork = TrendResourceEstimator.EstimateGlobalWork(globalInput.Count);
        AssertSuccess(new TrendAnalyzer().AnalyzeGlobal(
            globalInput,
            new NumericContext(budget: new NumericBudget(checked((int)globalWork), 16, null))));
        NumericResult<LinearTrendResult> global = new TrendAnalyzer().AnalyzeGlobal(
            globalInput,
            new NumericContext(budget: new NumericBudget(checked((int)globalWork - 1), 16, null)));
        AssertFailure(global, AnalysisErrorCodes.ResourceBudgetExceeded);

        SampledSeries rollingInput = CreateSeries([0d, 1d, 2d, 3d, 4d]);
        long rollingWork = TrendResourceEstimator.EstimateTrailingWork(rollingInput.Count, 3);
        AssertSuccess(new TrendAnalyzer().AnalyzeTrailing(
            rollingInput,
            new TrailingTrendOptions(3),
            new NumericContext(budget: new NumericBudget(checked((int)rollingWork), 16, null))));
        NumericResult<RollingTrendResult> rolling = new TrendAnalyzer().AnalyzeTrailing(
            rollingInput,
            new TrailingTrendOptions(3),
            new NumericContext(budget: new NumericBudget(checked((int)rollingWork - 1), 16, null)));
        AssertFailure(rolling, AnalysisErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void R2Calculator_PreservesNegativeZeroUnderflowAndUndefinedConstantState()
    {
        double large = Math.ScaleB(1d, 600);
        (AnalysisMetric negative, int negativeSign, bool negativeUnderflow) = EvaluateR2(
            [large, -large, 0d],
            [large, large, double.Epsilon]);
        Assert.Equal(-1, negativeSign);
        Assert.True(negativeUnderflow);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(negative.Value));

        (AnalysisMetric zero, int zeroSign, bool zeroUnderflow) = EvaluateR2(
            [0d, 2d * double.Epsilon],
            [double.Epsilon, double.Epsilon]);
        Assert.Equal(0, zeroSign);
        Assert.False(zeroUnderflow);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(zero.Value));

        (AnalysisMetric negativeFinite, int finiteSign, bool finiteUnderflow) = EvaluateR2(
            [0d, large],
            [large, 0d]);
        Assert.Equal(-1, finiteSign);
        Assert.False(finiteUnderflow);
        Assert.Equal(-1d, negativeFinite.Value);

        (AnalysisMetric undefined, _, _) = EvaluateR2([5d, 5d], [0d, 0d]);
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, undefined.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, undefined.ReasonCode);
    }

    private static (AnalysisMetric Metric, int NumeratorSign, bool NonzeroUnderflow) EvaluateR2(
        double[] values,
        double[] residuals)
    {
        ExactBinary64Accumulator sourceSum = new();
        ulong[] sourceSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] residualSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        for (int i = 0; i < values.Length; i++)
        {
            Assert.True(sourceSum.TryAdd(values[i]));
            Assert.True(FixedBinary64Math.TryAddSquare(sourceSquares, values[i]));
            Assert.True(FixedBinary64Math.TryAddSquare(residualSquares, residuals[i]));
        }

        ulong[] centralProduct = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] centralMoment = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] scaledResidualSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] numerator = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] conversionWorkspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.True(TrendR2Calculator.TryEvaluate(
            values.Length,
            sourceSum.Magnitude,
            sourceSum.Sign,
            sourceSquares,
            residualSquares,
            centralProduct,
            centralMoment,
            scaledResidualSquares,
            numerator,
            conversionWorkspace,
            out AnalysisMetric metric,
            out int numeratorSign,
            out bool nonzeroUnderflow));
        return (metric, numeratorSign, nonzeroUnderflow);
    }

    private static long ReferenceRSquaredBits(IReadOnlyList<double> values, IReadOnlyList<double> residuals)
    {
        BigInteger sum = BigInteger.Zero;
        BigInteger sourceSquares = BigInteger.Zero;
        BigInteger residualSquares = BigInteger.Zero;
        for (int i = 0; i < values.Count; i++)
        {
            BigInteger source = StatisticsExactReference.ToUnits(values[i]);
            BigInteger residual = StatisticsExactReference.ToUnits(residuals[i]);
            sum += source;
            sourceSquares += source * source;
            residualSquares += residual * residual;
        }

        BigInteger central = ((BigInteger)values.Count * sourceSquares) - (sum * sum);
        BigInteger numerator = central - ((BigInteger)values.Count * residualSquares);
        return RoundSignedRational(numerator, central);
    }

    private static long RoundSignedRational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator));
        }

        bool negative = numerator.Sign < 0;
        BigInteger magnitude = BigInteger.Abs(numerator);
        if (magnitude.IsZero)
        {
            return 0;
        }

        BigInteger scaledNumerator = magnitude << 1_074;
        ulong low = 0;
        ulong high = 0x7fef_ffff_ffff_ffff;
        while (low < high)
        {
            ulong distance = high - low;
            ulong middle = low + (distance / 2) + (distance & 1);
            BigInteger candidateUnits = StatisticsExactReference.ToUnits(
                BitConverter.Int64BitsToDouble(unchecked((long)middle)));
            if ((candidateUnits * denominator) <= scaledNumerator)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        BigInteger lowerUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)low)));
        BigInteger upperUnits = StatisticsExactReference.ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(low + 1))));
        BigInteger midpointTimesDenominator = (lowerUnits + upperUnits) * denominator;
        int midpointComparison = (scaledNumerator << 1).CompareTo(midpointTimesDenominator);
        ulong rounded = midpointComparison > 0 || (midpointComparison == 0 && (low & 1) != 0)
            ? low + 1
            : low;
        if (negative)
        {
            rounded |= 1UL << 63;
        }

        return unchecked((long)rounded);
    }

    private static SampledSeries CreateSeries(double[] values, double interval = 1d, string intervalUnit = "s")
    {
        return new SampledSeries(values, TimeAxis.CreateUniform(values.Length, interval, intervalUnit), "m");
    }

    private static void AssertSuccess<T>(NumericResult<T> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
    }

    private static void AssertFailure<T>(NumericResult<T> result, string errorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(errorCode, result.ErrorCode);
    }

    [Fact]
    public void AnalyzeGlobal_UnrepresentablePhysicalSlopeFailsAtomically()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([0d, 1d], double.Epsilon),
            new NumericContext());

        AssertFailure(result, AnalysisErrorCodes.NumericalFailure);
    }

    [Fact]
    public void AnalyzeGlobal_CancellationAtFinalPublicationReturnsNoResult()
    {
        using CancellationTokenSource cancellation = new();
        TrendAnalyzer analyzer = new(phase =>
        {
            if (phase == "global final publication")
            {
                cancellation.Cancel();
            }
        });

        NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(
            CreateSeries([1d, 2d, 3d]),
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(result.TryGetValue(out LinearTrendResult? value));
        Assert.Null(value);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
    }

    [Fact]
    public void AnalyzeTrailing_CancellationAtFinalPublicationReturnsNoResult()
    {
        using CancellationTokenSource cancellation = new();
        TrendAnalyzer analyzer = new(phase =>
        {
            if (phase == "trailing final publication")
            {
                cancellation.Cancel();
            }
        });

        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(
            CreateSeries([1d, 2d, 3d]),
            new TrailingTrendOptions(2),
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(result.TryGetValue(out RollingTrendResult? value));
        Assert.Null(value);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
    }

    [Fact]
    public void AnalyzeTwoSamples_UsesT2MinimumAndPreservesNoResidualDegreesWarning()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([1d, 3d]),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(2, result.Value.FitDiagnostics.ParameterCount);
        Assert.Equal(2d, result.Value.RegressionSlopePerSample, 12);
        Assert.Contains(result.Warnings,
            warning => warning.Code == HarmonicFitErrorCodes.NoResidualDegreesOfFreedomWarning);
    }

    [Fact]
    public void AnalyzeTrailing_AggregatesRepeatedT2WarningsWithFirstWindowIndex()
    {
        NumericResult<RollingTrendResult> result = new TrendAnalyzer().AnalyzeTrailing(
            CreateSeries([1d, 2d, 4d, 7d]),
            new TrailingTrendOptions(2),
            new NumericContext());

        AssertSuccess(result);
        NumericWarning warning = Assert.Single(result.Warnings,
            item => item.Code == HarmonicFitErrorCodes.NoResidualDegreesOfFreedomWarning);
        Assert.Contains("Occurred 3 times", warning.Message, StringComparison.Ordinal);
        Assert.Contains("first affected window index is 0", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnalyzeGlobal_DeterministicMixedExponentRecordMatchesBigIntegerRSquaredReference()
    {
        Random random = new(0x5eed);
        double[] values = new double[64];
        for (int i = 0; i < values.Length; i++)
        {
            int exponent = random.Next(-400, 401);
            double mantissa = (random.NextDouble() * 2d) - 1d;
            values[i] = Math.ScaleB(mantissa, exponent);
        }

        SampledSeries input = CreateSeries(values, 0.125d, "s");
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(input, new NumericContext());

        AssertSuccess(result);
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            input,
            new HarmonicFitOptions(Array.Empty<double>(), includeLinearTrend: true),
            new NumericContext()).Value;
        Assert.Equal(
            ReferenceRSquaredBits(values, fit.ResidualSeries.Values),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    [Fact]
    public void AnalyzeGlobal_EndpointMetricsMatchExactRationalBitReference()
    {
        double[] values = [-1.1d, 2.7d, 3.8d, 9.2d];
        double interval = 0.3d;
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries(values, interval),
            new NumericContext());

        AssertSuccess(result);
        BigInteger exactNetUnits = StatisticsExactReference.ToUnits(values[^1])
            - StatisticsExactReference.ToUnits(values[0]);
        Assert.Equal(
            StatisticsExactReference.RoundRationalUnits(exactNetUnits, 1, 0),
            BitConverter.DoubleToInt64Bits(result.Value.EndpointNetChange));
        Assert.Equal(
            StatisticsExactReference.RoundRationalUnits(exactNetUnits, (ulong)(values.Length - 1), 0),
            BitConverter.DoubleToInt64Bits(result.Value.EndpointSlopePerSample));
        BigInteger physicalDenominator = (values.Length - 1) * StatisticsExactReference.ToUnits(interval);
        Assert.Equal(
            RoundSignedRational(exactNetUnits, physicalDenominator),
            BitConverter.DoubleToInt64Bits(result.Value.EndpointSlopePerInterval));
    }

    [Fact]
    public void NestedFitMemoryBudget_DoesNotRoundRemainingBytesUpward()
    {
        const long mebibyte = 1_048_576;
        Assert.Equal(0, TrendResourceEstimator.NestedFitMemoryMegabytes(mebibyte - 1, 1));
        Assert.Equal(1, TrendResourceEstimator.NestedFitMemoryMegabytes(mebibyte, 1));
        Assert.Equal(1, TrendResourceEstimator.NestedFitMemoryMegabytes(2 * mebibyte - 1, 1));
        Assert.Equal(0, TrendResourceEstimator.NestedFitMemoryMegabytes(mebibyte, mebibyte + 1));
    }

    [Fact]
    public void AnalyzeGlobal_CancellationDuringNestedT2FitPropagatesT2Failure()
    {
        using CancellationTokenSource cancellation = new();
        TrendAnalyzer analyzer = new(phase =>
        {
            if (phase == "nested T2 fit preflight")
            {
                cancellation.Cancel();
            }
        });

        NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(
            CreateSeries([0d, 1d, 2d]),
            new NumericContext(cancellationToken: cancellation.Token));

        AssertFailure(result, HarmonicFitErrorCodes.CancellationRequested);
    }

    [Fact]
    public void AnalyzeGlobal_NestedT2FitReceivesRemainingWallClockBudget()
    {
        TrendAnalyzer analyzer = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == "nested T2 fit preflight"
                ? TimeSpan.FromSeconds(1)
                : TimeSpan.Zero);

        NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(
            CreateSeries([0d, 1d, 2d]),
            new NumericContext(budget: new NumericBudget(1_000, 16, TimeSpan.FromMilliseconds(10))));

        AssertFailure(result, HarmonicFitErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void AnalyzeGlobal_NonzeroEndpointSlopeUnderflowReturnsPositiveZeroAndWarns()
    {
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries([0d, 1e-300], double.MaxValue),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(1e-300, result.Value.EndpointNetChange);
        Assert.Equal(1e-300, result.Value.EndpointSlopePerSample);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.EndpointSlopePerInterval));
        Assert.Contains(result.Warnings, warning => warning.Code == AnalysisWarningCodes.NonzeroUnderflow);
    }

    [Theory]
    [InlineData(false, 0L)]
    [InlineData(true, long.MinValue)]
    public void AnalyzeGlobal_NonzeroEndpointSlopeUnderflowPreservesSignAndWarns(bool reverse, long expectedBits)
    {
        double[] values = reverse ? [1e-300, 0d] : [0d, 1e-300];
        double expectedNetChange = reverse ? -1e-300 : 1e-300;
        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(
            CreateSeries(values, double.MaxValue),
            new NumericContext());

        AssertSuccess(result);
        Assert.Equal(expectedNetChange, result.Value.EndpointNetChange);
        Assert.Equal(expectedNetChange, result.Value.EndpointSlopePerSample);
        Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(result.Value.EndpointSlopePerInterval));
        Assert.Contains(result.Warnings, warning => warning.Code == AnalysisWarningCodes.NonzeroUnderflow);
    }
}
