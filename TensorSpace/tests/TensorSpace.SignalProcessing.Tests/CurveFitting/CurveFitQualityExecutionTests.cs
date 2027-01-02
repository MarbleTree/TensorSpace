using System;
using System.Collections.Generic;
using System.Linq;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 7 (docs/T7.4-IMPLEMENTATION-PLAN.md): the six named execution sites of R-6 and the
// bounded-interval re-check inside every comparison, predicate and accumulation loop. The checkpoint
// observer and the elapsed-time provider are the internal ctor's observation hooks, exactly as the
// accepted T7 execution suites use them for the regressor.
public class CurveFitQualityExecutionTests
{
    private readonly CurveRegressor _regressor = new();

    private static readonly double[] _xs = [0d, 1d, 2d, 3d, 4d];
    private static readonly double[] _ys = [1.5d, 1.5d, 2.5d, 4.5d, 5d];

    private static NumericContext Context(int maxIterations = 1_000_000, TimeSpan? deadline = null)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, 16, deadline));
    }

    private static NumericContext TimedContext()
    {
        return new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromMilliseconds(1)));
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

    [Fact]
    public void TheCheckpointsAreVisitedInTheDeclaredOrder()
    {
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(),
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(
            new[]
            {
                "analysis preflight",
                "resource admission",
                "compatibility validation",
                "verification predicate",
                "metric accumulation",
                "analysis result publication",
            },
            visited.ToArray());
    }

    [Fact]
    public void TheIdentityTierStillNamesTheVerificationSite()
    {
        // R-6: the site is a checkpoint, not a scan. Identity subsumes the comparisons, but the named
        // site still runs, so the checkpoint sequence is identical for both tiers.
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(),
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(6, visited.Count);
        Assert.Contains("verification predicate", visited);
        Assert.Equal(CurveSourceVerificationVerdict.VerifiedByRetention, analysis.Value.SourceVerification);
    }

    [Fact]
    public void AResidualOnlySelectionSkipsTheVerificationSite()
    {
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.SumOfResidualSquares | CurveFitQualitySelection.MeanAbsoluteError),
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.DoesNotContain("verification predicate", visited);
        Assert.Equal(
            new[] { "analysis preflight", "resource admission", "compatibility validation", "metric accumulation", "analysis result publication" },
            visited.ToArray());
    }

    [Fact]
    public void ANoneSelectionSkipsVerificationAndAccumulation()
    {
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(phase => visited.Add(phase));
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(CurveFitQualitySelection.None),
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(
            new[] { "analysis preflight", "resource admission", "compatibility validation", "analysis result publication" },
            visited.ToArray());
        Assert.Equal(CurveSourceVerificationVerdict.NotRequested, analysis.Value.SourceVerification);
    }

    [Fact]
    public void CancellationAtTheMetricSiteDiscardsEveryMetric()
    {
        // P-18: an interruption inside the metric phase publishes a failure with no metric, and keeps
        // only the warnings established before it (P-17b).
        List<string> visited = [];
        using CancellationTokenSource cancellation = new();
        CurveFitQualityAnalyzer analyzer = new(phase =>
        {
            visited.Add(phase);
            if (phase == "metric accumulation")
            {
                cancellation.Cancel();
            }
        });
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(),
            new NumericContext(cancellationToken: cancellation.Token, budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30))));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, analysis.ErrorCode);
        Assert.Contains("metric accumulation", analysis.ErrorMessage);
        Assert.Equal(new[] { CurveModelErrorCodes.SourceIdentityUnverified }, analysis.Warnings.Select(warning => warning.Code).ToArray());
        Assert.DoesNotContain("analysis result publication", visited);
    }

    [Fact]
    public void TheDeadlineAtPublicationDiscardsTheCompletedResult()
    {
        // P-12 step 11: the final checkpoint runs after the complete result and its warning wrapper
        // exist, so an interruption there publishes nothing at all.
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(
            phase => visited.Add(phase),
            phase => phase == "analysis result publication" ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero);
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(),
            TimedContext());

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, analysis.ErrorCode);
        Assert.Contains("analysis result publication", analysis.ErrorMessage);
        Assert.Equal("analysis result publication", visited[visited.Count - 1]);
        Assert.True(analysis.Warnings.IsEmpty, "the completed result's warning collection is discarded (P-18)");
    }

    [Fact]
    public void CancellationAtTheVerificationSiteStopsBeforeAccumulation()
    {
        List<string> visited = [];
        using CancellationTokenSource cancellation = new();
        CurveFitQualityAnalyzer analyzer = new(phase =>
        {
            visited.Add(phase);
            if (phase == "verification predicate")
            {
                cancellation.Cancel();
            }
        });
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: false);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(_xs, _ys),
            new CurveFitQualityOptions(),
            new NumericContext(cancellationToken: cancellation.Token, budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30))));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, analysis.ErrorCode);
        Assert.Contains("verification predicate", analysis.ErrorMessage);
        Assert.DoesNotContain("metric accumulation", visited);
        Assert.True(analysis.Warnings.IsEmpty, "the verification site precedes the metric phase (P-17a)");
    }

    [Fact]
    public void TheBoundedIntervalRechecksInsideAccumulation()
    {
        // R-6: inside an accumulation loop the execution check runs once per 4096 elements, so a
        // 5000-observation fit re-enters the named site rather than checking only once.
        int count = 5_000;
        double[] xs = [.. Enumerable.Range(0, count).Select(index => (double)index)];
        double[] ys = [.. Enumerable.Range(0, count).Select(index => 1.0 + 0.5 * index)];
        CurveFitResult fit = Fit(xs, ys, degree: 1, retainSource: false);

        int accumulationVisits = 0;
        CurveFitQualityAnalyzer analyzer = new(
            phase =>
            {
                if (phase == "metric accumulation")
                {
                    accumulationVisits++;
                }
            },
            phase => phase == "metric accumulation" && accumulationVisits >= 3 ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            Observations(xs, ys),
            new CurveFitQualityOptions(),
            new NumericContext(budget: new NumericBudget(10_000_000, 16, TimeSpan.FromMilliseconds(1))));

        Assert.False(analysis.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, analysis.ErrorCode);
        Assert.Contains("metric accumulation", analysis.ErrorMessage);
        Assert.True(accumulationVisits >= 3, "the source loop and the residual loop each re-check at 4096");
    }

    [Fact]
    public void WithoutADeadlineTheClockIsNeverConsulted()
    {
        int clockProbes = 0;
        List<string> visited = [];
        CurveFitQualityAnalyzer analyzer = new(
            phase => visited.Add(phase),
            _ =>
            {
                clockProbes++;
                return TimeSpan.Zero;
            });
        CurveFitResult fit = Fit(_xs, _ys, degree: 1, retainSource: true);

        NumericResult<CurveFitQualityResult> analysis = analyzer.Analyze(
            fit,
            fit.Source!,
            new CurveFitQualityOptions(),
            Context());
        if (!analysis.IsSuccess)
        {
            Assert.Fail($"the analysis must succeed: {analysis.ErrorCode} {analysis.ErrorMessage}");
        }

        Assert.Equal(6, visited.Count);
        Assert.Equal(0, clockProbes);
    }
}
