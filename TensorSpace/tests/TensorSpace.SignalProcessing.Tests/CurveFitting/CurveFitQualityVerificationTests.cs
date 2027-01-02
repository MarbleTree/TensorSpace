using System;
using System.Collections.Immutable;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 4 (docs/T7.4-IMPLEMENTATION-PLAN.md): the source-verification surface of design §3.4 S-4..S-6
// and the ordered compatibility rule P-16a. Every fit is produced by the accepted CurveRegressor, and the
// retained reference is the regressor's own `fit.Source`, so each case exercises the real identity tier
// rather than a hand-built carrier (condition B).
public class CurveFitQualityVerificationTests
{
    private readonly CurveRegressor _regressor = new();

    private static readonly double[] _xs = [0d, 1d, 2d, 3d, 4d];
    private static readonly double[] _ys = [1.5d, 1.5d, 2.5d, 4.5d, 5d];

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

    private ObservationSet Observations(double[] xs, double[] ys, string independentUnit = "sample", string dependentUnit = "unit")
    {
        return new ObservationSet(xs, ys, independentUnit, dependentUnit);
    }

    private NumericResult<CurveFitQualityResult> Analyze(CurveFitResult fit, ObservationSet observations, CurveFitQualityOptions options)
    {
        return new CurveFitQualityAnalyzer().Analyze(fit, observations, options, Context());
    }

    private void Succeeded(NumericResult<CurveFitQualityResult> analysis)
    {
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }
    }

    // One ulp upward for a positive finite value, by walking the IEEE bit pattern.
    private static double NextUp(double value)
    {
        return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + 1);
    }

    [Fact]
    public void AutomaticVerifiesByRetentionWhenTheCallerIsTheRetainedSource()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, fit.Source!, new CurveFitQualityOptions());
        Succeeded(analysis);

        Assert.Equal(CurveSourceVerificationVerdict.VerifiedByRetention, analysis.Value.SourceVerification);
        Assert.True(analysis.Warnings.IsEmpty, "an established identity attaches no warning");
    }

    [Fact]
    public void AutomaticRejectsAForeignCallerEvenWhenItsContentsAreEqual()
    {
        // F160: a retained reference that is not the supplied object is a hard rejection. Equal contents
        // do not rescue it, and the predicate is not attempted to soften the verdict.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, Observations(_xs, _ys), new CurveFitQualityOptions());

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("not the immutable instance the fit retained", analysis.ErrorMessage);
        Assert.True(analysis.Warnings.IsEmpty, "a hard rejection is an error, not a warning (P-17a)");
    }

    [Fact]
    public void ReferenceIdentityRejectsAFitThatRetainedNothing()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ReferenceIdentity));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("did not retain its consumed", analysis.ErrorMessage);
    }

    [Fact]
    public void ReferenceIdentityRejectsAForeignRetainedSource()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ReferenceIdentity));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("not the immutable instance the fit retained", analysis.ErrorMessage);
    }

    [Fact]
    public void AutomaticFallsBackToThePredicateOnlyWhenNothingWasRetained()
    {
        // S-4 row 3: Automatic is the only mode that may use the predicate, and it does so precisely when
        // no retained reference exists at all. The verdict is the weaker one and says so.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        NumericResult<CurveFitQualityResult> analysis = Analyze(fit, Observations(_xs, _ys), new CurveFitQualityOptions());
        Succeeded(analysis);

        Assert.Equal(CurveSourceVerificationVerdict.ConsistentNotVerified, analysis.Value.SourceVerification);
        Assert.Equal(
            new[] { CurveModelErrorCodes.SourceIdentityUnverified },
            analysis.Warnings.Select(warning => warning.Code).ToArray());
    }

    [Fact]
    public void ThePredicateRunsEvenWhenTheCallerIsTheRetainedSource()
    {
        // Condition B: an explicit ConsistencyPredicate request performs the declared verification path
        // even when the retained source is the supplied object, so the identity is never claimed.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate),
            Context());
        Succeeded(analysis);

        Assert.Equal(CurveSourceVerificationVerdict.ConsistentNotVerified, analysis.Value.SourceVerification);
        Assert.Equal(
            new[] { CurveModelErrorCodes.SourceIdentityUnverified },
            analysis.Warnings.Select(warning => warning.Code).ToArray());
        Assert.Contains("verification predicate", visited);
    }

    [Fact]
    public void ThePredicateRejectsObservationsInconsistentWithTheStoredResiduals()
    {
        // S-2: the predicate is the accepted residual-consistency rule, evaluated bitwise. One ulp of
        // drift in a single observation is enough to break it.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        double[] drifted = [.. _ys];
        drifted[0] = NextUp(drifted[0]);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, drifted),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("Residual-consistency verification failed at index 0", analysis.ErrorMessage);
    }

    [Fact]
    public void TheCoordinateComparisonIsBitwiseNotValueEquality()
    {
        // P-16a: signed zero is not a don't-care on this surface. -0.0 == 0.0 is true, but the ordered
        // bitwise comparison of the coordinates rejects the pair.
        CurveFitResult fit = Fit([0d, 1d, 2d], [2d, 4d, 6d], degree: 0, retainSource: false);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations([-0d, 1d, 2d], [2d, 4d, 6d]),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("coordinate at index 0", analysis.ErrorMessage);
    }

    [Fact]
    public void ACountDisagreementPrecedesTheUnitComparison()
    {
        // S-6: the ordered rule is count, then both units, then the coordinates. A caller that disagrees
        // on both reports the count, because the comparison is made before any observation is read.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations([0d, 1d, 2d], [1d, 2d, 3d], "other", "measure"),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("count 3 does not match the fit count 5", analysis.ErrorMessage);
        Assert.DoesNotContain("unit spelling", analysis.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnIndependentUnitDisagreementIsRejected()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, _ys, "other", "unit"),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("independent-unit spelling", analysis.ErrorMessage);
    }

    [Fact]
    public void ADependentUnitDisagreementIsRejected()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, _ys, "sample", "measure"),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("dependent-unit spelling", analysis.ErrorMessage);
    }

    [Fact]
    public void TheIdentityTierStillPaysTheStepSixUnitEvidence()
    {
        // F169 D-4: compatibility validation is step 6 and runs for the identity tier too, so a caller
        // whose units differ is reported by the unit rule rather than by the step-8 identity rule.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations(_xs, _ys, "other", "measure"),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ReferenceIdentity));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("independent-unit spelling", analysis.ErrorMessage);
    }

    [Fact]
    public void AResidualOnlySelectionNeverVerifiesEvenAgainstContradictoryObservations()
    {
        // S-5: verification is metric-selection-dependent. The supplied observations contradict the
        // stored residuals outright, and nothing is verified or warned.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            Observations([9d, 8d], [7d, 6d], "other", "measure"),
            new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares | CurveFitQualitySelection.MeanAbsoluteError));
        Succeeded(analysis);

        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, analysis.Value.SourceVerification);
        Assert.True(analysis.Warnings.IsEmpty);
    }

    [Fact]
    public void VerificationPrecedesAccumulation()
    {
        // F167: a rejected source accumulates nothing, so the metric checkpoint is never reached.
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        double[] drifted = [.. _ys];
        drifted[2] = NextUp(drifted[2]);
        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(_xs, drifted),
            new CurveFitQualityOptions(CurveFitQualitySelection.All, CurveSourceVerificationMode.ConsistencyPredicate),
            Context());

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceSeriesMismatch, analysis.ErrorCode);
        Assert.Contains("verification predicate", visited);
        Assert.DoesNotContain("metric accumulation", visited);
        Assert.True(analysis.Warnings.IsEmpty, "the predicate rejection is a validation-stage failure");
    }

    [Fact]
    public void NonFiniteCallerObservationsAreRejectedOnlyWhenTheSourceIsNeeded()
    {
        // P-12 step 7: the observation scan runs only for a source-dependent selection, so the same
        // non-finite observation is harmless for a residual-only request.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        double[] poisoned = [.. _ys];
        poisoned[1] = double.NaN;

        NumericResult<CurveFitQualityResult> sourceDependent = Analyze(
            fit,
            Observations(_xs, poisoned),
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate));
        Assert.False(sourceDependent.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.NonFiniteInput, sourceDependent.ErrorCode);
        Assert.Contains("observation 1 is not finite", sourceDependent.ErrorMessage);

        NumericResult<CurveFitQualityResult> residualOnly = Analyze(
            fit,
            Observations(_xs, poisoned),
            new CurveFitQualityOptions(CurveFitQualitySelection.MeanAbsoluteError));
        Succeeded(residualOnly);
        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, residualOnly.Value.SourceVerification);
    }
}
