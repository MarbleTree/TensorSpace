using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7-TEST-PLAN.md section 2.6: numerical failure classification. The precedence order is
// eager argument validation, degree guard, sample-count guard, resource preflight, finite-input
// validation, normalization, factorization, rank, conditioning, publication. F132 (D-24): the
// degree guard is an error code for every unsupported degree, including a negative one.
public class CurveFailureClassificationTests
{
    private readonly CurveRegressor _regressor = new();

    [Fact]
    public void MissingObservationIsClassifiedBeforeNormalization()
    {
        ObservationSet observations = new([0d, 1d, double.NaN], [3d, 5d, 7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.MissingObservation, fit.ErrorCode);
        Assert.Contains("index 2", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.Equal(CurveFitFailureStage.InputValidation, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null, "no singular value was computed");
    }

    [Fact]
    public void InfiniteResponsesAreClassifiedAsNonFiniteInput()
    {
        ObservationSet observations = new([0d, 1d, 2d], [3d, double.PositiveInfinity, 7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, fit.ErrorCode);
        Assert.Contains("index 1", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        ObservationSet negative = new([0d, 1d, 2d], [3d, double.NegativeInfinity, 7d], "sample", "unit");
        NumericResult<CurveFitResult> other = _regressor.Fit(negative, new CurveFitOptions(), Context());
        Assert.False(other.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, other.ErrorCode);
    }

    [Fact]
    public void NonFiniteCoordinatesAreRejectedBeforeNormalization()
    {
        ObservationSet observations = new([0d, double.NegativeInfinity, 2d], [3d, 5d, 7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, fit.ErrorCode);
        Assert.Contains("index 1", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DegreeGuardPrecedesEveryNumericalCheck()
    {
        // T7.2 (docs/T7.2-CP0-DESIGN.md section 7): authorized degree-zero and higher-degree support
        // supersedes the accepted stage-restriction assertions. The guard now rejects only degrees
        // outside [0, MaximumPolynomialDegree]; the negative-degree assertions below stay in force.
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> degreeZero = _regressor.Fit(observations, new CurveFitOptions(degree: 0), Context());
        Assert.True(degreeZero.IsSuccess, "degree zero is admissible");

        NumericResult<CurveFitResult> degreeTwo = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(degreeTwo.IsSuccess, "degree two is admissible");

        CurveFitAttempt degreeThree = _regressor.Attempt(observations, new CurveFitOptions(degree: 3), Context());
        Assert.True(degreeThree.Success, "degree three is admissible");
        Assert.Equal(CurveFitFailureStage.ResultPublication, degreeThree.Stage);

        CurveFitAttempt beyondCeiling = _regressor.Attempt(observations, new CurveFitOptions(degree: CurveRegressor.MaximumPolynomialDegree + 1), Context());
        Assert.False(beyondCeiling.Success);
        Assert.Equal(CurveFitFailureStage.DegreeRejection, beyondCeiling.Stage);
        Assert.Equal(CurveFitErrorCodes.InvalidDegree, beyondCeiling.FailureCode);
    }

    [Fact]
    public void NegativeDegreeIsRejectedWithTheInvalidDegreeCode()
    {
        // F132 (D-24): no eager throw; every unsupported degree reaches the degree guard.
        ObservationSet observations = new([0d, 1d, 2d], [3d, 5d, 7d], "sample", "unit");

        NumericResult<CurveFitResult> negative = _regressor.Fit(
            observations,
            new CurveFitOptions(degree: -1),
            Context());
        Assert.False(negative.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.InvalidDegree, negative.ErrorCode);
        Assert.Contains("degree -1", negative.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<CurveFitResult> lowest = _regressor.Fit(
            observations,
            new CurveFitOptions(degree: int.MinValue),
            Context());
        Assert.False(lowest.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.InvalidDegree, lowest.ErrorCode);

        CurveFitAttempt attempt = _regressor.Attempt(
            observations,
            new CurveFitOptions(degree: -2),
            Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitFailureStage.DegreeRejection, attempt.Stage);
        Assert.Equal(CurveFitErrorCodes.InvalidDegree, attempt.FailureCode);
        Assert.True(attempt.FailureDiagnostics is null, "the degree guard computes no diagnostics");
    }

    [Fact]
    public void SampleCountGuardPrecedesResourcePreflight()
    {
        ObservationSet tooFew = new([1d], [2d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(tooFew, new CurveFitOptions(), Context(maxIterations: 1));
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.InsufficientSamples, fit.ErrorCode);
        Assert.Contains("at least 2", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DegenerateRangeIsRankDeficientAtTheNormalizationStage()
    {
        ObservationSet observations = new([2d, 2d, 2d], [1d, 2d, 3d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.RankDeficient, fit.ErrorCode);
        Assert.Contains("identical", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.Equal(CurveFitFailureStage.CoordinateNormalization, attempt.Stage);
        Assert.Equal(CurveFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.True(attempt.FailureDiagnostics is null, "no singular value was computed (F129)");
    }

    [Fact]
    public void IllConditioningIsUnreachableForDegreeOneDesigns()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");

        NumericResult<CurveFitResult> rejected = _regressor.Fit(
            observations,
            new CurveFitOptions(illConditioningPolicy: IllConditioningPolicy.Reject),
            Context());
        NumericResult<CurveFitResult> accepted = _regressor.Fit(
            observations,
            new CurveFitOptions(illConditioningPolicy: IllConditioningPolicy.AllowWithWarning),
            Context());

        Assert.True(rejected.IsSuccess, rejected.IsSuccess ? string.Empty : rejected.ErrorMessage);
        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorMessage);
        Assert.Equal(rejected.Value.NormalizedCoefficients[0], accepted.Value.NormalizedCoefficients[0]);
        Assert.Equal(rejected.Value.NormalizedCoefficients[1], accepted.Value.NormalizedCoefficients[1]);
        Assert.True(accepted.Value.Diagnostics.ConditionNumberAvailable, "the condition number is always published for full rank");
        Assert.True(accepted.Value.Diagnostics.ConditionNumber < 67108864d,
            "a degree-one column-normalized design satisfies kappa <= 2*sqrt(N), so the threshold is never crossed");
    }

    [Fact]
    public void CoefficientRecoverySurvivesResponseScaling()
    {
        double extreme = 1.7e308;
        ObservationSet observations = new([0d, 1d, 2d], [extreme, extreme, extreme], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);

        // The response scale is 2^1023, so a naive responseScale * solution product overflows
        // at 2.6e308; the overflow-aware product-quotient recovery stays finite.
        double coefficientBound = 2.8421709430404007e-14 * extreme;
        Assert.True(Math.Abs(fit.Value.NormalizedCoefficients[0] - extreme) <= coefficientBound, "the recovered intercept matches the response within tau");
        Assert.True(double.IsFinite(fit.Value.NormalizedCoefficients[1]), "the recovered slope stays finite");
        Assert.True(fit.Value.ResidualRootMeanSquare <= coefficientBound, "the residuals stay within the predeclared tolerance");
    }

    [Fact]
    public void NonRepresentableCoefficientRecoveryIsAFailure()
    {
        double max = double.MaxValue;
        ObservationSet observations = new([0d, 1d, 2d], [max, max, max], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.CoefficientRecovery, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is not null, "the rank was computed before the recovery overflow (F129)");
    }

    [Fact]
    public void ResidualOverflowIsANumericalFailureWithAPayload()
    {
        double max = double.MaxValue;
        ObservationSet observations = new([0d, 1d, 2d], [max, -max, max], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResidualAssembly, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is not null, "the rank was computed before the overflow (F129)");
    }

    private static NumericContext Context(int maxIterations = 100_000, int maxMemoryMegabytes = 16)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }
}
