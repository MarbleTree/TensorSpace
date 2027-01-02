using System;
using System.Collections.Immutable;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 2 (docs/T7.4-IMPLEMENTATION-PLAN.md): metric selection on the genuine public path. Every
// fit below is produced by the accepted CurveRegressor, so the published metrics are the metrics of a
// real fit rather than of a hand-built carrier (condition B). Caller-determined figures - the total
// sum of squares, the count, the degree, the verdict and the warning set - are asserted bit-exactly;
// solver-determined figures are asserted against independent naive-double references, because the
// accepted solver's own residuals are not part of this surface's contract.
public class CurveFitQualityMetricTests
{
    private readonly CurveRegressor _regressor = new();

    private const double Tau = 1e-9;

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30)));
    }

    private CurveFitResult Fit(double[] xs, double[] ys, int degree, bool retainSource)
    {
        ObservationSet observations = new(xs, ys, "sample", "unit");
        NumericResult<CurveFitResult> fit = _regressor.Fit(
            observations,
            new CurveFitOptions(degree: degree, retainSource: retainSource),
            Context());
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

    // The warnings of an analysis ride on the NumericResult wrapper; the result carrier's own
    // Diagnostics member is the fit's solver-diagnostics carrier (P-11/I-8).
    private NumericResult<CurveFitQualityResult> Analyze(CurveFitResult fit, ObservationSet observations, CurveFitQualityOptions options)
    {
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            observations,
            options,
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        return analysis;
    }

    // Independent naive-double references: a different method from the exact fixed-width accumulator.
    private static double NaiveSum(double[] values)
    {
        double total = 0;
        foreach (double value in values)
        {
            total += value;
        }

        return total;
    }

    private static double NaiveSumOfSquares(double[] values)
    {
        double total = 0;
        foreach (double value in values)
        {
            total += value * value;
        }

        return total;
    }

    private static double NaiveTotalSumOfSquares(double[] values)
    {
        double mean = NaiveSum(values) / values.Length;
        double total = 0;
        foreach (double value in values)
        {
            total += (value - mean) * (value - mean);
        }

        return total;
    }

    private static double NaiveMeanAbsoluteError(double[] values)
    {
        return NaiveSum(values.Select(value => Math.Abs(value)).ToArray()) / values.Length;
    }

    private static void Close(double actual, double expected, string name)
    {
        double scale = Math.Max(Math.Abs(expected), 1.0);
        Assert.True(Math.Abs(actual - expected) <= Tau * scale, $"{name}: expected {expected} within {Tau}, got {actual}");
    }

    // The least-squares fixture: x = 0..4, y = 1.5 1.5 2.5 4.5 5, degree 1.
    private static readonly double[] _xs = [0d, 1d, 2d, 3d, 4d];
    private static readonly double[] _ys = [1.5d, 1.5d, 2.5d, 4.5d, 5d];

    [Fact]
    public void AllFourMetricsPublishOnARealFit()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> published = Analyze(fit, fit.Source!, new CurveFitQualityOptions());
        CurveFitQualityResult analysis = published.Value;

        AnalysisMetric[] metrics =
            [
                analysis.SumOfResidualSquares,
                analysis.TotalSumOfSquares,
                analysis.CoefficientOfDetermination,
                analysis.MeanAbsoluteError,
            ];
        foreach (var metric in metrics)
        {
            Assert.Equal(AnalysisMetricState.Available, metric.State);
            Assert.True(double.IsFinite(metric.Value));
            Assert.True(metric.TryGetValue(out _), "an available metric must yield its value");
        }

        double[] residuals = [.. fit.ResidualValues];
        Close(analysis.SumOfResidualSquares.Value, NaiveSumOfSquares(residuals), "SSE");
        Close(analysis.TotalSumOfSquares.Value, NaiveTotalSumOfSquares(_ys), "SST");
        Close(analysis.MeanAbsoluteError.Value, NaiveMeanAbsoluteError(residuals), "MAE");
        Close(
            analysis.CoefficientOfDetermination.Value,
            1 - NaiveSumOfSquares(residuals) / NaiveTotalSumOfSquares(_ys),
            "R2");
        Assert.Equal(CurveSourceVerificationVerdict.VerifiedByRetention, analysis.SourceVerification);
        Assert.True(published.Warnings.IsEmpty, "a consistent identity-tier fit publishes no warning");
    }

    [Fact]
    public void TheTotalSumOfSquaresIsCallerDeterminedAndBitExact()
    {
        // SST depends only on the supplied observations, so it is exact on the public path: the
        // accepted composition C = N*Q - S^2 over the exact binary64 inputs is 11 for this fixture.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityResult analysis = Analyze(fit, fit.Source!, new CurveFitQualityOptions()).Value;
        Assert.Equal(0x4026000000000000L, BitConverter.DoubleToInt64Bits(analysis.TotalSumOfSquares.Value));
        Assert.Equal(5, analysis.ObservationCount);
        Assert.Equal(1, analysis.Degree);
        Assert.Same(fit.Diagnostics, analysis.Diagnostics);
    }

    [Fact]
    public void EachMetricIsIndependentlySelectable()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);

        CurveFitQualityResult sse = Analyze(fit, fit.Source!, new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares)).Value;
        Assert.Equal(AnalysisMetricState.Available, sse.SumOfResidualSquares.State);
        (string, AnalysisMetric)[] unselected =
            [
                ("SST", sse.TotalSumOfSquares),
                ("R2", sse.CoefficientOfDetermination),
                ("MAE", sse.MeanAbsoluteError),
            ];
        foreach (var pair in unselected)
        {
            Assert.Equal(AnalysisMetricState.NotRequested, pair.Item2.State);
            Assert.Equal(AnalysisMetricReasonCodes.NotRequested, pair.Item2.ReasonCode);
            Assert.False(pair.Item2.TryGetValue(out _), $"{pair.Item1} must not yield a value when it was not selected");
        }

        CurveFitQualityResult sst = Analyze(fit, fit.Source!, new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares)).Value;
        Assert.Equal(AnalysisMetricState.Available, sst.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, sst.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, sst.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricState.NotRequested, sst.MeanAbsoluteError.State);

        CurveFitQualityResult r2 = Analyze(fit, fit.Source!, new CurveFitQualityOptions(CurveFitQualitySelection.CoefficientOfDetermination)).Value;
        Assert.Equal(AnalysisMetricState.Available, r2.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricState.NotRequested, r2.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, r2.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, r2.MeanAbsoluteError.State);

        CurveFitQualityResult mae = Analyze(fit, fit.Source!, new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError)).Value;
        Assert.Equal(AnalysisMetricState.Available, mae.MeanAbsoluteError.State);
        Assert.Equal(AnalysisMetricState.NotRequested, mae.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, mae.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, mae.CoefficientOfDetermination.State);
    }

    [Fact]
    public void AResidualOnlyPairNeedsNoSourceAtAll()
    {
        // SSE and MAE read only the fit's stored residuals, so NotRequested is a legal mode for them
        // (S-4a) and the verdict is NotRequested rather than a weakened identity claim.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        CurveFitQualityOptions options = new(CurveFitQualitySelection.SumOfResidualSquares | CurveFitQualitySelection.MeanAbsoluteError, CurveSourceVerificationMode.NotRequested);
        NumericResult<CurveFitQualityResult> published = Analyze(fit, Observations(_xs, _ys), options);
        CurveFitQualityResult analysis = published.Value;

        Assert.Equal(AnalysisMetricState.Available, analysis.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.Available, analysis.MeanAbsoluteError.State);
        Assert.Equal(AnalysisMetricState.NotRequested, analysis.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, analysis.CoefficientOfDetermination.State);
        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, analysis.SourceVerification);
        Assert.True(published.Warnings.IsEmpty);
    }

    [Fact]
    public void ASourceDependentSelectionConflictsWithNotRequestedBeforeAnyWork()
    {
        // P-12 step 2 (S-4a, F169 D-2): the conflict probe runs before the preflight checkpoint, so
        // nothing is scanned, admitted or published.
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.NotRequested),
            Context());

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceVerificationRequired, analysis.ErrorCode);
        Assert.True(visited.Count == 0, "the conflict probe precedes the preflight checkpoint");
        Assert.True(analysis.Warnings.IsEmpty, "a validation-stage failure publishes no warning (P-17a)");
    }

    [Fact]
    public void TheConversionOrderPublishesTheFirstUnrepresentableMetric()
    {
        // N-11/N-12a: SSE, SST, R-squared, MAE. The huge fixture makes every source and residual
        // figure unrepresentable, so each selection isolates one reason, and the pair shows the order.
        CurveFitResult fit = Fit([0d, 1d, 2d], [1e300, -1e300, 1e300], degree: 0, retainSource: true);
        CurveFitQualityAnalyzer analyzer = new();

        NumericResult<CurveFitQualityResult> all = analyzer.Analyze(fit, fit.Source!, new CurveFitQualityOptions(), Context());
        Assert.False(all.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NumericalFailure, all.ErrorCode);
        Assert.Contains("(sse not representable)", all.ErrorMessage);

        NumericResult<CurveFitQualityResult> sst = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares),
            Context());
        Assert.False(sst.IsSuccess);
        Assert.Contains("(sst not representable)", sst.ErrorMessage);

        NumericResult<CurveFitQualityResult> sstAndR2 = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares | CurveFitQualitySelection.CoefficientOfDetermination),
            Context());
        Assert.False(sstAndR2.IsSuccess);
        Assert.Contains("(sst not representable)", sstAndR2.ErrorMessage);
        Assert.DoesNotContain("r-squared", sstAndR2.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void R2IsScaleInvariantWhereSseAndSstOverflow()
    {
        // R-squared is a ratio of two exact integers, so it survives a 1e300 scaling that aborts the
        // SSE and SST conversions. The two fixtures differ only by scale, so the published figures
        // must agree to the tolerance of the solver's own residuals.
        CurveFitResult huge = Fit([0d, 1d, 2d], [1e300, -1e300, 1e300], degree: 0, retainSource: true);
        CurveFitResult small = Fit([0d, 1d, 2d], [1d, -1d, 1d], degree: 0, retainSource: true);
        CurveFitQualityOptions r2Only = new(CurveFitQualitySelection.CoefficientOfDetermination);

        CurveFitQualityResult hugeAnalysis = Analyze(huge, huge.Source!, r2Only).Value;
        CurveFitQualityResult smallAnalysis = Analyze(small, small.Source!, r2Only).Value;

        Assert.Equal(AnalysisMetricState.Available, hugeAnalysis.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricState.Available, smallAnalysis.CoefficientOfDetermination.State);
        Close(hugeAnalysis.CoefficientOfDetermination.Value, smallAnalysis.CoefficientOfDetermination.Value, "scale-invariant R2");
    }

    [Fact]
    public void ANegativeR2IsRetainedWithoutClampingAndWarns()
    {
        // N-10: a degree-0 fit whose mean overshoots can leave the exact R-squared numerator negative.
        // The value is published as-is, never clamped to zero, with curve.r_squared_below_zero.
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: true);
        NumericResult<CurveFitQualityResult> published = Analyze(fit, fit.Source!, new CurveFitQualityOptions());
        CurveFitQualityResult analysis = published.Value;

        Assert.Equal(AnalysisMetricState.Available, analysis.CoefficientOfDetermination.State);
        Assert.True(analysis.CoefficientOfDetermination.Value < 0.0, "the negative figure is retained, not clamped");
        Assert.Equal(
            new[] { CurveModelErrorCodes.RSquaredBelowZero },
            published.Warnings.Select(warning => warning.Code).ToArray());
        Assert.Equal(0x4020000000000000L, BitConverter.DoubleToInt64Bits(analysis.TotalSumOfSquares.Value));
    }

    [Fact]
    public void R2IsMathematicallyUndefinedForConstantObservations()
    {
        // N-8: C is exactly zero precisely when every observation equals every other, so SST publishes
        // exactly +0.0 and R-squared is undefined rather than a division by zero.
        CurveFitResult fit = Fit([0d, 1d, 2d], [3d, 3d, 3d], degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> published = Analyze(fit, fit.Source!, new CurveFitQualityOptions());
        CurveFitQualityResult analysis = published.Value;

        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(analysis.TotalSumOfSquares.Value));
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, analysis.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, analysis.CoefficientOfDetermination.ReasonCode);
        Assert.False(analysis.CoefficientOfDetermination.TryGetValue(out _));
        Assert.True(published.Warnings.IsEmpty, "an undefined metric is not a warning condition");
    }

    [Fact]
    public void TheMaeDenominatorIsTheFitCountAndNeverTheCallerCount()
    {
        // F169 D-1: fit.Count is the single denominator authority. A five-observation fit analysed
        // against a three-observation caller still divides by five, because no source-dependent metric
        // was selected and so no count comparison applies.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityResult analysis = Analyze(fit, Observations([0d, 1d, 2d], [1d, 2d, 3d]), new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError)).Value;

        double[] residuals = [.. fit.ResidualValues];
        Assert.Equal(5, analysis.ObservationCount);
        Close(analysis.MeanAbsoluteError.Value, NaiveMeanAbsoluteError(residuals), "MAE over the fit count");
        Assert.True(
            Math.Abs(analysis.MeanAbsoluteError.Value - NaiveSum(residuals.Select(r => Math.Abs(r)).ToArray()) / 3) > Tau,
            "the caller's three observations must not be the denominator");
    }

    [Fact]
    public void ASingletonCallerIsAcceptedWhenNothingIsSelected()
    {
        // F169 D-1 companion: the count guard is selection-dependent, so a caller whose count disagrees
        // is harmless when no metric is requested at all.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityResult analysis = Analyze(fit, Observations([0d], [1d]), new CurveFitQualityOptions(CurveFitQualitySelection.None)).Value;

        Assert.Equal(CurveFitQualitySelection.None, analysis.Options.MetricSelection);
        AnalysisMetric[] metrics =
            [
                analysis.SumOfResidualSquares,
                analysis.TotalSumOfSquares,
                analysis.CoefficientOfDetermination,
                analysis.MeanAbsoluteError,
            ];
        foreach (var metric in metrics)
        {
            Assert.Equal(AnalysisMetricState.NotRequested, metric.State);
            Assert.Equal(AnalysisMetricReasonCodes.NotRequested, metric.ReasonCode);
        }

        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, analysis.SourceVerification);
        Assert.Equal(5, analysis.ObservationCount);
    }

    [Fact]
    public void ASourceDependentSelectionRejectsACallerWhoseCountDisagrees()
    {
        // F169 D-1: the count comparison is step 6 and runs before any observation is read.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            Observations([0d, 1d, 2d], [1d, 2d, 3d]),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares),
            Context());

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("count 3 does not match the fit count 5", analysis.ErrorMessage);
        Assert.True(analysis.Warnings.IsEmpty);
    }

    [Fact]
    public void TheWarningSetIsCanonicallyOrderedOnEveryPath()
    {
        // P-17c: source identity, then R-squared sign, then underflow. The tiny fixture produces all
        // three at once under the predicate tier.
        CurveFitResult fit = Fit([0d, 1d, 2d], [1e-300, -1e-300, 1e-300], degree: 0, retainSource: true);
        NumericResult<CurveFitQualityResult> published = new CurveFitQualityAnalyzer().Analyze(
            fit,
            Observations([0d, 1d, 2d], [1e-300, -1e-300, 1e-300]),
            new CurveFitQualityOptions(CurveFitQualitySelection.All, CurveSourceVerificationMode.ConsistencyPredicate),
            Context());
        if (!published.IsSuccess)
        {
            Assert.Fail($"the predicate-tier analysis must succeed: {published.ErrorCode} {published.ErrorMessage}");
        }

        Assert.Equal(
            new[]
            {
                CurveModelErrorCodes.SourceIdentityUnverified,
                CurveModelErrorCodes.RSquaredBelowZero,
                CurveModelErrorCodes.NonzeroUnderflow,
            },
            published.Warnings.Select(warning => warning.Code).ToArray());
        Assert.Equal(CurveSourceVerificationVerdict.ConsistentNotVerified, published.Value.SourceVerification);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(published.Value.SumOfResidualSquares.Value));
    }

    [Fact]
    public void AnAvailableMetricIsStableAndUnselectedMetricsCarryNoValue()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityResult analysis = Analyze(fit, fit.Source!, new CurveFitQualityOptions(CurveFitQualitySelection.All ^ CurveFitQualitySelection.MeanAbsoluteError)).Value;

        Assert.Equal(AnalysisMetricState.NotRequested, analysis.MeanAbsoluteError.State);
        Assert.Equal(AnalysisMetricState.Available, analysis.SumOfResidualSquares.State);
        Assert.Equal(AnalysisMetricState.Available, analysis.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.Available, analysis.CoefficientOfDetermination.State);

        double first = analysis.SumOfResidualSquares.Value;
        double second = analysis.SumOfResidualSquares.Value;
        Assert.Equal(BitConverter.DoubleToInt64Bits(first), BitConverter.DoubleToInt64Bits(second));
    }
}
