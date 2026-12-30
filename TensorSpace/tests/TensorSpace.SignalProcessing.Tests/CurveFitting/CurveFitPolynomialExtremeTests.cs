using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2 numerical fixtures for the extreme-magnitude, zero-recovery, noisy and evaluation
// surfaces (docs/T7.2-NUMERICAL-REFERENCES.md sections 3.6-3.11). Tolerances are the
// predeclared bands of section 2; subnormal fixtures are asserted in units of the minimum
// subnormal, never relatively (section 2).
public class CurveFitPolynomialExtremeTests
{
    private readonly CurveRegressor _regressor = new();

    private const double TauScale = 2.8421709430404007e-14; // 2^-45
    private const double KappaScale = 1.4901161193847656e-8; // 2^-26

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static NumericContext WideWorkContext()
    {
        return new NumericContext(budget: new NumericBudget(3_000_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static double IllConditionedCoefficientBound(double kappa, double maxPublished)
    {
        return TauScale * Math.Max(1d, kappa) * Math.Max(1d, maxPublished);
    }

    private static double PublishedResidualBound(int parameterCount, double coefficientBand, double maxResponse)
    {
        return parameterCount * coefficientBand + TauScale * Math.Max(1d, maxResponse);
    }

    // ---------------- COND1 ----------------

    [Fact]
    public void COND1_IllConditionedDesignIsRejectedByDefault()
    {
        ObservationSet observations = new([0d, 1d, 1d + Math.Pow(2d, -30d)], [1d, 2d, 3d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.IllConditioned, "the default policy rejects");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(attempt.Stage == CurveFitFailureStage.ConditionRejection, "the stage is ConditionRejection");
        Assert.True(attempt.FailureDiagnostics is not null && attempt.FailureDiagnostics.NumericalRank == 3, "RankComputed is set, so rank 3 is published");
        Assert.True(Math.Abs(attempt.FailureDiagnostics.RankTolerance - 9.851540954655763895218789e-16) <= KappaScale * 9.851540954655763895218789e-16, "the rank tolerance must match");
        Assert.True(attempt.FailureDiagnostics.ConditionNumberAvailable, "the condition number is available");

        double publishedKappa = attempt.FailureDiagnostics.ConditionNumber ?? 0d;
        Assert.True(Math.Abs(publishedKappa - 1375223218.75225319d) <= KappaScale * 1375223218.75225319d, "kappa must match within tau_kappa");
        Assert.True(attempt.SolverDiagnostics is null, "retention None publishes no solver diagnostics");
    }

    [Fact]
    public void COND1_AllowWithWarningPublishesTheIllConditionedCoefficients()
    {
        ObservationSet observations = new([0d, 1d, 1d + Math.Pow(2d, -30d)], [1d, 2d, 3d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2, illConditioningPolicy: IllConditioningPolicy.AllowWithWarning), Context());

        Assert.True(fit.IsSuccess, "the warning policy admits the fit");
        CurveFitResult result = fit.Value;

        // F146.5: the warning policy publishes the ill-conditioning warning exactly once, on the
        // result and in its diagnostics, with the accepted curve.ill_conditioned code.
        NumericWarning warning = Assert.Single(fit.Warnings);
        Assert.Equal(CurveFitErrorCodes.IllConditioned, warning.Code);
        Assert.True(warning.Message.Contains("condition number", StringComparison.OrdinalIgnoreCase), "the warning names the conditioning decision");
        Assert.Contains(result.Diagnostics.Warnings, item => item.Code == CurveFitErrorCodes.IllConditioned);

        Assert.True(0 == result.ResidualDegreesOfFreedom, "dof is N - p = 3 - 3");

        // F138/F142: the admissible band is the conditioning-scaled one built from the published
        // coefficients; no well-conditioned 2^-45 band is asserted for this fixture.
        double kappa = 1375223218.75225319d;
        double coefficientBound = IllConditionedCoefficientBound(kappa, 268435460.6512751579285d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] + 268435458.6512751579285d) <= coefficientBound, "c0 must match within tau_coef_ill");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 1d) <= coefficientBound, "c1 must match within tau_coef_ill");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] - 268435460.6512751579285d) <= coefficientBound, "c2 must match within tau_coef_ill");

        double residualBound = PublishedResidualBound(3, coefficientBound, 3d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every published residual must match within tau_resid_pub");
        }

        CurveFitAttempt retained = _regressor.Attempt(observations, new CurveFitOptions(degree: 2, illConditioningPolicy: IllConditioningPolicy.AllowWithWarning) with { SingularValueRetention = CurveSingularValueRetention.FullArray }, Context());
        Assert.True(retained.Success, "the retained publication is admitted");
        Assert.True(3 == retained.Result!.SolverDiagnostics!.SingularValues.Length, "FullArray retains p values");
        Assert.True(Math.Abs(retained.Result!.SolverDiagnostics!.MinimumSingularValue - 1.075398659345586965701444e-9) <= KappaScale * 1.478913205747095956981452d, "the minimum singular value must match within tau_sigma");
    }

    // ---------------- NRC2 ----------------

    [Fact]
    public void NRC2_NonRepresentableRecoveryFailsOnlyAtRecovery()
    {
        double maximum = 1.797693134862315708145e+308;
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [maximum, -maximum, -maximum, maximum], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.NumericalFailure, "the recovery is not representable");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.Extrema }, Context());
        Assert.True(attempt.Stage == CurveFitFailureStage.CoefficientRecovery, "F143: the design succeeds and only the recovery fails");
        Assert.True(attempt.SolverDiagnostics is not null, "the singular values were validated, so retention publishes them");
        Assert.True(Math.Abs(attempt.SolverDiagnostics!.MaximumSingularValue - 1.362898721737071697990319d) <= KappaScale * 1.362898721737071697990319d, "the design is well conditioned");
    }

    // ---------------- SUB1, SUB2, ZERO2 ----------------

    [Fact]
    public void SUB1_NonzeroSubnormalCoefficientsSurviveRecovery()
    {
        double unit = double.Epsilon;
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [6d * unit, 4d * unit, 6d * unit, 10d * unit], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "subnormal responses are admissible");
        CurveFitResult result = fit.Value;

        double[] expectedBits = [4d, 2d, 4d];
        for (int index = 0; index < expectedBits.Length; index++)
        {
            Assert.True(Math.Abs(result.NormalizedCoefficients[index] - expectedBits[index] * unit) <= unit, "every coefficient must match within 1u");
            Assert.True(result.NormalizedCoefficients[index] != 0d, "N-14 case (b): a recovery that underflowed to zero is rejected");
            Assert.True(!double.IsNormal(result.NormalizedCoefficients[index]), "N-14 case (c): a nonzero subnormal reconstruction is admitted");
        }

        for (int index = 0; index < 4; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= unit, "every published residual must vanish within 1u");
        }

        Assert.True(result.ResidualRootMeanSquare <= unit, "the RMS must vanish within 1u");
    }

    [Fact]
    public void SUB2_ANonZeroSolvedCoefficientThatUnderflowsIsRejected()
    {
        double unit = double.Epsilon;
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [12d * unit, -12d * unit, -12d * unit, 12d * unit], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());

        // The exact-rational solution of this design has an exactly zero middle coefficient, but the
        // pinned vendor factorization returns -2.220446049250313e-16 there, so the rescaled product
        // reconstructs to zero from a NON-ZERO solved coefficient. That is N-14 case (b), not case (a).
        // The distinction is preserved and no coefficient is clamped to zero; ZERO2 covers case (a).
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.NumericalFailure, "a non-zero recovery that underflows is curve.numerical_failure");
        Assert.True(attempt.Stage == CurveFitFailureStage.CoefficientRecovery, "the failure is at CoefficientRecovery, not at the design or the rank decision");
        Assert.True(fit.ErrorMessage.Contains("rescaling"), "the recovery message names the rescaling step");
    }

    [Fact]
    public void ZERO2_ANExactlyZeroSolvedCoefficientIsAdmitted()
    {
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [0d, 0d, 0d, 0d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "N-14 case (a): an exactly zero solved coefficient is admitted with c = 0");
        CurveFitResult result = fit.Value;

        for (int index = 0; index < 3; index++)
        {
            Assert.True(result.NormalizedCoefficients[index] == 0d, "every coefficient of a zero response is exactly zero");
        }

        Assert.True(result.ResidualRootMeanSquare == 0d, "the RMS of a zero response is exactly zero");
    }

    // ---------------- LARGE1 ----------------

    [Fact]
    public void LARGE1_LargeMagnitudeResponsesRecoverAndKeepExactRms()
    {
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [2.5e307d, 3.125e307d, 8.1250000000000001e307d, 1.25e308d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "the recovery of a large-magnitude design is representable");
        CurveFitResult result = fit.Value;

        double coefficientBound = IllConditionedCoefficientBound(3.61031729828176682d, 5.000000000000000054895e307d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 5.000000000000000054895e307d) <= coefficientBound, "c0 must match within tau_coef_ill");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 5.000000000000000054895e307d) <= coefficientBound, "c1 must match within tau_coef_ill");
        Assert.True(Math.Abs(result.NormalizedCoefficients[2] - 2.500000000000000027448e307d) <= coefficientBound, "c2 must match within tau_coef_ill");

        double residualBound = PublishedResidualBound(3, coefficientBound, 1.250000000000000013724e308d);
        double[] referenceResiduals = [-4.989600773836799529141e291d, 0d, 0d, 0d];
        for (int index = 0; index < 4; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index] - referenceResiduals[index]) <= residualBound, "every published residual must match within tau_resid_pub");
        }

        // The sum of squares of this fixture is 2.4896e583, which is not representable as a double,
        // so the RMS must come from the exact limb-based accumulation rather than a double SSE.
        // The admissible RMS band follows from tau_sse_pub = 2 tau_resid_pub sum|r| + N tau_resid_pub^2.
        double referenceRms = 2.49480038691839976457e291d;
        Assert.True(result.ResidualRootMeanSquare <= residualBound + referenceRms, "the RMS must lie within the published-model SSE band");
        Assert.True(referenceRms <= residualBound + result.ResidualRootMeanSquare, "the band is symmetric about the reference RMS");
        Assert.True(double.IsFinite(result.ResidualRootMeanSquare), "the RMS is a finite double even though the SSE is not");
    }

    // ---------------- NOISY1 ----------------

    [Fact]
    public void NOISY1_NonZeroResidualsUseTheExactRmsPath()
    {
        ObservationSet observations = new(
            [0d, 1d, 2d, 3d, 4d, 5d, 6d],
            [0.75d, 0.16666666666666674d, 1.4166666666666667d, 2d, 2.9166666666666665d, 5.1666666666666661d, 6.25d],
            "sample",
            "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, "a noisy quadratic is admissible");
        CurveFitResult result = fit.Value;

        Assert.True(4 == result.ResidualDegreesOfFreedom, "dof is N - p = 7 - 3");
        Assert.Equal(3, result.Diagnostics.NumericalRank);
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - 2.059641977309631404348333e-15) <= KappaScale * 2.059641977309631404348333e-15, "the rank tolerance must match");

        double coefficientBound = IllConditionedCoefficientBound(2.68222577003119824d, 3d);
        double[] expected = [2d, 3d, 1.5d];
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.True(Math.Abs(result.NormalizedCoefficients[index] - expected[index]) <= coefficientBound, "every coefficient must match within tau_coef_ill");
        }

        double residualBound = PublishedResidualBound(3, coefficientBound, 6.25d);
        double[] referenceResiduals = [0.249999999999999904838d, -0.499999999999999952419d, 0.2500000000000001110223d, 9.516197353929913203631e-17d, -0.25d, 0.4999999999999996034918d, -0.2499999999999997620951d];
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index] - referenceResiduals[index]) <= residualBound, "every published residual must match the reference within tau_resid_pub");
        }

        double referenceSse = 0.7499999999999994448885d;
        double sse = 0d;
        for (int index = 0; index < result.Count; index++)
        {
            sse += result.ResidualValues[index] * result.ResidualValues[index];
        }

        Assert.True(Math.Abs(sse - referenceSse) <= 3.4549466e-12, "the sum of squares must match tau_sse_pub");
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - 0.3273268353539884507639d) <= TauScale * 0.3273268353539884507639d, "the RMS must match within tau_rmse");
    }

    // ---------------- L1PRES: accepted degree-one behaviour is preserved ----------------

    [Fact]
    public void L1PRES_DegreeOneBehaviourIsUnchanged()
    {
        ObservationSet observations = new([-1d, 0d, 1d, 2d, 3d], [3d, 2d, 1d, 0d, -1d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "the accepted degree-one fit is unchanged");
        CurveFitResult result = fit.Value;

        Assert.True(1 == result.Degree, "degree one is derived, not assumed");
        Assert.Equal(1d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);
        Assert.Equal(2, result.Diagnostics.NumericalRank);
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - 1.110223024625156568428099e-15) <= KappaScale * 1.110223024625156568428099e-15, "the accepted rank tolerance is unchanged");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1.00000000000000005d) <= KappaScale, "the accepted kappa is unchanged");

        double coefficientBound = TauScale * 2d;
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1d) <= coefficientBound, "c0 must match 1 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] + 2d) <= coefficientBound, "c1 must match -2 within tau_coef");

        double residualBound = PublishedResidualBound(2, coefficientBound, 3d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every published residual must vanish within tau_resid_pub");
        }

        Assert.True(result.ResidualRootMeanSquare <= residualBound, "the RMS of an exact line must vanish within tau_resid_pub");
    }

    // ---------------- degree ceiling ----------------

    [Fact]
    public void DegreeCeiling_ThePublishedCeilingIsAContractRejection()
    {
        const int sampleCount = 63;
        double[] xs = new double[sampleCount];
        double[] ys = new double[sampleCount];
        for (int index = 0; index < sampleCount; index++)
        {
            xs[index] = index;
            ys[index] = index % 3;
        }

        ObservationSet observations = new(xs, ys, "sample", "unit");

        NumericResult<CurveFitResult> ceiling = _regressor.Fit(observations, new CurveFitOptions(degree: 62), WideWorkContext());
        Assert.True(ceiling.ErrorCode != CurveFitErrorCodes.InvalidDegree, "degree 62 is inside the published ceiling");
        Assert.True(ceiling.ErrorCode != CurveFitErrorCodes.ResourceBudgetExceeded, "the ceiling is independent of budget admission");

        NumericResult<CurveFitResult> beyond = _regressor.Fit(observations, new CurveFitOptions(degree: 63), WideWorkContext());
        Assert.True(!beyond.IsSuccess && beyond.ErrorCode == CurveFitErrorCodes.InvalidDegree, "degree 63 is curve.invalid_degree at DegreeRejection");

        NumericResult<CurveFitResult> negative = _regressor.Fit(observations, new CurveFitOptions(degree: -1), WideWorkContext());
        Assert.True(!negative.IsSuccess && negative.ErrorCode == CurveFitErrorCodes.InvalidDegree, "a negative degree stays curve.invalid_degree");
    }

    // ---------------- evaluation surface ----------------

    [Fact]
    public void Evaluation_DegreeTwoSnapshotEvaluatesInsideTheTrainingRange()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());
        CurveModelSnapshot snapshot = fit.Value.ToModelSnapshot();

        Assert.True(2 == snapshot.Parameters.Degree, "the snapshot carries the polynomial degree");
        Assert.Equal(5, snapshot.Parameters.TrainingSampleCount);

        CurveModelEvaluator evaluator = new();
        NumericResult<double> scalar = evaluator.Evaluate(snapshot, 2.5d, Context());
        Assert.True(scalar.IsSuccess, "an in-domain coordinate is admissible");

        NumericResult<CurveEvaluationResult> batch = evaluator.EvaluateMany(snapshot, [0d, 4d, 0.5d], Context());
        Assert.True(batch.IsSuccess, "a batch inside the closed training range is admissible");

        // The band is the published-model band: the published coefficients carry tau_coef error.
        double evaluationBound = PublishedResidualBound(3, TauScale * 4d, 7d);
        Assert.True(Math.Abs(scalar.Value + 0.25d) <= evaluationBound, "x = 2.5 must give -0.25");
        Assert.True(Math.Abs(batch.Value.Values[0] - 1d) <= evaluationBound, "the closed lower endpoint reproduces the first response");
        Assert.True(Math.Abs(batch.Value.Values[1] + 7d) <= evaluationBound, "the closed upper endpoint reproduces the last response");
        Assert.True(Math.Abs(batch.Value.Values[2] - 1.75d) <= evaluationBound, "x = 0.5 must give 1.75");

        NumericResult<double> outside = evaluator.Evaluate(snapshot, 5d, Context());
        Assert.True(!outside.IsSuccess, "extrapolation outside the training range is not authorized");
    }
}
