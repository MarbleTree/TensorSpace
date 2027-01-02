using System;
using System.Collections.Immutable;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 (docs/T7.4-IMPLEMENTATION-PLAN.md step 1, docs/T7.4-NUMERICAL-REFERENCES.md section 6):
// the public options surface, its eager validation policy (P-1a/F164), the vocabulary shape
// (P-3/P-4/P-10) and the result carrier contract (P-8/P-9/P-11). Every fit below is produced by
// the accepted CurveRegressor, so the options are exercised through the real public path.
public class CurveFitQualityOptionsTests
{
    private readonly CurveRegressor _regressor = new();

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    // A real fit, produced by the regressor, with the consumed ObservationSet retained on demand.
    private CurveFitResult Fit(double[] xs, double[] ys, int degree, bool retainSource)
    {
        ObservationSet observations = new(xs, ys, "sample", "unit");
        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: degree, retainSource: retainSource), Context());
        if (!fit.IsSuccess)
        {
            Assert.Fail($"the fixture fit must succeed: {fit.ErrorCode} {fit.ErrorMessage}");
        }

        return fit.Value;
    }

    private ObservationSet Observations(double[] xs, double[] ys)
    {
        return new ObservationSet(xs, ys, "sample", "unit");
    }

    // ---------------------------------------------------------------- vocabulary shape

    [Fact]
    public void TheSelectionVocabularyIsFlagsWithFourMetricsAndNone()
    {
        Assert.True(typeof(CurveFitQualitySelection).GetCustomAttributes(true).Any(attribute => attribute is FlagsAttribute), "P-3: the selection carries [Flags]");
        Assert.Equal(0, (int)CurveFitQualitySelection.None);
        Assert.Equal(1, (int)CurveFitQualitySelection.SumOfResidualSquares);
        Assert.Equal(2, (int)CurveFitQualitySelection.TotalSumOfSquares);
        Assert.Equal(4, (int)CurveFitQualitySelection.CoefficientOfDetermination);
        Assert.Equal(8, (int)CurveFitQualitySelection.MeanAbsoluteError);
        Assert.Equal(15, (int)CurveFitQualitySelection.All);
        Assert.False(Enum.GetNames(typeof(CurveFitQualitySelection)).Contains("ResidualStandardError"), "U-8: the inference statistic is absent");
    }

    [Fact]
    public void TheVerificationModeHasExactlyFourMembersOrderedByDemand()
    {
        Assert.Equal(
            new[] { "NotRequested", "ConsistencyPredicate", "ReferenceIdentity", "Automatic" },
            Enum.GetNames(typeof(CurveSourceVerificationMode)));
        Assert.Equal(0, (int)CurveSourceVerificationMode.NotRequested);
        Assert.Equal(1, (int)CurveSourceVerificationMode.ConsistencyPredicate);
        Assert.Equal(2, (int)CurveSourceVerificationMode.ReferenceIdentity);
        Assert.Equal(3, (int)CurveSourceVerificationMode.Automatic);
    }

    [Fact]
    public void TheVerdictHasExactlyFourMembersAndRejectedIsNeverPublished()
    {
        Assert.Equal(
            new[] { "NotRequested", "VerifiedByRetention", "ConsistentNotVerified", "Rejected" },
            Enum.GetNames(typeof(CurveSourceVerificationVerdict)));
        Assert.Equal(0, (int)CurveSourceVerificationVerdict.NotRequested);
        Assert.Equal(1, (int)CurveSourceVerificationVerdict.VerifiedByRetention);
        Assert.Equal(2, (int)CurveSourceVerificationVerdict.ConsistentNotVerified);
        Assert.Equal(3, (int)CurveSourceVerificationVerdict.Rejected);
    }

    [Fact]
    public void TheDeclaredConversionOrderIsSseSstRsquaredMae()
    {
        Assert.Equal(
            new[]
            {
                CurveFitQualitySelection.SumOfResidualSquares,
                CurveFitQualitySelection.TotalSumOfSquares,
                CurveFitQualitySelection.CoefficientOfDetermination,
                CurveFitQualitySelection.MeanAbsoluteError,
            },
            CurveFitQualityMetricOrder.Conversions);
    }

    // ---------------------------------------------------------------- defaults

    [Fact]
    public void TheDeclaredDefaultsAreAllAndAutomatic()
    {
        CurveFitQualityOptions options = new();
        Assert.Equal(CurveFitQualitySelection.All, options.MetricSelection);
        Assert.Equal(CurveSourceVerificationMode.Automatic, options.SourceVerification);
        Assert.Equal(new CurveFitQualityOptions(CurveFitQualitySelection.All, CurveSourceVerificationMode.Automatic), options);
    }

    [Fact]
    public void TheOptionsRecordCarriesExactlyTwoReadOnlyAccessors()
    {
        Assert.Equal(2, typeof(CurveFitQualityOptions).GetProperties().Length);
        foreach (var property in typeof(CurveFitQualityOptions).GetProperties())
        {
            Assert.True(property.CanRead, "both members are readable");
            Assert.True(property.SetMethod == null, "P-1a: both members are constructor parameters, so neither has a setter");
        }
    }

    // ---------------------------------------------------------------- eager validation

    [Fact]
    public void SelectionBitsOutsideTheMaskAreRejectedEagerly()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveFitQualityOptions(metricSelection: (CurveFitQualitySelection)16));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveFitQualityOptions(metricSelection: (CurveFitQualitySelection)31));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveFitQualityOptions(metricSelection: (CurveFitQualitySelection)(-1)));
    }

    [Fact]
    public void AnUndefinedVerificationModeIsRejectedEagerly()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveFitQualityOptions(sourceVerification: (CurveSourceVerificationMode)4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveFitQualityOptions(sourceVerification: (CurveSourceVerificationMode)(-1)));
    }

    [Fact]
    public void EveryCombinationOfLegalSelectionAndModeIsAccepted()
    {
        foreach (var selection in new[] { CurveFitQualitySelection.None, CurveFitQualitySelection.SumOfResidualSquares, CurveFitQualitySelection.All })
        {
            foreach (var mode in Enum.GetValues(typeof(CurveSourceVerificationMode)))
            {
                CurveFitQualityOptions options = new(selection, (CurveSourceVerificationMode)mode);
                Assert.Equal(selection, options.MetricSelection);
                Assert.Equal((CurveSourceVerificationMode)mode, options.SourceVerification);
            }
        }
    }

    [Fact]
    public void TheEntryPointRechecksNullArgumentsBeforeAnyCheckpoint()
    {
        CurveFitQualityAnalyzer analyzer = new();
        ObservationSet observations = Observations([0d, 1d, 2d], [1d, 2d, 3d]);
        CurveFitResult fit = Fit([0d, 1d, 2d], [1d, 2d, 3d], degree: 1, retainSource: false);

        Assert.Throws<ArgumentNullException>(() => analyzer.Analyze(null!, observations, new CurveFitQualityOptions(), Context()));
        Assert.Throws<ArgumentNullException>(() => analyzer.Analyze(fit, null!, new CurveFitQualityOptions(), Context()));
        Assert.Throws<ArgumentNullException>(() => analyzer.Analyze(fit, observations, null!, Context()));
        Assert.Throws<ArgumentNullException>(() => analyzer.Analyze(fit, observations, new CurveFitQualityOptions(), null!));
    }

    // ---------------------------------------------------------------- selection semantics

    [Fact]
    public void EachMetricIsIndependentlySelectableOnThePublicPath()
    {
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: true);
        ObservationSet observations = fit.Source!;
        AnalysisMetric[] selected =
        [
            new CurveFitQualityAnalyzer().Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares), Context()).Value!.SumOfResidualSquares,
            new CurveFitQualityAnalyzer().Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares), Context()).Value!.TotalSumOfSquares,
            new CurveFitQualityAnalyzer().Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.CoefficientOfDetermination), Context()).Value!.CoefficientOfDetermination,
            new CurveFitQualityAnalyzer().Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError), Context()).Value!.MeanAbsoluteError,
        ];
        foreach (AnalysisMetric metric in selected)
        {
            Assert.Equal(AnalysisMetricState.Available, metric.State);
        }
    }

    [Fact]
    public void AnUnselectedMetricIsPublishedAsNotRequestedWithTheAcceptedReason()
    {
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: true);
        ObservationSet observations = fit.Source!;
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            observations,
            new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares),
            Context());
        Assert.True(analysis.IsSuccess, "a single-metric selection must succeed");
        CurveFitQualityResult result = analysis.Value;

        AnalysisMetric[] unselected = [result.TotalSumOfSquares, result.CoefficientOfDetermination, result.MeanAbsoluteError];
        foreach (AnalysisMetric metric in unselected)
        {
            Assert.Equal(AnalysisMetricState.NotRequested, metric.State);
            Assert.Equal(AnalysisMetricReasonCodes.NotRequested, metric.ReasonCode);
            Assert.False(metric.TryGetValue(out _));
            Assert.Throws<InvalidOperationException>(() => metric.Value);
        }

        Assert.Equal(AnalysisMetricState.Available, result.SumOfResidualSquares.State);
        Assert.True(result.SumOfResidualSquares.TryGetValue(out double sse));
        Assert.True(sse > 0, "the stored residuals of a real fit are nonzero, so SSE is strictly positive");
    }

    [Fact]
    public void TheEmptySelectionSucceedsAndRequestsNoVerification()
    {
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: true);
        ObservationSet observations = fit.Source!;
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            observations,
            new CurveFitQualityOptions(CurveFitQualitySelection.None),
            Context());
        Assert.True(analysis.IsSuccess, "the empty selection must succeed");

        Assert.Equal(AnalysisMetricState.NotRequested, analysis.Value.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, analysis.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, analysis.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricState.NotRequested, analysis.Value.MeanAbsoluteError.State);
        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, analysis.Value.SourceVerification);
        Assert.Empty(analysis.Warnings);
    }

    // ---------------------------------------------------------------- result carrier

    [Fact]
    public void TheResultEchoesTheOptionsAndTheFitIdentity()
    {
        CurveFitResult fit = Fit([0d, 1d, 2d, 3d, 4d], [1.5d, 1.5d, 2.5d, 4.5d, 5d], degree: 1, retainSource: true);
        CurveFitQualityOptions options = new(CurveFitQualitySelection.All, CurveSourceVerificationMode.Automatic);
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            fit.Source!,
            options,
            Context());
        Assert.True(analysis.IsSuccess, "the default selection on a retained source must succeed");

        Assert.Same(options, analysis.Value.Options);
        Assert.Equal(5, analysis.Value.ObservationCount);
        Assert.Equal(1, analysis.Value.Degree);
        Assert.Equal(CurveSourceVerificationVerdict.VerifiedByRetention, analysis.Value.SourceVerification);
    }

    [Fact]
    public void TheResidualRootMeanSquareIsCopiedFromTheFitAndNeverReDerived()
    {
        // P-11/N-6: RMSE is the accepted authority. It is not sqrt(SSE/N) of the published SSE.
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(),
            Context());
        Assert.True(analysis.IsSuccess, "the declared defaults must succeed");

        Assert.Equal(BitConverter.DoubleToInt64Bits(fit.ResidualRootMeanSquare), BitConverter.DoubleToInt64Bits(analysis.Value.ResidualRootMeanSquare));
        Assert.Same(fit.Diagnostics, analysis.Value.Diagnostics);

        // A constructed carrier whose stored RMSE deliberately disagrees with sqrt(SSE/N): the analysis
        // publishes the carrier's figure, never a re-derivation from the published SSE (D-17).
        CurveFitDiagnostics diagnostics = new(3, 2, 2, 1e-15, false, 0d, IllConditioningPolicy.Reject, ImmutableArray<NumericWarning>.Empty);
        CurveFitResult carrier = new(
            new CurveFitOptions(degree: 1),
            ImmutableArray.Create(new double[] { 0d, 1d, 2d }),
            "sample",
            "unit",
            ImmutableArray.Create(new double[2]),
            0d,
            1d,
            0d,
            2d,
            ImmutableArray.Create(new double[] { 0d, 0d, 0d }),
            ImmutableArray.Create(new double[] { 1d, 2d, 3d }),
            0.25,
            1,
            diagnostics,
            null,
            null);

        NumericResult<CurveFitQualityResult> published = new CurveFitQualityAnalyzer().Analyze(
            carrier,
            Observations([0d, 1d, 2d], [1d, 2d, 3d]),
            new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares),
            Context());
        if (!published.IsSuccess)
        {
            Assert.Fail($"the carrier analysis must succeed: {published.ErrorCode} {published.ErrorMessage}");
        }

        Assert.Equal(BitConverter.DoubleToInt64Bits(0.25), BitConverter.DoubleToInt64Bits(published.Value.ResidualRootMeanSquare));
        double derived = Math.Sqrt(published.Value.SumOfResidualSquares.Value / 3);
        Assert.NotEqual(BitConverter.DoubleToInt64Bits(derived), BitConverter.DoubleToInt64Bits(published.Value.ResidualRootMeanSquare));
    }

    [Fact]
    public void TheResultExposesNoSettableOrExtraPublicMembers()
    {
        string[] names = typeof(CurveFitQualityResult).GetProperties().Select(property => property.Name).OrderBy(name => name).ToArray();
        Assert.Equal(
            new[]
            {
                "CoefficientOfDetermination",
                "Degree",
                "Diagnostics",
                "MeanAbsoluteError",
                "ObservationCount",
                "Options",
                "ResidualRootMeanSquare",
                "SourceVerification",
                "SumOfResidualSquares",
                "TotalSumOfSquares",
            },
            names);
        foreach (var property in typeof(CurveFitQualityResult).GetProperties())
        {
            Assert.True(property.SetMethod == null, "the result carrier is closed: no member is settable after construction");
        }
    }

    [Fact]
    public void OptionsAreImmutableAndCompareByValue()
    {
        CurveFitQualityOptions first = new(CurveFitQualitySelection.All, CurveSourceVerificationMode.ConsistencyPredicate);
        CurveFitQualityOptions second = new(CurveFitQualitySelection.All, CurveSourceVerificationMode.ConsistencyPredicate);
        CurveFitQualityOptions different = new(CurveFitQualitySelection.SumOfResidualSquares, CurveSourceVerificationMode.ConsistencyPredicate);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, different);
        Assert.True(first.ToString().Contains("MetricSelection"), "the record printed form names both members");
    }
}
