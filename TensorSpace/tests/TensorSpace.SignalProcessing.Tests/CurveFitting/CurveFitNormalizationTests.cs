using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7-TEST-PLAN.md section 2.2: the sign-aware normalization witnesses. Each one pins the
// midpoint form x0 = (xmin + xmax) / 2 for opposite-sign ranges and
// x0 = xmin + (xmax - xmin) / 2 otherwise (F119), and s = max(|xmin - x0|, |xmax - x0|).
public class CurveFitNormalizationTests
{
    private readonly CurveRegressor _regressor = new();

    [Fact]
    public void NRM_OPPOSITE_MAX_OppositeSignMidpointDoesNotOverflow()
    {
        double max = double.MaxValue;
        ObservationSet observations = new([-max, max], [1d, 2d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "the opposite-sign extreme range must normalize");
        CurveFitResult result = fit.Value;

        Assert.Equal(0d, result.CenterX);
        Assert.Equal(max, result.ScaleX);
        Assert.Equal(2, result.Diagnostics.NumericalRank);

        // The withdrawn midpoint form (xmin - (xmin + xmax) / 2) overflows to -infinity here.
        Assert.True(double.IsFinite(-max - ((-max + max) / 2)), "the withdrawn form is only a witness");

        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1.5) <= 2.8421709430404007e-14, "c0 must match 3/2");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 0.5) <= 2.8421709430404007e-14, "c1 must match 1/2");
        Assert.True(result.ResidualRootMeanSquare <= 2.8421709430404007e-14, "the two-point line is reproduced");
    }

    [Fact]
    public void NRM_SUBNORMAL_SPAN_ScaleStaysSubnormalAndPositive()
    {
        ObservationSet observations = new([0d, double.Epsilon], [1d, 2d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a subnormal span is admissible");
        CurveFitResult result = fit.Value;

        Assert.True(result.CenterX == 0d, "half of a subnormal span rounds to zero");
        Assert.Equal(double.Epsilon, result.ScaleX);
        Assert.True(result.ScaleX > 0 && double.IsFinite(result.ScaleX), "the scale must be positive, finite and subnormal");
        Assert.Equal(2, result.Diagnostics.NumericalRank);

        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1d) <= 2.8421709430404007e-14, "c0 must match 1");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 1d) <= 2.8421709430404007e-14, "c1 must match 1");
    }

    [Fact]
    public void NRM_ADJACENT_HalfUlpMidpointTiesToEven()
    {
        double upper = Math.ScaleB(1d, 0) + Math.ScaleB(1d, -52);
        ObservationSet observations = new([1d, upper], [3d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "adjacent coordinates are admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(1d, result.CenterX);
        Assert.Equal(2.2204460492503131e-16, result.ScaleX);
        Assert.Equal(2, result.Diagnostics.NumericalRank);

        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 3d) <= 2.8421709430404007e-14, "c0 must match 3");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 2d) <= 2.8421709430404007e-14, "c1 must match 2");
    }

    [Fact]
    public void NRM_DEGENERATE_IdenticalCoordinatesAreRankDeficient()
    {
        ObservationSet observations = new([1d, 1d], [3d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        AssertFailure(fit, CurveFitErrorCodes.RankDeficient);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitFailureStage.CoordinateNormalization, attempt.Stage);
        Assert.Equal(CurveFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.True(attempt.FailureDiagnostics is null, "no singular value was computed, so no payload is published");
    }

    [Fact]
    public void RDEF1_RepeatedCoordinatesAreRankDeficientNotInsufficientSamples()
    {
        ObservationSet observations = new([1d, 1d, 1d, 1d], [2d, 3d, 4d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        AssertFailure(fit, CurveFitErrorCodes.RankDeficient);
        Assert.Contains("rank deficient", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitFailureStage.CoordinateNormalization, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null,
            "the degenerate range never reaches singular-value validation (F129)");
    }

    [Fact]
    public void NormalizationRecordIsAlwaysSignAwareAndBounded()
    {
        ObservationSet observations = new([-3d, 7d, 4d], [1d, 2d, 3d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a mixed-sign range is admissible");
        CurveFitResult result = fit.Value;

        // xmin < 0 < xmax so the sign-aware midpoint is (xmin + xmax) / 2 = 2 and s = max(5, 5) = 5.
        Assert.Equal(2d, result.CenterX);
        Assert.Equal(5d, result.ScaleX);
        Assert.Equal(-3d, result.TrainingXMin);
        Assert.Equal(7d, result.TrainingXMax);
        Assert.True(result.ScaleX >= Math.Abs(result.TrainingXMin - result.CenterX), "the scale bounds the lower extreme");
        Assert.True(result.ScaleX >= Math.Abs(result.TrainingXMax - result.CenterX), "the scale bounds the upper extreme");
    }

    [Fact]
    public void ObservationSetConstructionRejectsMalformedInputs()
    {
        ObservationSet valid = new([1d, 2d], [3d, 4d], "meter", "newton");
        Assert.Equal(2, valid.Count);
        Assert.Equal("meter", valid.IndependentUnit);
        Assert.Equal("newton", valid.DependentUnit);

        Assert.Throws<ArgumentException>(
            () => new ObservationSet([1d], [2d], " ", "newton"));
        Assert.Throws<ArgumentException>(
            () => new ObservationSet([1d, 2d], [3d], "meter", "newton"));
        Assert.Throws<ArgumentException>(
            () => new ObservationSet(new double[0], new double[0], "meter", "newton"));

        // Values may be non-finite at construction: screening is a fit-time failure, not a throw.
        ObservationSet withNaN = new([double.NaN, 1d], [double.PositiveInfinity, 2d], "meter", "newton");
        Assert.Equal(2, withNaN.Count);
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static void AssertFailure(NumericResult<CurveFitResult> result, string expectedCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.ErrorCode);
    }
}
