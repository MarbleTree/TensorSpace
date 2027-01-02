using System;
using System.Collections.Immutable;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 3 (docs/T7.4-IMPLEMENTATION-PLAN.md): the exact numerical kernel. These fixtures are
// synthetic-kernel evidence: the carriers are constructed at scales and with residual sequences the
// accepted regressor does not produce, which is exactly what condition B requires for extreme-value
// arithmetic. Each fixture mirrors a synthetic-kernel fixture of the independent reference
// (scripts/t7-4-cp0-numerical-reference.py), so the published figures are the reference's figures.
public class CurveFitQualityExtremeTests
{
    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30)));
    }

    // A constructed carrier that satisfies every accepted CurveFitResult invariant, so the analysis
    // consumes it through the same internal constructor the accepted fit path uses.
    private static CurveFitResult Synthetic(double[] xs, double[] ys, double[] fitted, double[] residuals, int degree, double rootMeanSquare)
    {
        int count = xs.Length;
        int parameters = degree + 1;
        CurveFitDiagnostics diagnostics = new(
            count,
            parameters,
            parameters,
            1e-15,
            false,
            0d,
            IllConditioningPolicy.Reject,
            ImmutableArray<NumericWarning>.Empty);
        double[] coefficients = new double[parameters];

        return new CurveFitResult(
            new CurveFitOptions(degree: degree),
            ImmutableArray.Create(xs),
            "sample",
            "unit",
            ImmutableArray.Create(coefficients),
            0d,
            1d,
            xs.Min(),
            xs.Max(),
            ImmutableArray.Create(fitted),
            ImmutableArray.Create(residuals),
            rootMeanSquare,
            count - parameters,
            diagnostics,
            null,
            null);
    }

    private static ObservationSet Observations(double[] xs, double[] ys)
    {
        return new ObservationSet(xs, ys, "sample", "unit");
    }

    private static NumericResult<CurveFitQualityResult> Analyze(CurveFitResult fit, double[] xs, double[] ys, CurveFitQualityOptions options)
    {
        return new CurveFitQualityAnalyzer().Analyze(fit, Observations(xs, ys), options, Context());
    }

    private static long Bits(double value)
    {
        return BitConverter.DoubleToInt64Bits(value);
    }

    private static string[] Codes(NumericResult<CurveFitQualityResult> analysis)
    {
        return analysis.Warnings.Select(warning => warning.Code).ToArray();
    }

    // ------------------------------------------------------------- exact dyadic arithmetic

    [Fact]
    public void ExactDyadicResidualsPublishExactlyTheirRationalFigures()
    {
        // residuals 1/2, -1/4, 1/8 over observations 1, 2, 3: SSE = 21/64, SST = 2, R2 = 1 - 3*(21/64)/2
        // = 0.8359375, MAE = (7/8)/3. Every figure is the correctly rounded value of an exact rational.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        double[] fitted = [0.5d, 2.25d, 2.875d];
        double[] residuals = [0.5d, -0.25d, 0.125d];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Sqrt(21.0 / 64.0 / 3.0));

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the exact fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(0.328125), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(2.0), Bits(analysis.Value.TotalSumOfSquares.Value));
        Assert.Equal(Bits(0.8359375), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.Equal(Bits(0.875 / 3), Bits(analysis.Value.MeanAbsoluteError.Value));
        Assert.Equal(CurveSourceVerificationVerdict.ConsistentNotVerified, analysis.Value.SourceVerification);
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, Codes(analysis));
    }

    [Fact]
    public void ZeroResidualsPublishPositiveZeroWithoutAnUnderflowWarning()
    {
        // The exact accumulators are exactly zero, so the published zero is exact rather than rounded:
        // no curve.nonzero_underflow, and a sum of squares never carries a sign bit.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [1d, 2d, 3d];
        double[] residuals = [0d, 0d, 0d];
        CurveFitResult fit = Synthetic(xs, ys, ys, residuals, degree: 1, 0d);

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the zero-residual fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(0.0), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(0.0), Bits(analysis.Value.MeanAbsoluteError.Value));
        Assert.Equal(Bits(1.0), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, Codes(analysis));
    }

    [Fact]
    public void AConstantObservationSetMakesR2UndefinedAndSSTExactlyZero()
    {
        // N-8: C is exactly zero precisely when every observation equals every other.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [5d, 5d, 5d];
        double[] fitted = [4d, 7d, 4d];
        double[] residuals = [1d, -2d, 1d];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Sqrt(6.0 / 3.0));

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the constant fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(0.0), Bits(analysis.Value.TotalSumOfSquares.Value));
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, analysis.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, analysis.Value.CoefficientOfDetermination.ReasonCode);
        Assert.Equal(Bits(6.0), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(4.0 / 3.0), Bits(analysis.Value.MeanAbsoluteError.Value));
    }

    [Fact]
    public void ANegativeRationalIsPublishedWithoutClamping()
    {
        // residuals 3, 0, 3 over observations 2, 4, 6: C = 24, N*B = 54, so R2 = -30/24 = -1.25 exactly.
        double[] xs = [0d, 1d, 2d];
        double[] ys = [2d, 4d, 6d];
        double[] fitted = [-1d, 4d, 3d];
        double[] residuals = [3d, 0d, 3d];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Sqrt(18.0 / 3.0));

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the negative-R2 fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(-1.25), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.Equal(Bits(18.0), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(8.0), Bits(analysis.Value.TotalSumOfSquares.Value));
        Assert.Equal(Bits(2.0), Bits(analysis.Value.MeanAbsoluteError.Value));
        Assert.Equal(
            new[] { CurveModelErrorCodes.SourceIdentityUnverified, CurveModelErrorCodes.RSquaredBelowZero },
            Codes(analysis));
    }

    // ------------------------------------------------------------- overflow (EXTREME-*)

    private static readonly double _scale = Math.Pow(2, 971);
    private static readonly double _peak = (Math.Pow(2, 53) - 1) * Math.Pow(2, 971);
    private static readonly double _peakFitted = (Math.Pow(2, 53) - 2) * Math.Pow(2, 971);

    private static CurveFitResult ExtremeCarrier()
    {
        double[] xs = [0d, 1d, 2d];
        double[] ys = [_peak, _peak, -_peak];
        double[] fitted = [_peak, _peakFitted, -_peak];
        double[] residuals = [0d, _scale, 0d];
        return Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Pow(2, 971) / Math.Sqrt(3));
    }

    [Fact]
    public void MAEIsRepresentableWhileTheMomentsOverflow()
    {
        // The reference EXTREME fixture: observations (2^53-1)*2^971, one fitted value one scale-ulp
        // below, residuals 0, 2^971, 0. MAE = 2^971/3 is representable; SSE = 2^1942 and
        // SST = (8/3)*(2^53-1)^2*2^1942 are not.
        CurveFitResult fit = ExtremeCarrier();
        double[] xs = [0d, 1d, 2d];
        double[] ys = [_peak, _peak, -_peak];

        NumericResult<CurveFitQualityResult> mae = Analyze(fit, xs, ys, new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError));
        if (!mae.IsSuccess)
        {
            Assert.Fail($"MAE must be publishable at this scale: {mae.ErrorCode} {mae.ErrorMessage}");
        }

        Assert.Equal(Bits(Math.Pow(2, 971) / 3), Bits(mae.Value.MeanAbsoluteError.Value));
        Assert.True(mae.Warnings.IsEmpty, "a residual-only selection verifies nothing and warns nothing");
    }

    [Fact]
    public void TheFirstUnrepresentableMetricAbortsTheWholePublication()
    {
        CurveFitResult fit = ExtremeCarrier();
        double[] xs = [0d, 1d, 2d];
        double[] ys = [_peak, _peak, -_peak];

        NumericResult<CurveFitQualityResult> sse = Analyze(fit, xs, ys, new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares));
        Assert.False(sse.IsSuccess);
        Assert.Contains("(sse not representable)", sse.ErrorMessage);
        Assert.True(sse.Warnings.IsEmpty, "a residual-only selection never pays the verification tier");

        NumericResult<CurveFitQualityResult> sst = Analyze(fit, xs, ys, new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares));
        Assert.False(sst.IsSuccess);
        Assert.Contains("(sst not representable)", sst.ErrorMessage);
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, Codes(sst));

        NumericResult<CurveFitQualityResult> all = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        Assert.False(all.IsSuccess);
        Assert.Contains("(sse not representable)", all.ErrorMessage);
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, Codes(all));
    }

    [Fact]
    public void R2IsPublishableWhereBothSumsOverflow()
    {
        // EXTREME-R2-ONLY: R2 = 1 - 3/(8*(2^53-1)^2) is a difference of about 2^-109 below one, so it
        // rounds to exactly one while SSE and SST are unrepresentable.
        CurveFitResult fit = ExtremeCarrier();
        double[] xs = [0d, 1d, 2d];
        double[] ys = [_peak, _peak, -_peak];

        NumericResult<CurveFitQualityResult> r2 = Analyze(fit, xs, ys, new CurveFitQualityOptions(CurveFitQualitySelection.CoefficientOfDetermination));
        if (!r2.IsSuccess)
        {
            Assert.Fail($"R-squared must be publishable at this scale: {r2.ErrorCode} {r2.ErrorMessage}");
        }

        Assert.Equal(Bits(1.0), Bits(r2.Value.CoefficientOfDetermination.Value));
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, Codes(r2));
    }

    // ------------------------------------------------------------- underflow (SUBNORMAL-*)

    [Fact]
    public void SubnormalFixturesUnderflowTheSumsButNotTheRatio()
    {
        // SUBNORMAL-RESIDUALS: u = 2^-1074. SSE = 5*2^-2148 and SST = 2^-2147 are below the smallest
        // positive binary64, so both publish zero with the underflow warning; R2 = -3/2 and MAE = u
        // survive. The warning order is the canonical P-17 order, not the order they were established.
        double u = BitConverter.Int64BitsToDouble(1);
        double[] xs = [0d, 1d, 2d];
        double[] ys = [u, 2 * u, 3 * u];
        double[] fitted = [2 * u, 2 * u, 5 * u];
        double[] residuals = [-u, 0d, -2 * u];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Sqrt(5.0) * u);

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the subnormal fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(0.0), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(0.0), Bits(analysis.Value.TotalSumOfSquares.Value));
        Assert.Equal(Bits(-1.5), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.Equal(Bits(u), Bits(analysis.Value.MeanAbsoluteError.Value));
        Assert.Equal(
            new[]
            {
                CurveModelErrorCodes.SourceIdentityUnverified,
                CurveModelErrorCodes.RSquaredBelowZero,
                CurveModelErrorCodes.NonzeroUnderflow,
            },
            Codes(analysis));
    }

    [Fact]
    public void ANonzeroMeanAbsoluteErrorCanRoundToZeroAndBeFlagged()
    {
        // residuals u, 0, 0: the exact MAE is u/3, which is nearer zero than the minimum subnormal, so
        // zero is published and curve.nonzero_underflow says the figure was not really zero.
        double u = BitConverter.Int64BitsToDouble(1);
        double[] xs = [0d, 1d, 2d];
        double[] ys = [u, 0d, 0d];
        double[] fitted = [0d, 0d, 0d];
        double[] residuals = [u, 0d, 0d];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, u);

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError));
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the MAE underflow fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(0.0), Bits(analysis.Value.MeanAbsoluteError.Value));
        Assert.Equal(new[] { CurveModelErrorCodes.NonzeroUnderflow }, Codes(analysis));
    }

    [Fact]
    public void ANegativeRationalThatRoundsToZeroKeepsItsSignBit()
    {
        // SIGNED-ZERO-R2-UNDERFLOW (F166): observations -1, 0, 1 with fitted -2, -u, 0 and residuals
        // 1, u, 1. C = 6*2^2148 and N*B = 6*2^2148 + 3, so the exact R-squared is -2^-2149: nonzero,
        // negative, and below half a subnormal. The published zero keeps the sign bit and both warnings
        // are attached in the canonical order.
        double u = BitConverter.Int64BitsToDouble(1);
        double[] xs = [0d, 1d, 2d];
        double[] ys = [-1d, 0d, 1d];
        double[] fitted = [-2d, -u, 0d];
        double[] residuals = [1d, u, 1d];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, Math.Sqrt(2.0 / 3.0));

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the signed-zero fixture must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(Bits(-0.0), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.NotEqual(Bits(0.0), Bits(analysis.Value.CoefficientOfDetermination.Value));
        Assert.Equal(Bits(2.0), Bits(analysis.Value.SumOfResidualSquares.Value));
        Assert.Equal(Bits(2.0), Bits(analysis.Value.TotalSumOfSquares.Value));
        Assert.True(analysis.Value.CoefficientOfDetermination.Value == 0.0, "a signed zero compares equal to zero");
        Assert.Equal(
            new[]
            {
                CurveModelErrorCodes.SourceIdentityUnverified,
                CurveModelErrorCodes.RSquaredBelowZero,
                CurveModelErrorCodes.NonzeroUnderflow,
            },
            Codes(analysis));
    }

    [Fact]
    public void TheUnderflowWarningIsAttachedOnTheFailurePathThatPrecedesIt()
    {
        // WARNING-ORDER-ON-FAILURE: SSE publishes, SST underflows to zero and is flagged, and then
        // R-squared is unrepresentable. The failure carries the warnings established before it, in the
        // canonical order, and no metric.
        double tiny = BitConverter.Int64BitsToDouble(1);
        double huge = Math.Pow(2, 511);
        double[] xs = [0d, 1d, 2d];
        double[] ys = [0d, tiny, 2 * tiny];
        double[] fitted = [-huge, -huge, -huge];
        double[] residuals = [huge, huge, huge];
        CurveFitResult fit = Synthetic(xs, ys, fitted, residuals, degree: 1, huge);

        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, xs, ys, new CurveFitQualityOptions());
        if (analysis.IsSuccess)
        {
            Assert.Fail($"the R-squared rational at this conditioning must be rejected: {analysis.Value.CoefficientOfDetermination.Value}");
        }

        Assert.Contains("(r-squared rational not representable)", analysis.ErrorMessage);
        Assert.Equal(
            new[] { CurveModelErrorCodes.SourceIdentityUnverified, CurveModelErrorCodes.NonzeroUnderflow },
            Codes(analysis));
    }
}
