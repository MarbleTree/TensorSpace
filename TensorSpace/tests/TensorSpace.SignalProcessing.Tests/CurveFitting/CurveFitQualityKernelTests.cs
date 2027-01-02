using System;
using System.Collections.Immutable;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 8 (docs/T7.4-IMPLEMENTATION-PLAN.md): the internal guards of the analysis kernel. A guard is
// either exercised through a constructed carrier, which is legitimate internal numerical evidence, or it
// is proven defensive because the accepted CurveFitResult constructor already rejects the state. Both
// dispositions are recorded here so the reference's GUARD-* fixtures have a C# counterpart (condition B).
public class CurveFitQualityKernelTests
{
    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static CurveFitDiagnostics Diagnostics(int count, int parameters)
    {
        return new CurveFitDiagnostics(
            count,
            parameters,
            parameters,
            1e-15,
            false,
            0d,
            IllConditioningPolicy.Reject,
            ImmutableArray<NumericWarning>.Empty);
    }

    private static CurveFitResult Carrier(
        double[] xs,
        double[] ys,
        double[] fitted,
        double[] residuals,
        int degree,
        double rootMeanSquare,
        ObservationSet? source = null)
    {
        int parameters = degree + 1;
        double[] coefficients = new double[parameters];
        return new CurveFitResult(
            new CurveFitOptions(degree: degree, retainSource: source is not null),
            ImmutableArray.Create(xs),
            "sample",
            "unit",
            ImmutableArray.Create(coefficients),
            0d,
            1d,
            LowerBound(xs),
            UpperBound(xs),
            ImmutableArray.Create(fitted),
            ImmutableArray.Create(residuals),
            rootMeanSquare,
            xs.Length - parameters,
            Diagnostics(xs.Length, parameters),
            null,
            source);
    }

    private static double LowerBound(double[] xs)
    {
        double[] finite = xs.Where(value => double.IsFinite(value)).ToArray();
        return finite.Length == 0 ? 0d : finite.Min();
    }

    private static double UpperBound(double[] xs)
    {
        double[] finite = xs.Where(value => double.IsFinite(value)).ToArray();
        return finite.Length == 0 ? 1d : finite.Max();
    }

    private static ObservationSet Observations(double[] xs, double[] ys)
    {
        return new ObservationSet(xs, ys, "sample", "unit");
    }

    private static long Bits(double value)
    {
        return BitConverter.DoubleToInt64Bits(value);
    }

    private static NumericResult<CurveFitQualityResult> Analyze(CurveFitResult fit, ObservationSet observations, CurveFitQualityOptions options)
    {
        return new CurveFitQualityAnalyzer().Analyze(fit, observations, options, Context());
    }

    // --------------------------------------------------- stored-sequence finiteness (step 7)

    [Fact]
    public void ANonFiniteStoredResidualIsRejectedForEveryMetricThatReadsResiduals()
    {
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        CurveFitResult fit = Carrier(xs, ys, ys, [double.NaN, 0d, 0d], degree: 1, 1d);
        ObservationSet observations = Observations(xs, ys);
        CurveFitQualitySelection[] readers =
            [
                CurveFitQualitySelection.SumOfResidualSquares,
                CurveFitQualitySelection.CoefficientOfDetermination,
                CurveFitQualitySelection.MeanAbsoluteError,
            ];
        foreach (var selection in readers)
        {
            NumericResult<CurveFitQualityResult> analysis = Analyze(fit, observations, new CurveFitQualityOptions(selection));
            Assert.False(analysis.IsSuccess);
            Assert.Equal(CurveFitErrorCodes.NonFiniteInput, analysis.ErrorCode);
            Assert.Contains("requires finite stored residuals; residual 0 is not finite", analysis.ErrorMessage);
        }
    }

    [Fact]
    public void TheStoredFittedValueScanRunsOnlyForTheResidualSquarePath()
    {
        // F167: the fitted-value scan belongs to the SSE/R-squared path, so a non-finite stored fitted
        // value is a hard error there and is simply never read for a mean-absolute-error request.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        CurveFitResult fit = Carrier(xs, ys, [double.PositiveInfinity, 2d, 3d], [0d, 0d, 0d], degree: 1, 1d);
        ObservationSet observations = Observations(xs, ys);

        NumericResult<CurveFitQualityResult> sse = Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares));
        Assert.False(sse.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, sse.ErrorCode);
        Assert.Contains("requires finite stored fitted values; index 0 is not finite", sse.ErrorMessage);

        NumericResult<CurveFitQualityResult> mae = Analyze(fit, observations, new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError));
        if (!mae.IsSuccess)
        {
            Assert.Fail($"the fitted scan is off-path for MAE: {mae.ErrorCode} {mae.ErrorMessage}");
        }

        Assert.Equal(Bits(0.0), Bits(mae.Value.MeanAbsoluteError.Value));
    }

    [Fact]
    public void ANonFiniteCallerObservationIsRejectedOnTheSourcePath()
    {
        // The caller's dependent values are scanned only when a source-dependent metric is selected, and
        // the scan reuses the compatibility-validation site name for its interval re-checks.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        CurveFitResult fit = Carrier(xs, ys, ys, [0d, 0d, 0d], degree: 1, 1d);
        ObservationSet poisoned = Observations(xs, [1d, double.NegativeInfinity, 3d]);

        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            poisoned,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, analysis.ErrorCode);
        Assert.Contains("requires finite observations; observation 1 is not finite", analysis.ErrorMessage);
    }

    // --------------------------------------------------- defensive guards (GUARD-* counterparts)

    [Fact]
    public void TheCarrierRejectsAMisalignedResidualSequenceSoTheAnalyzerGuardIsDefensive()
    {
        // The accepted constructor aligns the coordinate, fitted and residual sequences one-to-one, so
        // curve.residual_sequence_misaligned can only be reached by a carrier the constructor refuses.
        // That is why the reference exercises MISALIGNED-RESIDUALS as a synthetic-kernel guard.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        Assert.Throws<ArgumentException>(() => Carrier(xs, ys, ys, [0d, 0d], degree: 1, 1d));
        Assert.Throws<ArgumentException>(() => Carrier(xs, ys, [1d, 2d], [0d, 0d, 0d], degree: 1, 1d));
    }

    [Fact]
    public void TheCarrierRejectsASingletonSampleSoTheCountGuardIsDefensive()
    {
        // curve.insufficient_samples needs count < 2, and the constructor requires at least max(2, p)
        // training observations, so the analyzer's guard cannot be reached through an accepted carrier.
        Assert.Throws<ArgumentException>(() => Carrier([0d], [1d], [1d], [0d], degree: 0, 1d));
    }

    [Fact]
    public void TheCarrierRequiresItsRetainedSourceToAgreeWithTheRetentionMode()
    {
        // D-16: fit.Source is populated iff RetainSource is set, which is what makes the identity tier
        // auditable rather than inferred.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        Assert.Throws<ArgumentException>(() =>
        {
            CurveFitDiagnostics diagnostics = Diagnostics(3, 2);
            return new CurveFitResult(
                new CurveFitOptions(degree: 1, retainSource: true),
                ImmutableArray.Create(xs),
                "sample",
                "unit",
                ImmutableArray.Create(new double[2]),
                0d,
                1d,
                0d,
                2d,
                ImmutableArray.Create(ys),
                ImmutableArray.Create(new double[] { 0d, 0d, 0d }),
                1d,
                1,
                diagnostics,
                null,
                null);
        });
    }

    [Fact]
    public void TheAccumulatorCapacityArmsAreDefensiveForEveryFiniteInput()
    {
        // The accepted accumulators are proven to hold any finite binary64 sum, so an extreme magnitude
        // can only fail publication, never capacity. Both capacity reasons must be absent from the message.
        double max = double.MaxValue;
        double[] xs = [0d, 1d, 2d];
        double[] ys = [max, -max, max];
        ObservationSet source = Observations(xs, ys);
        CurveFitResult fit = Carrier(xs, ys, [0d, 0d, 0d], [max, max, max], degree: 0, max, source);

        NumericResult<CurveFitQualityResult> sse = Analyze(fit, source, new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares));
        Assert.False(sse.IsSuccess);
        Assert.Contains("(sse not representable)", sse.ErrorMessage);
        Assert.DoesNotContain("capacity", sse.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<CurveFitQualityResult> sst = Analyze(fit, source, new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares));
        Assert.False(sst.IsSuccess);
        Assert.Contains("(sst not representable)", sst.ErrorMessage);
        Assert.DoesNotContain("capacity", sst.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheMeanAbsoluteErrorOfTheLargestFiniteResidualsIsStillPublishable()
    {
        // The mean of finite values cannot exceed the largest of them, so the "mae not representable"
        // arm is defensive: the same fixture that overflows SSE publishes MAE exactly.
        double max = double.MaxValue;
        double[] xs = [0d, 1d];
        double[] ys = [max, -max];
        CurveFitResult fit = Carrier(xs, ys, [0d, 0d], [max, max], degree: 0, max);

        NumericResult<CurveFitQualityResult> mae = Analyze(fit, Observations(xs, ys), new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError));
        if (!mae.IsSuccess)
        {
            Assert.Fail($"MAE must publish at the extreme: {mae.ErrorCode} {mae.ErrorMessage}");
        }

        Assert.Equal(BitConverter.DoubleToInt64Bits(double.MaxValue), BitConverter.DoubleToInt64Bits(mae.Value.MeanAbsoluteError.Value));
    }

    [Fact]
    public void TheAnalyzerRejectsMissingArgumentsEagerly()
    {
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        CurveFitResult fit = Carrier(xs, ys, ys, [0d, 0d, 0d], degree: 1, 1d);
        ObservationSet observations = Observations(xs, ys);
        CurveFitQualityOptions options = new();

        Assert.Throws<ArgumentNullException>(() => new CurveFitQualityAnalyzer().Analyze(null!, observations, options, Context()));
        Assert.Throws<ArgumentNullException>(() => new CurveFitQualityAnalyzer().Analyze(fit, null!, options, Context()));
        Assert.Throws<ArgumentNullException>(() => new CurveFitQualityAnalyzer().Analyze(fit, observations, null!, Context()));
        Assert.Throws<ArgumentNullException>(() => new CurveFitQualityAnalyzer().Analyze(fit, observations, options, null!));
    }

    [Fact]
    public void TheResultCarrierRefusesARejectedVerdict()
    {
        // P-11: Rejected is a decision, not a publication. The internal constructor refuses it, so no
        // analysis path can hand back a success-shaped result carrying a rejection.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        CurveFitResult fit = Carrier(xs, ys, ys, [0d, 0d, 0d], degree: 1, 1d);
        CurveFitQualityOptions options = new();

        Assert.Throws<ArgumentException>(() => new CurveFitQualityResult(
            options,
            AnalysisMetric.Available(0d),
            AnalysisMetric.Available(2d),
            AnalysisMetric.Available(1d),
            AnalysisMetric.Available(0d),
            CurveSourceVerificationVerdict.Rejected,
            3,
            1,
            0d,
            fit.Diagnostics));
    }
}
