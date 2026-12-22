using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7-TEST-PLAN.md section 2.2: the predeclared degree-one fixtures. Every tolerance is
// a predeclared absolute engineering bound (2^-45 for coefficients/residuals/RMS and
// 2^-26 for kappa), never tuned to production output. No coefficient or residual fixture
// asserts bitwise equality (F114).
public class CurveFitScientificFixtureTests
{
    private readonly CurveRegressor _regressor = new();

    private const double TauScale = 2.8421709430404007e-14; // 2^-45
    private const double KappaScale = 1.4901161193847656e-8; // 2^-26

    [Fact]
    public void L1_ExactLineOnUniformCoordinates()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "an exact line on uniform coordinates must fit");
        CurveFitResult result = fit.Value;

        Assert.Equal(5, result.Count);
        Assert.Equal(2, result.Diagnostics.ParameterCount);
        Assert.Equal(2, result.Diagnostics.NumericalRank);
        Assert.Equal(3, result.ResidualDegreesOfFreedom);

        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);
        Assert.Equal(0d, result.TrainingXMin);
        Assert.Equal(4d, result.TrainingXMax);

        double coefficientBound = TauScale * Math.Max(1d, Math.Abs(7d));
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 7d) <= coefficientBound, "c0 must match 7 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 4d) <= coefficientBound, "c1 must match 4 within tau_coef");

        double residualBound = TauScale * Math.Max(1d, 11d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "every residual of an exact line must vanish within tau_resid");
        }

        Assert.True(Math.Abs(result.ResidualRootMeanSquare) <= residualBound, "RMS of an exact line must vanish");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void C1_ConstantResponseGivesZeroSlope()
    {
        ObservationSet observations = new([1d, 2d, 3d, 4d], [5d, 5d, 5d, 5d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a constant response is an admissible degree-one fit");
        CurveFitResult result = fit.Value;

        Assert.Equal(2.5d, result.CenterX);
        Assert.Equal(1.5d, result.ScaleX);

        double coefficientBound = TauScale * Math.Max(1d, 5d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 5d) <= coefficientBound, "c0 must match 5 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1]) <= coefficientBound, "c1 must vanish within tau_coef");

        double residualBound = TauScale * Math.Max(1d, 5d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "a constant response is reproduced exactly");
        }

        Assert.True(Math.Abs(result.ResidualRootMeanSquare) <= residualBound, "RMS must vanish for a constant response");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void OFF1_LargeOffsetKeepsTheNormalizedRecord()
    {
        ObservationSet observations = new([1e9, 1e9 + 1d, 1e9 + 2d], [3d, 5d, 7d], "meter", "newton");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a large coordinate offset must not degrade a degree-one fit");
        CurveFitResult result = fit.Value;

        Assert.Equal(1000000001d, result.CenterX);
        Assert.Equal(1d, result.ScaleX);
        Assert.Equal(1e9, result.TrainingXMin);
        Assert.Equal(1000000002d, result.TrainingXMax);

        double coefficientBound = TauScale * Math.Max(1d, 5d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 5d) <= coefficientBound, "c0 must be the centered value 5");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 2d) <= coefficientBound, "c1 must be the slope 2");

        // The published representation must NOT be the expanded original-coordinate intercept.
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] + 1999999997d) > 1d,
            "the expanded intercept -1999999997 must never be published (F113 normalized basis)");

        double residualBound = TauScale * Math.Max(1d, 7d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "the offset line is reproduced exactly");
        }

        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void IRR1_IrregularCoordinatesReuseTheExactLine()
    {
        ObservationSet observations = new([0d, 3d, 7d, 10d], [1d, 4d, 8d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "irregular spacing is admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(5d, result.CenterX);
        Assert.Equal(5d, result.ScaleX);

        double coefficientBound = TauScale * Math.Max(1d, 6d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 6d) <= coefficientBound, "c0 must match 6 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 5d) <= coefficientBound, "c1 must match 5 within tau_coef");

        double residualBound = TauScale * Math.Max(1d, 11d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "the irregular line is reproduced exactly");
        }

        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void UNO1_InputsAreNeverReordered()
    {
        ObservationSet observations = new([4d, 0d, 2d, 1d, 3d], [11d, 3d, 7d, 5d, 9d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "unordered observations are admissible");
        CurveFitResult result = fit.Value;

        for (int index = 0; index < result.Count; index++)
        {
            Assert.Equal(new double[] { 4d, 0d, 2d, 1d, 3d }[index], result.IndependentValues[index]);
        }

        // Order independence: the coefficients and normalization record match L1 exactly.
        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);

        double coefficientBound = TauScale * Math.Max(1d, 7d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 7d) <= coefficientBound, "c0 must match the L1 reference");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 4d) <= coefficientBound, "c1 must match the L1 reference");

        double residualBound = TauScale * Math.Max(1d, 11d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "residuals stay aligned to input order");
        }

        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa is order-independent");
    }

    [Fact]
    public void REP1_RepeatedCoordinatesStayFullRank()
    {
        ObservationSet observations = new([0d, 1d, 1d, 2d, 3d, 4d], [3d, 5d, 5d, 7d, 9d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a repeated coordinate is not a rank failure");
        CurveFitResult result = fit.Value;

        Assert.Equal(6, result.Count);
        Assert.Equal(2, result.Diagnostics.NumericalRank);
        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);

        double coefficientBound = TauScale * Math.Max(1d, 7d);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 7d) <= coefficientBound, "c0 must match the L1 reference");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 4d) <= coefficientBound, "c1 must match the L1 reference");

        double residualBound = TauScale * Math.Max(1d, 11d);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "the repeated line is reproduced exactly");
        }

        // The fixture records sigma = [1.059760110109515649, 0.936433932010511496].
        double referenceSigmaMaximum = 1.059760110109515649;
        double referenceSigmaMinimum = 0.936433932010511496;
        double kappaBound = KappaScale * Math.Max(1d, 1.131697681900766292);
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1.131697681900766292) <= kappaBound, "kappa must match the fixture within tau_kappa");

        double expectedRankTolerance = 6 * 2.2204460492503131e-16 * referenceSigmaMaximum;
        Assert.True(Math.Abs(result.Diagnostics.RankTolerance - expectedRankTolerance)
            <= KappaScale * expectedRankTolerance, "the published rank tolerance must match the fixture");
        Assert.True(referenceSigmaMinimum / result.Diagnostics.RankTolerance > 1e14,
            "the recorded rank margin (6.63e14) keeps classification independent of reference error");
    }

    [Fact]
    public void NOISY1_ExactRationalResidualsAndRms()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 12d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "a noisy line is admissible");
        CurveFitResult result = fit.Value;

        double coefficientBound = TauScale * Math.Max(1d, 7.2);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 7.2) <= coefficientBound, "c0 must match 36/5 within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - 4.4) <= coefficientBound, "c1 must match 22/5 within tau_coef");

        double residualBound = TauScale * Math.Max(1d, 12d);
        double[] expectedResiduals = [0.2, 0d, -0.2, -0.4, 0.4];
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index] - expectedResiduals[index]) <= residualBound,
                "each residual must match the exact rational within tau_resid");
        }

        double referenceRms = 0.28284271247461904;
        double rmsBound = TauScale * Math.Max(1d, referenceRms);
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - referenceRms) <= rmsBound, "RMS must match sqrt(2/25) within tau_rmse");
    }

    [Fact]
    public void SSE1_ExtremeFiniteResponsesRequireTheExactLimbPath()
    {
        double extreme = 1.7e308;
        ObservationSet observations = new([-1d, 0d, 1d], [extreme, 0d, extreme], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? "extreme finite responses remain admissible" : $"{fit.ErrorCode}: {fit.ErrorMessage}");
        CurveFitResult result = fit.Value;

        Assert.Equal(0d, result.CenterX);
        Assert.Equal(1d, result.ScaleX);

        double half = 5.666666666666666e307;
        double coefficientBound = TauScale * Math.Max(1d, 1.1333333333333334e308);
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - 1.1333333333333334e308) <= coefficientBound, "c0 must match 1.7e308*2/3");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1]) <= coefficientBound, "c1 must vanish within tau_coef");

        double[] expectedResiduals = [half, -2 * half, half];
        double residualBound = TauScale * Math.Max(1d, extreme);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index] - expectedResiduals[index]) <= residualBound,
                "each residual must match the extreme reference within tau_resid");
        }

        // A naive double SSE overflows to +infinity here; the exact limb accumulation does not.
        double referenceRms = 8.013876853447538e307;
        double rmsBound = TauScale * Math.Max(1d, referenceRms);
        Assert.True(double.IsFinite(result.ResidualRootMeanSquare), "the RMS of an overflowing SSE must still be finite");
        Assert.True(Math.Abs(result.ResidualRootMeanSquare - referenceRms) <= rmsBound, "RMS must match u*sqrt(2) within tau_rmse");
    }

    [Fact]
    public void SUB1_SubnormalResponsesKeepFullPrecision()
    {
        // F134: every response is subnormal, so an unscaled solve would carry subnormal
        // intermediates through the backend and lose precision. The response scale is chosen
        // from the actual magnitude, so the scaled responses are exact binary values and the
        // published coefficients keep the full relative precision of the fixture.
        double unit = Math.ScaleB(1d, -1030);
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [10 * unit, 12 * unit, 14 * unit, 16 * unit, 18 * unit], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "subnormal responses are admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);
        Assert.Equal(2, result.Diagnostics.NumericalRank);

        double referenceIntercept = 14 * unit;
        double referenceSlope = 4 * unit;
        double coefficientBound = TauScale * Math.Abs(referenceIntercept);
        Assert.True(coefficientBound > 0d, "the subnormal tolerance is a representable non-zero bound");
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - referenceIntercept) <= coefficientBound, "c0 must match 14u within tau_coef");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - referenceSlope) <= TauScale * Math.Abs(referenceSlope), "c1 must match 4u within tau_coef");

        double residualBound = TauScale * Math.Abs(18 * unit);
        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= residualBound, "the subnormal line is reproduced within tau_resid");
        }

        Assert.True(Math.Abs(result.ResidualRootMeanSquare) <= residualBound, "the subnormal RMS vanishes within tau_rmse");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    [Fact]
    public void NRC1_NonRepresentableNormalizedSlopeIsAFailure()
    {
        // F134 (final validation correction): the fixture is derived independently of the
        // implementation. x = [-1, -0.5, 0.5, 1] is already centered at 0 with scale 1, so the
        // normalized design is the identity normalization and the exact normalized-basis
        // coefficients are c0 = mean(y) = 0 and c1 = sum(x*y) / sum(x^2) = 3M / 2.5 = 1.2M with
        // M = double.MaxValue, i.e. 2.1328730305542841e308, which is above binary64. The response
        // scale is 2^1023, so the solve itself stays finite and only the recovery overflows.
        double max = double.MaxValue;
        ObservationSet observations = new([-1d, -0.5d, 0.5d, 1d], [-max, -max, max, max], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.CoefficientRecovery, attempt.Stage);
        Assert.Contains("parameter 1", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot be represented", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.FailureDiagnostics is not null, "the rank was computed before the recovery (F129)");
        Assert.True(attempt.FailureDiagnostics!.NumericalRank == 2, "the full rank was computed before the recovery");
        Assert.True(attempt.FailureDiagnostics!.ConditionNumberAvailable, "sigma minimum was validated before the recovery");
    }

    [Fact]
    public void MAXR1_ConstantMaximumResponseIsANumericalBoundary()
    {
        // Separately described numerical boundary, not the non-representability witness above:
        // a constant response at double.MaxValue has an exact intercept of DBL_MAX itself, but the
        // rescaling decomposition of the column-normalized solve value places the coefficient above
        // the binary64 range, so the recovery fails rather than publishing an infinite coefficient.
        double max = double.MaxValue;
        ObservationSet observations = new([0d, 2d], [max, max], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.CoefficientRecovery, attempt.Stage);
        Assert.Contains("parameter 0", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot be represented", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.FailureDiagnostics is not null, "the rank was computed before the recovery (F129)");
    }

    [Fact]
    public void MIN1_MinimumSubnormalResponsesAreNotSilentlyLost()
    {
        // F134 witness at the opposite end of the subnormal range: every response is a multiple
        // of the minimum positive subnormal 2^-1074 (5e-324). A kernel that flushed subnormal
        // responses to zero would publish zero coefficients, a zero RMS and a NonzeroUnderflow
        // warning; the actual-magnitude scale 2^-1072 keeps every scaled response exact.
        double unit = Math.ScaleB(1d, -1074);
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [unit, 2 * unit, 3 * unit, 4 * unit, 5 * unit], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "minimum-subnormal responses are admissible");
        CurveFitResult result = fit.Value;

        Assert.Equal(2d, result.CenterX);
        Assert.Equal(2d, result.ScaleX);
        Assert.Equal(2, result.Diagnostics.NumericalRank);

        double referenceIntercept = 3 * unit;
        double referenceSlope = 2 * unit;
        Assert.True(result.NormalizedCoefficients[0] != 0d, "the intercept keeps the non-zero subnormal response");
        Assert.True(result.NormalizedCoefficients[1] != 0d, "the slope keeps the non-zero subnormal response");
        Assert.True(Math.Abs(result.NormalizedCoefficients[0] - referenceIntercept) <= unit, "c0 matches 3u within one minimum subnormal");
        Assert.True(Math.Abs(result.NormalizedCoefficients[1] - referenceSlope) <= unit, "c1 matches 2u within one minimum subnormal");

        for (int index = 0; index < result.Count; index++)
        {
            Assert.True(Math.Abs(result.ResidualValues[index]) <= unit, "the minimum-subnormal line is reproduced within one subnormal unit");
        }

        Assert.True(result.ResidualRootMeanSquare <= unit, "the minimum-subnormal RMS vanishes within one subnormal unit");
        Assert.True(result.Diagnostics.Warnings.Length == 0, "no non-zero residual underflowed to zero");
        Assert.True(Math.Abs(result.Diagnostics.ConditionNumber - 1d) <= KappaScale, "kappa must match 1 within tau_kappa");
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }
}
