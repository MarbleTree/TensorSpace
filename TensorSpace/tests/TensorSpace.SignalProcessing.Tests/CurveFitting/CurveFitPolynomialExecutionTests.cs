using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2 section 4.1 (docs/T7.2-CP0-DESIGN.md): the checkpoint inventory of the generalized kernel is
// the accepted one plus four degree-dependent sites, and the invocation totals are
// N*p + 9N + 3p + 11 for Fit and one more for Attempt. Retention adds only the p - 1
// descending-order validations of P-9; the FullArray copy itself is not a checkpoint site.
public class CurveFitPolynomialExecutionTests
{
    [Fact]
    public void FitVisitsTheDegreeDependentCheckpoints()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        Assert.Equal("preflight", visited[0]);
        Assert.Equal("result publication", visited[visited.Count - 1]);
        Assert.True(visited.Count == 80, "N*p + 9N + 3p + 11 = 5*2 + 45 + 6 + 11");

        // The degree-dependent sites introduced by T7.2.
        Assert.Contains("design-column norm calculation", visited);
        Assert.Contains("design matrix population", visited);
        Assert.Contains("SVD singular-value validation", visited);
        Assert.Contains("numerical-rank classification", visited);
        Assert.Contains("coefficient rescaling", visited);
        Assert.Contains("exact residual RMS", visited);

        // The curve kernel has no solver-diagnostic publication site, unlike the harmonic kernel.
        Assert.DoesNotContain("solver diagnostics publication", visited);
        Assert.DoesNotContain("attempt publication", visited);
    }

    [Fact]
    public void AttemptAddsExactlyOnePublicationCheckpoint()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveFitAttempt attempt = regressor.Attempt(observations, new CurveFitOptions(degree: 2), Context());

        Assert.True(attempt.Success, "the wrapper completes when the deadline is never exceeded");
        Assert.True(visited.Count == 81, "Attempt is Fit plus the attempt publication checkpoint");
        Assert.Equal("attempt publication", visited[visited.Count - 1]);
    }

    [Fact]
    public void CheckpointTotalsFollowThePredeclaredShapeTable()
    {
        // Section 4.1: Fit performs N*p + 9N + 3p + 11 checkpoint invocations at every shape.
        Assert.Equal(44, CountCheckpoints(0, 3));
        Assert.Equal(72, CountCheckpoints(1, 5));
        Assert.Equal(80, CountCheckpoints(2, 5));
        Assert.Equal(88, CountCheckpoints(3, 5));
        Assert.Equal(176, CountCheckpoints(6, 9));
        Assert.Equal(68, CountCheckpoints(2, 4));
        Assert.Equal(104, CountCheckpoints(2, 7));
    }

    [Fact]
    public void RetentionAddsOnlyTheOrderingValidations()
    {
        int baseCount = CountCheckpoints(2, 5);
        int extremaCount = CountCheckpoints(2, 5, CurveSingularValueRetention.Extrema);
        int fullArrayCount = CountCheckpoints(2, 5, CurveSingularValueRetention.FullArray);

        // P-9 validates p - 1 descending pairs at p = 3; the FullArray copy is not a checkpoint site.
        Assert.True(extremaCount == baseCount + 2, "Extrema adds p - 1 = 2 ordering validations");
        Assert.True(fullArrayCount == baseCount + 2, "FullArray adds the same p - 1 = 2 ordering validations");
    }

    [Fact]
    public void TheEntryProbePrecedesTheDegreeGuard()
    {
        // N-3: the preflight execution probe runs before the degree guard, so an entry deadline on
        // an admissible degree-two fit is curve.time_budget_exceeded at InputValidation, never
        // curve.invalid_degree at DegreeRejection.
        CurveRegressor regressor = new(phase => TimeSpan.FromMilliseconds(1));
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveFitAttempt attempt = regressor.Attempt(
            observations,
            new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.FullArray },
            TimedContext());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.InputValidation, attempt.Stage);
        Assert.True(attempt.SolverDiagnostics is null, "no singular value was validated, so nothing is retained");
    }

    [Fact]
    public void ADeadlineAfterRankRejectionStillPublishesRetainedSingularValues()
    {
        // P-8: retention publishes from SingularValueValidation onward, so a deadline at the rank
        // decision still carries the validated extrema.
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return phase == "numerical-rank classification" ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 1d, 1d, 0d], [1d, 2d, 3d, 4d, 5d], "sample", "unit");

        CurveFitAttempt attempt = regressor.Attempt(
            observations,
            new CurveFitOptions(degree: 2) with { SingularValueRetention = CurveSingularValueRetention.Extrema },
            TimedContext());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.RankRejection, attempt.Stage);
        Assert.Equal("numerical-rank classification", visited[visited.Count - 1]);
        Assert.True(attempt.SolverDiagnostics is not null, "the singular values were validated before the rank decision");
    }

    private static int CountCheckpoints(int degree, int sampleCount, CurveSingularValueRetention retention = CurveSingularValueRetention.None)
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });

        double[] coordinates = new double[sampleCount];
        double[] responses = new double[sampleCount];
        for (int index = 0; index < sampleCount; index++)
        {
            coordinates[index] = index;
            responses[index] = 1d + index;
        }

        ObservationSet observations = new(coordinates, responses, "sample", "unit");
        CurveFitOptions options = new CurveFitOptions(degree: degree) with { SingularValueRetention = retention };
        NumericResult<CurveFitResult> fit = regressor.Fit(observations, options, Context());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        return visited.Count;
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static NumericContext TimedContext()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(1)));
    }
}
