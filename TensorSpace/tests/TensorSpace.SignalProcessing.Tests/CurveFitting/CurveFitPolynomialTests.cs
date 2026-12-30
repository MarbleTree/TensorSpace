using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2 (docs/T7.2-IMPLEMENTATION-PLAN.md steps 3-10, docs/T7.2-NUMERICAL-REFERENCES.md section 3).
// Every tolerance is the predeclared band of section 2 of that record, never tuned to production
// output. Per F142 the published-model assertions are the bands tau_resid_pub and tau_sse_pub;
// no assertion requires an exactly zero published residual.
public class CurveFitPolynomialTests
{
    private readonly CurveRegressor _regressor = new();

    private const double TauScale = 2.8421709430404007e-14; // 2^-45
    private const double KappaScale = 1.4901161193847656e-8; // 2^-26

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    // Section 2: the conditioning-scaled coefficient band for a fixture whose condition number exceeds 1.
    private static double IllConditionedCoefficientBound(double kappa, double maxPublished)
    {
        return TauScale * Math.Max(1d, kappa) * Math.Max(1d, maxPublished);
    }

    // Section 2: the published-model residual band tau_resid_pub built from a coefficient band.
    private static double PublishedResidualBound(int parameterCount, double coefficientBand, double maxResponse)
    {
        return parameterCount * coefficientBand + TauScale * Math.Max(1d, maxResponse);
    }

    // ---------------- degree zero ----------------

    [Fact]
    public void D0CONST_ConstantResponsesFitAtDegreeZero()
    {
        ObservationSet observations = new([0d, 1d, 2d], [4d, 4d, 4d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 0), Context());

        Assert.True(fit.IsSuccess, "degree zero is admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(0, result.Degree);
        Assert.Equal(3, result.Count);
        Assert.True(2 == result.ResidualDegreesOfFreedom, "dof is N - p = 3 - 1");
        Assert.Equal(1, result.Diagnostics.ParameterCount);
        Assert.Equal(1, result.Diagnostics.NumericalRank);

        Assert.Equal(1d, result.CenterX);
        Assert.Equal(1d, result.ScaleX);

        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 4d) <= TauScale * 4d, "c0 must match the constant within tau_coef");
        Assert.True(result.ResidualRootMeanSquare <= TauScale * 4d, "the constant is reproduced");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void D0NONCONST_DegreeZeroAveragesTheResponses()
    {
        ObservationSet observations = new([0d, 1d, 2d], [1d, 3d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 0), Context());

        Assert.True(fit.IsSuccess, "degree zero is admissible for non-constant responses");
        CurveFitResult result = fit.Value;

        Assert.Equal(2, result.ResidualDegreesOfFreedom);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 3d) <= TauScale * 3d, "c0 must match the mean within tau_coef");
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - 1.632993161855452065464856d) <= TauScale * 1.632993161855452065464856d, "RMS must match sqrt(8/3) within tau_rmse");
    }

    [Fact]
    public void D0DEGEN_DegreeZeroAdmitsIdenticalCoordinates()
    {
        ObservationSet observations = new([1d, 1d, 1d], [2d, 3d, 4d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 0), Context());

        Assert.True(fit.IsSuccess, "the degree-zero degenerate convention admits an abscissa collapse");
        CurveFitResult result = fit.Value;

        Assert.True(1d == result.CenterX, "the degree-zero convention publishes CenterX = xmin");
        Assert.True(1d == result.ScaleX, "the degree-zero convention publishes ScaleX = 1");
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 3d) <= TauScale * 3d, "c0 must match the mean within tau_coef");
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - 0.816496580927726032732428d) <= TauScale * 0.816496580927726032732428d, "RMS must match sqrt(2/3) within tau_rmse");

        NumericResult<CurveFitResult> degreeOne = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.True(!degreeOne.IsSuccess && degreeOne.ErrorCode == CurveFitErrorCodes.RankDeficient, "the same collapse at degree one stays rank deficient");

        CurveFitAttempt guarded = _regressor.Attempt(observations, new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.FullArray }, Context());
        Assert.True(guarded.Stage == CurveFitFailureStage.CoordinateNormalization, "the collapse at degree two fails at CoordinateNormalization");
        Assert.True(guarded.SolverDiagnostics is null, "no singular value exists, so P-8 publishes no solver diagnostics");
    }

    // ---------------- F146.4: the degree-zero minimum shape keeps one residual degree of freedom ----------------

    [Fact]
    public void D0MINIMUM_DegreeZeroAtTwoObservationsKeepsOneResidualDegreeOfFreedom()
    {
        // F141: dof is N - p, so d = 0 at N = 2 gives 1, not 0.
        ObservationSet observations = new([0d, 1d], [2d, 4d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 0), Context());

        Assert.True(fit.IsSuccess, "N = 2 is admissible at degree zero because N >= max(2, p) = 2");
        CurveFitResult result = fit.Value;

        Assert.Equal(0, result.Degree);
        Assert.Equal(2, result.Count);
        Assert.True(1 == result.ResidualDegreesOfFreedom, "dof is N - p = 2 - 1");
        Assert.Equal(1, result.Diagnostics.ParameterCount);
        Assert.Equal(1, result.Diagnostics.NumericalRank);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 3d) <= TauScale * 3d, "c0 must match the mean within tau_coef");
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - 1d) <= TauScale, "the RMS of [2, 4] about 3 is 1");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 0), Context());
        Assert.True(attempt.Success, "the wrapper is admitted at the same shape");
        Assert.Equal(CurveFitFailureStage.ResultPublication, attempt.Stage);
    }

    // ---------------- P1 ----------------

    [Fact]
    public void P1_QuadraticOnUniformCoordinates()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "a quadratic on uniform coordinates must fit");
        CurveFitResult result = fit.Value;

        Assert.Equal(2, result.Degree);
        Assert.Equal(5, result.Count);
        Assert.True(2 == result.ResidualDegreesOfFreedom, "dof is N - p = 5 - 3");
        Assert.Equal(3, result.Diagnostics.ParameterCount);
        Assert.Equal(3, result.Diagnostics.NumericalRank);

        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);
        Assert.Equal(0d, result.TrainingXMin);
        Assert.Equal(4d, result.TrainingXMax);

        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 2.75361605428235284d) <= KappaScale * 2.75361605428235284d, "kappa must match within tau_kappa");
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - 1.475788772464137379534453e-15) <= KappaScale * 1.475788772464137379534453e-15, "rank tolerance must match within tau_sigma");

        double coefficientBound = TauScale * 4d;
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1d) <= coefficientBound, "c0 must match 1 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] + 4d) <= coefficientBound, "c1 must match -4 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] + 4d) <= coefficientBound, "c2 must match -4 within tau_coef");

        double residualBound = PublishedResidualBound(3, coefficientBound, 7d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every published residual must vanish within tau_resid_pub");
        }
    }

    [Fact]
    public void P1Extrema_ExtremaRetentionPublishesTheValidatedExtrema()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.Extrema }, Context());

        Assert.True(attempt.Success, "the fit is admitted");
        Assert.True(attempt.Result!.SolverDiagnostics! is not null, "retention publishes a solver diagnostics object");
        Assert.True(attempt.Result!.SolverDiagnostics!.SingularValues.Length == 0, "Extrema retains no array");
        Assert.True(Math.Abs(attempt.Result!.SolverDiagnostics!.MaximumSingularValue - 1.329272353149410162078199d) <= KappaScale * 1.329272353149410162078199d, "the maximum must match within tau_sigma");
        Assert.True(Math.Abs(attempt.Result!.SolverDiagnostics!.MinimumSingularValue - 0.4827369999830441133757797d) <= KappaScale * 1.329272353149410162078199d, "the minimum must match within tau_sigma");
    }

    [Fact]
    public void P1FullArray_RetentionPublishesEveryValidatedSingularValue()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.FullArray }, Context());

        Assert.True(attempt.Success, "the fit is admitted");
        ImmutableArray<double> retained = attempt.Result!.SolverDiagnostics!.SingularValues;
        Assert.True(3 == retained.Length, "FullArray retains exactly p values");
        Assert.True(retained[0] >= retained[1] && retained[1] >= retained[2], "P-9: the published array is in validated non-increasing order");
        Assert.True(Math.Abs(retained[2] - 0.4827369999830441133757797d) <= KappaScale * 1.329272353149410162078199d, "the third value must match within tau_sigma");
    }

    [Fact]
    public void P1F137_ASuccessfulAttemptSharesTheResultsDiagnosticsObject()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveFitOptions options = new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.FullArray };
        CurveFitAttempt attempt = _regressor.Attempt(observations, options, Context());

        Assert.True(attempt.Success, "the fit is admitted");
        Assert.True(attempt.SolverDiagnostics == attempt.Result!.SolverDiagnostics!, "F137: one immutable object, not a copy");

        CurveFitAttempt unretained = _regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(unretained.Result!.SolverDiagnostics! is null, "retention None allocates nothing");
    }

    // ---------------- F144: retention options are immutable ----------------

    [Fact]
    public void RetentionOptions_ADerivedRecordCannotChangeAPublishedResult()
    {
        // F144: SingularValueRetention is init-only, so a with-expression derives a new record and
        // no assignment can mutate the options record a published result already carries.
        CurveFitOptions original = new CurveFitOptions(degree: 2);
        CurveFitOptions derived = original with { SingularValueRetention = CurveSingularValueRetention.Extrema };

        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");
        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, original, Context());
        Assert.True(fit.IsSuccess, "the unretained fit is admitted");

        Assert.True(fit.Value.Options == original, "the result carries the caller's options instance");
        Assert.True(original.SingularValueRetention == CurveSingularValueRetention.None, "the original record keeps its default");
        Assert.True(derived.SingularValueRetention == CurveSingularValueRetention.Extrema, "the derived record carries the retention");
        Assert.True(fit.Value.Options.SingularValueRetention == CurveSingularValueRetention.None, "the published result's retention view is unchanged by the derivation");
        Assert.True(fit.Value.SolverDiagnostics is null, "the published result kept the unretained publication policy");

        NumericResult<CurveFitResult> retained = _regressor.Fit(observations, derived, Context());
        Assert.True(retained.IsSuccess, "the derived record is a valid option set");
        Assert.True(retained.Value.Options != original, "the derived record is a distinct instance");
        Assert.True(retained.Value.Options.SingularValueRetention == CurveSingularValueRetention.Extrema, "the derived fit publishes retention");
        Assert.True(original.SingularValueRetention == CurveSingularValueRetention.None, "fitting with the derived record cannot mutate the original");
    }

    // ---------------- CUB1 ----------------

    [Fact]
    public void CUB1_CubicOnUniformCoordinates()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [-5d, 0.5d, 2d, 2.5d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 3), Context());

        Assert.True(fit.IsSuccess, "a cubic on uniform coordinates must fit");
        CurveFitResult result = fit.Value;

        Assert.Equal(3, result.Degree);
        Assert.True(1 == result.ResidualDegreesOfFreedom, "dof is N - p = 5 - 4");
        Assert.Equal(4, result.Diagnostics.NumericalRank);
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 5.83795939621999108d) <= KappaScale * 5.83795939621999108d, "kappa must match within tau_kappa");

        double coefficientBound = TauScale * 4d;
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 2d) <= coefficientBound, "c0 must match 2 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 1d) <= coefficientBound, "c1 must match 1 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] + 2d) <= coefficientBound, "c2 must match -2 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[3] - 4d) <= coefficientBound, "c3 must match 4 within tau_coef");

        double residualBound = PublishedResidualBound(4, coefficientBound, 5d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every published residual must vanish within tau_resid_pub");
        }
    }

    // ---------------- HI1 ----------------

    [Fact]
    public void HI1_DegreeSixWithDegreeDependentConditioning()
    {
        ObservationSet observations = new(
            [0d, 1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d],
            [13d, 6.132080078125d, 3.109375d, 1.714111328125d, 1d, 0.677001953125d, 0.671875d, 0.864501953125d, 1d],
            "sample",
            "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 6), Context());

        Assert.True(fit.IsSuccess, "a degree-six fit of an exact degree-six model must succeed");
        CurveFitResult result = fit.Value;

        Assert.Equal(6, result.Degree);
        Assert.Equal(9, result.Count);
        Assert.True(2 == result.ResidualDegreesOfFreedom, "dof is N - p = 9 - 7");
        Assert.Equal(7, result.Diagnostics.NumericalRank);

        // F138: the recorded rank tolerance used sigma_max = 0.9 and is corrected here.
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - 3.701297311457870770538588e-15) <= KappaScale * 3.701297311457870770538588e-15, "the corrected rank tolerance must match");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 88.3851720620776527d) <= KappaScale * 88.3851720620776527d, "kappa must match within tau_kappa");

        double coefficientBound = TauScale * 3d;
        double[] expected = [1d, -2d, 3d, -1d, 2d, -3d, 1d];
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.True(Math.Abs(result.NormalizedCoefficients[index] - expected[index]) <= coefficientBound, "every coefficient must match within tau_coef");
        }

        double residualBound = PublishedResidualBound(7, coefficientBound, 13d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every published residual must vanish within tau_resid_pub");
        }
    }

    // ---------------- IRR1, OFF1 ----------------

    [Fact]
    public void IRR1_IrregularAbscissaOrderIsNormalizationIndependent()
    {
        ObservationSet observations = new([2d, 0d, 4d, 4d, 1d], [1d, 1d, -7d, -7d, 2d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "an irregular abscissa order is admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(3, result.Diagnostics.NumericalRank);
        // F138: the recorded rank tolerance used sigma_max = 1 and is corrected here.
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - 1.537911016310098872222589e-15) <= KappaScale * 1.537911016310098872222589e-15, "the corrected rank tolerance must match");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 3.52168418904046198d) <= KappaScale * 3.52168418904046198d, "kappa must match within tau_kappa");

        double coefficientBound = TauScale * 4d;
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1d) <= coefficientBound, "c0 must match 1 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] + 4d) <= coefficientBound, "c1 must match -4 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] + 4d) <= coefficientBound, "c2 must match -4 within tau_coef");
    }

    [Fact]
    public void OFF1_LargeOffsetAbscissaNormalizesToTheP1Design()
    {
        ObservationSet observations = new(
            [1e12d, 1000000000000.25d, 1000000000000.5d, 1000000000000.75d, 1000000000001d],
            [1d, 2d, 1d, -2d, -7d],
            "sample",
            "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "a large offset abscissa is admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(1000000000000.5d, result.CenterX);
        Assert.Equal(0.5d, result.ScaleX);
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 2.75361605428235284d) <= KappaScale * 2.75361605428235284d, "the normalized design matches the P1 design");

        double coefficientBound = TauScale * 4d;
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1d) <= coefficientBound, "c0 must match 1 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] + 4d) <= coefficientBound, "c1 must match -4 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] + 4d) <= coefficientBound, "c2 must match -4 within tau_coef");
    }

    // ---------------- UDEF1, RDEF1 ----------------

    [Fact]
    public void UDEF1_DimensionGuardPrecedesTheSolve()
    {
        ObservationSet observations = new([0d, 1d], [1d, 2d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.InsufficientSamples, "N < max(2, p) is curve.insufficient_samples");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(attempt.Stage == CurveFitFailureStage.InsufficientSamples, "the stage is InsufficientSamples");
        Assert.True(attempt.SolverDiagnostics is null, "P-8: no solver diagnostics before SingularValueValidation");
    }

    [Fact]
    public void RDEF1_RankDeficientDesignIsClassifiedBeforeRecovery()
    {
        ObservationSet observations = new([0d, 1d, 1d, 1d, 0d], [1d, 2d, 3d, 4d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.RankDeficient, "the design is rank deficient");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.Extrema }, Context());
        Assert.True(attempt.Stage == CurveFitFailureStage.RankRejection, "the stage is RankRejection");
        Assert.True(attempt.SolverDiagnostics is not null, "the singular values are validated before the rank decision, so retention publishes them");
        Assert.True(Math.Abs(attempt.SolverDiagnostics!.MaximumSingularValue - 1.440297283429293550707417d) <= KappaScale * 1.440297283429293550707417d, "the maximum must match within tau_sigma");
        Assert.True(Math.Abs(attempt.SolverDiagnostics!.MinimumSingularValue - 1.541286041762999814886895e-31) <= KappaScale * 1.440297283429293550707417d, "the minimum must match within tau_sigma");
        Assert.True(attempt.FailureDiagnostics is not null && attempt.FailureDiagnostics.NumericalRank == 2, "F129: the numerical rank is still published");

        CurveFitAttempt unretained = _regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(unretained.SolverDiagnostics is null, "retention None publishes nothing");
    }
}
