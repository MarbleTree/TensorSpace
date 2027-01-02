using System;
using System.Collections.Generic;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 6 (docs/T7.4-IMPLEMENTATION-PLAN.md): admission against AnalysisEstimateVersion = 5. The
// boundary fixtures are derived from the same closed form the independent reference machine-derives, and
// every fit is a real CurveRegressor fit so the admission decision is the one the public path takes.
public class CurveFitQualityAdmissionTests
{
    private readonly CurveRegressor _regressor = new();

    private static readonly double[] _xs = [0d, 1d, 2d, 3d, 4d];
    private static readonly double[] _ys = [1.5d, 1.5d, 2.5d, 4.5d, 5d];

    // observations.IndependentUnit + observations.DependentUnit + fit.IndependentUnit + fit.DependentUnit
    // for the "sample"/"unit" pair this operation's fixtures use.
    private const long UnitCharacters = 20L;

    private CurveFitResult Fit(double[] xs, double[] ys, int degree, bool retainSource)
    {
        ObservationSet observations = new(xs, ys, "sample", "unit");
        NumericResult<CurveFitResult> fit = _regressor.Fit(
            observations,
            new CurveFitOptions(degree: degree, retainSource: retainSource),
            Budget(1_000_000));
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

    private static NumericContext Budget(int maxIterations, int maxMemoryMegabytes = 16)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private NumericResult<CurveFitQualityResult> Analyze(CurveFitResult fit, ObservationSet observations, CurveFitQualityOptions options, int maxIterations, int maxMemoryMegabytes = 16)
    {
        return new CurveFitQualityAnalyzer().Analyze(fit, observations, options, Budget(maxIterations, maxMemoryMegabytes));
    }

    [Fact]
    public void TheWorkBoundaryIsExactOnTheIdentityTier()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        long estimate = CurveResourceEstimator.AnalysisWorkUnits(fit.Count, UnitCharacters, CurveFitQualitySelection.All, false);
        Assert.Equal(47_046L, estimate);

        NumericResult<CurveFitQualityResult> admitted = Analyze(fit, fit.Source!, new CurveFitQualityOptions(), (int)estimate);
        if (!admitted.IsSuccess)
        {
            Assert.Fail($"the estimate itself must be admitted: {admitted.ErrorCode} {admitted.ErrorMessage}");
        }

        NumericResult<CurveFitQualityResult> rejected = Analyze(fit, fit.Source!, new CurveFitQualityOptions(), (int)estimate - 1);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Equal($"Estimated analysis work v5 {estimate} exceeds MaxIterations {estimate - 1}.", rejected.ErrorMessage);
    }

    [Fact]
    public void AnAdmissionFailureStopsBeforeValidationAndPublishesNothing()
    {
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> rejected = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(),
            Budget(1));

        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("resource admission", visited);
        Assert.DoesNotContain("compatibility validation", visited);
        Assert.DoesNotContain("metric accumulation", visited);
        Assert.True(rejected.Warnings.IsEmpty, "an admission failure publishes no warning (P-17a)");
    }

    [Fact]
    public void EverySelectionIsAdmittedByTheMinimumLegalMemoryBudget()
    {
        // R-8: the memory comparison is in bytes against MaxMemoryMegabytes. The version-5 ceiling is
        // 6672 bytes, so the smallest legal budget (one megabyte) admits every selection, which is what
        // makes the memory arm of the guard defensive rather than executable.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        for (int bits = 0; bits <= 15; bits++)
        {
            CurveFitQualitySelection selection = (CurveFitQualitySelection)bits;
            if ((selection & (CurveFitQualitySelection.TotalSumOfSquares | CurveFitQualitySelection.CoefficientOfDetermination)) != 0)
            {
                // NotRequested cannot satisfy a source-dependent metric, so use the predicate tier here.
                CurveFitQualityOptions options = new(selection, CurveSourceVerificationMode.ConsistencyPredicate);
                NumericResult<CurveFitQualityResult> analysis = Analyze(fit, Observations(_xs, _ys), options, 1_000_000, 1);
                if (!analysis.IsSuccess)
                {
                    Assert.Fail($"selection {bits} must be admitted at one megabyte: {analysis.ErrorCode} {analysis.ErrorMessage}");
                }
            }
            else
            {
                NumericResult<CurveFitQualityResult> analysis = Analyze(fit, fit.Source!, new CurveFitQualityOptions(selection), 1_000_000, 1);
                if (!analysis.IsSuccess)
                {
                    Assert.Fail($"selection {bits} must be admitted at one megabyte: {analysis.ErrorCode} {analysis.ErrorMessage}");
                }
            }

            Assert.True(CurveResourceEstimator.AnalysisMemoryBytes(selection) <= 6_672L);
        }
    }

    [Fact]
    public void TheConflictProbePrecedesAdmission()
    {
        // F169 D-2: an unsatisfiable request is reported before any resource is admitted, so the error
        // code is the conflict rather than the budget.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.NotRequested),
            1);

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.SourceVerificationRequired, analysis.ErrorCode);
    }

    [Fact]
    public void ThePreflightCheckpointPrecedesAdmission()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> analysis = new CurveFitQualityAnalyzer().Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(),
            new NumericContext(
                cancellationToken: cancellation.Token,
                budget: new NumericBudget(1, 16, TimeSpan.FromSeconds(30))));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, analysis.ErrorCode);
        Assert.Contains("analysis preflight", analysis.ErrorMessage);
    }

    [Fact]
    public void TheEstimateUsesTheFitCountAndNotTheCallerCount()
    {
        // N-17: the estimate is charged against fit.Count. A three-observation caller against a
        // five-observation fit is still charged for five, so the five-based boundary admits the request
        // and the three-based boundary rejects it with the five-based figure in the message.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityOptions maeOnly = new(CurveFitQualitySelection.MeanAbsoluteError);
        long fiveBased = CurveResourceEstimator.AnalysisWorkUnits(5, UnitCharacters, CurveFitQualitySelection.MeanAbsoluteError, false);
        long threeBased = CurveResourceEstimator.AnalysisWorkUnits(3, UnitCharacters, CurveFitQualitySelection.MeanAbsoluteError, false);
        Assert.True(fiveBased > threeBased);

        NumericResult<CurveFitQualityResult> admitted = Analyze(fit, Observations([0d, 1d, 2d], [1d, 2d, 3d]), maeOnly, (int)fiveBased);
        if (!admitted.IsSuccess)
        {
            Assert.Fail($"the fit-count estimate must be admitted: {admitted.ErrorCode} {admitted.ErrorMessage}");
        }

        NumericResult<CurveFitQualityResult> rejected = Analyze(fit, Observations([0d, 1d, 2d], [1d, 2d, 3d]), maeOnly, (int)threeBased);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains($"Estimated analysis work v5 {fiveBased} exceeds MaxIterations {threeBased}.", rejected.ErrorMessage);
    }

    [Fact]
    public void AnExplicitPredicateRequestPaysThePredicateTierOnTheRetainedSource()
    {
        // Condition B, estimator side: the caller asked for the predicate, so the coordinate comparison
        // and the predicate are charged even though the retained source is the supplied object. The
        // identity-tier boundary is therefore six units per element too small.
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        CurveFitQualityOptions options = new(CurveFitQualitySelection.TotalSumOfSquares, CurveSourceVerificationMode.ConsistencyPredicate);
        long identityTier = CurveResourceEstimator.AnalysisWorkUnits(fit.Count, UnitCharacters, CurveFitQualitySelection.TotalSumOfSquares, false);
        long predicateTier = CurveResourceEstimator.AnalysisWorkUnits(fit.Count, UnitCharacters, CurveFitQualitySelection.TotalSumOfSquares, true);
        Assert.Equal(identityTier + (6L * fit.Count), predicateTier);

        NumericResult<CurveFitQualityResult> rejected = Analyze(fit, fit.Source!, options, (int)identityTier);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);

        NumericResult<CurveFitQualityResult> admitted = Analyze(fit, fit.Source!, options, (int)predicateTier);
        if (!admitted.IsSuccess)
        {
            Assert.Fail($"the predicate-tier estimate must be admitted: {admitted.ErrorCode} {admitted.ErrorMessage}");
        }

        Assert.Equal(CurveSourceVerificationVerdict.ConsistentNotVerified, admitted.Value.SourceVerification);
    }

    [Fact]
    public void AutomaticWithNoRetainedSourcePaysThePredicateTier()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);
        long predicateTier = CurveResourceEstimator.AnalysisWorkUnits(fit.Count, UnitCharacters, CurveFitQualitySelection.All, true);
        NumericResult<CurveFitQualityResult> admitted = Analyze(fit, Observations(_xs, _ys), new CurveFitQualityOptions(), (int)predicateTier);
        if (!admitted.IsSuccess)
        {
            Assert.Fail($"the predicate-tier estimate must be admitted: {admitted.ErrorCode} {admitted.ErrorMessage}");
        }

        NumericResult<CurveFitQualityResult> rejected = Analyze(fit, Observations(_xs, _ys), new CurveFitQualityOptions(), (int)predicateTier - 1);
        Assert.False(rejected.IsSuccess);
        Assert.Contains("Estimated analysis work v5", rejected.ErrorMessage);
    }

    [Fact]
    public void TheRejectionNamesTheVersionFiveEstimateOnly()
    {
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);
        NumericResult<CurveFitQualityResult> rejected = Analyze(fit, fit.Source!, new CurveFitQualityOptions(), 1);
        Assert.Contains("v5", rejected.ErrorMessage);
        Assert.DoesNotContain("v4", rejected.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("v3", rejected.ErrorMessage, StringComparison.Ordinal);
    }
}
