using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.FitQuality;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Analysis;

// T2.6.2 execution, resource and compatibility contracts (T2.6-TEST-PLAN.md section 2.3).
public class FitQualityExecutionTests
{
    private static readonly FitQualityOptions _predicateAll =
        new(FitQualitySelection.All, SourceVerificationMode.ConsistencyPredicate);

    // N = 3, predicate tier (V = 1), both metrics selected (K = 2). F85/F89 inventory
    // every length-dependent metadata operation: the diagnostic interval-unit
    // whitespace validation at 6, three interval-unit comparisons at 6+6 and two
    // value-unit comparisons at 4+4, so U = 58 and
    // W_gof = 3*(3+2) + 2 + 58 + 9 = 84.
    private const int _fixtureWorkUnits = 84;

    // M_gof = 4 032 exact scratch + 4 096 fixed allowance + 50 label allowance = 8 178.
    private const long _fixtureMemoryBytes = 8_178;

    private static NumericContext Context(int maxIterations, int maxMemoryMegabytes)
    {
        return new(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static HarmonicFitResult Fit(SampledSeries source, bool retainSource)
    {
        HarmonicFitOptions options = new(
            [],
            false,
            IllConditioningPolicy.Reject,
            HarmonicSingularValueRetention.None,
            retainSource);
        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(
            source,
            options,
            Context(100_000, 16));
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        return result.Value;
    }

    private static SampledSeries Source()
    {
        return SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
    }

    [Fact]
    public void ExactWorkBudgetEqualityIsAcceptedAndOneBelowRejected()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> accepted = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(_fixtureWorkUnits, 16));

        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorCode + ": " + accepted.ErrorMessage);
        Assert.Equal((long)_fixtureWorkUnits, accepted.Value.EstimatedWorkUnits);
        Assert.Equal(1, accepted.Value.WorkEstimateVersion);
        Assert.Equal(_fixtureMemoryBytes, accepted.Value.EstimatedAdditionalMemoryBytes);
        Assert.Equal(1, accepted.Value.MemoryEstimateVersion);

        NumericResult<FitQualityResult> rejected = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(_fixtureWorkUnits - 1, 16));

        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.True(rejected.ErrorMessage.Contains("estimate v1", StringComparison.Ordinal));
    }

    [Fact]
    public void ResourcePreflightPrecedesFiniteInputValidation()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        List<string> checkpoints = [];
        FitQualityAnalyzer analyzer = new(checkpoints.Add);

        NumericResult<FitQualityResult> rejected = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            Context(_fixtureWorkUnits - 1, 16));

        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Equal(["initial preflight"], checkpoints);
        Assert.DoesNotContain("finite-input validation", checkpoints);
    }

    [Fact]
    public void MemoryEstimateStaysInsideTheSmallestPublicBudget()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> accepted = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(100_000, 1));

        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorCode + ": " + accepted.ErrorMessage);
        Assert.True(accepted.Value.EstimatedAdditionalMemoryBytes <= 1_048_576L);
    }

    [Fact]
    public void ExpiredCancellationTokenFailsBeforeAnyPublication()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
    }

    [Fact]
    public void DeadlineDuringSourceVerificationSuppressesPublication()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        List<string> checkpoints = [];
        FitQualityAnalyzer analyzer = new(
            checkpoints.Add,
            phase => phase == "source consistency predicate" ? TimeSpan.FromMinutes(1) : TimeSpan.Zero);

        NumericResult<FitQualityResult> result = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            Context(100_000, 16));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.DoesNotContain("final publication", checkpoints);
    }

    [Fact]
    public void DeadlineDuringMetricAccumulationSuppressesPublication()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        List<string> checkpoints = [];
        FitQualityAnalyzer analyzer = new(
            checkpoints.Add,
            phase => phase == "exact residual-square pass" ? TimeSpan.FromMinutes(1) : TimeSpan.Zero);

        NumericResult<FitQualityResult> result = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            Context(100_000, 16));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.DoesNotContain("final publication", checkpoints);
    }

    [Fact]
    public void DeadlineAtFinalPublicationYieldsNoReadableMetric()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        FitQualityAnalyzer analyzer = new(
            _ => { },
            phase => phase == "final publication" ? TimeSpan.FromMinutes(1) : TimeSpan.Zero);

        NumericResult<FitQualityResult> result = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            Context(100_000, 16));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.False(result.TryGetValue(out FitQualityResult? published));
        Assert.True(published is null);
    }

    [Fact]
    public void IndependentAnalysesRunConcurrentlyWithoutSharedState()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source, retainSource: true);
        FitQualityResult[] concurrent = new FitQualityResult[8];
        Parallel.For(
            0,
            concurrent.Length,
            index => concurrent[index] = new FitQualityAnalyzer().Analyze(
                source,
                fit,
                _predicateAll,
                Context(100_000, 16)).Value);

        FitQualityResult expected = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(100_000, 16)).Value;

        for (int index = 0; index < concurrent.Length; index++)
        {
            Assert.Equal(expected.TotalSumOfSquares.State, concurrent[index].TotalSumOfSquares.State);
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(expected.TotalSumOfSquares.Value),
                BitConverter.DoubleToInt64Bits(concurrent[index].TotalSumOfSquares.Value));
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(expected.CoefficientOfDetermination.Value),
                BitConverter.DoubleToInt64Bits(concurrent[index].CoefficientOfDetermination.Value));
            Assert.True(index == 0 || concurrent[index] != concurrent[0]);
        }
    }

    [Fact]
    public void SourceRetentionIsDisabledByDefaultAndLegacyFitsAreUnchanged()
    {
        SampledSeries source = Source();
        HarmonicFitOptions legacy = new([], false, IllConditioningPolicy.Reject);

        Assert.False(legacy.RetainSourceSeries);

        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(source, legacy, Context(100_000, 16));

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Null(result.Value.SourceSeries);
    }

    [Fact]
    public void RetentionDoesNotChangeFittedValuesOrDiagnostics()
    {
        SampledSeries source = Source();
        HarmonicFitOptions withoutRetention = new([], false, IllConditioningPolicy.Reject, HarmonicSingularValueRetention.None);
        HarmonicFitOptions withRetention = new([], false, IllConditioningPolicy.Reject, HarmonicSingularValueRetention.None, true);

        HarmonicFitResult plain = Fit(source, retainSource: false);
        HarmonicFitResult retained = Fit(source, retainSource: true);

        Assert.Equal(
            BitConverter.DoubleToInt64Bits(plain.ResidualRootMeanSquare),
            BitConverter.DoubleToInt64Bits(retained.ResidualRootMeanSquare));
        Assert.Equal(plain.Diagnostics.SampleCount, retained.Diagnostics.SampleCount);
        Assert.Equal(plain.Diagnostics.ParameterCount, retained.Diagnostics.ParameterCount);
        for (int index = 0; index < plain.ResidualSeries.Count; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(plain.ResidualSeries[index]),
                BitConverter.DoubleToInt64Bits(retained.ResidualSeries[index]));
        }

        Assert.True(retained.SourceSeries == source);
        Assert.True(withRetention.RetainSourceSeries);
        Assert.False(withoutRetention.RetainSourceSeries);
    }

    [Fact]
    public void DescriptiveStatisticsDefaultsDoNotRequestMeanAbsoluteValue()
    {
        SampledSeries source = Source();
        NumericResult<DescriptiveStatisticsResult> result = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            DescriptiveStatisticsOptions.All,
            Context(100_000, 16));

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.MeanAbsoluteValue.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, result.Value.MeanAbsoluteValue.ReasonCode);
    }
}
