using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// Execution checkpoints: every phase name below is a CheckExecution site in the shared kernel.
// The elapsed-time provider is the observation hook for those checkpoints.
public class CurveFitExecutionTests
{
    [Fact]
    public void FitVisitsCheckpointsInDeclaredOrder()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        Assert.Equal("preflight", visited[0]);
        Assert.Equal("result publication", visited[visited.Count - 1]);
        Assert.Contains("QR factorization completion", visited);
        Assert.Contains("SVD singular-value validation", visited);
        Assert.Contains("exact residual RMS", visited);
        Assert.DoesNotContain("attempt publication", visited);
    }

    [Fact]
    public void AttemptAddsThePublicationCheckpoint()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");

        CurveFitAttempt attempt = regressor.Attempt(observations, new CurveFitOptions(), Context());

        Assert.True(attempt.Success, "the wrapper completes when the deadline is never exceeded");
        Assert.Equal("attempt publication", visited[visited.Count - 1]);
        Assert.Equal(visited.Count - 1, visited.FindIndex(phase => phase == "attempt publication"));
    }

    [Fact]
    public void FitDeadlineExpiresAtTheNamedSvdPhase()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return phase == "SVD completion" ? TimeSpan.FromSeconds(1) : TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(), TimedContext());

        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, fit.ErrorCode);
        Assert.Contains("SVD completion", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("SVD completion", visited[visited.Count - 1]);
        Assert.DoesNotContain("QR least-squares solve dispatch", visited);
        Assert.Single(visited, phase => phase == "SVD completion");
    }

    [Fact]
    public void FitDeadlineExpiresAtTheResultPublicationCheckpoint()
    {
        // F131: the final checkpoint runs after the complete NumericResult<CurveFitResult> wrapper
        // exists, so an interruption there discards the whole wrapper and publishes nothing.
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return phase == "result publication" ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(), TimedContext());

        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, fit.ErrorCode);
        Assert.Contains("result publication", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("result publication", visited[visited.Count - 1]);
        Assert.Single(visited, phase => phase == "result publication");
    }

    [Fact]
    public void AttemptDeadlineExpiresAtThePublicationCheckpoint()
    {
        CurveRegressor regressor = new(phase => phase == "attempt publication" ? TimeSpan.FromMilliseconds(1) : TimeSpan.Zero);
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");

        CurveFitAttempt attempt = regressor.Attempt(observations, new CurveFitOptions(), TimedContext());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.TimeBudget, attempt.Stage);
        Assert.Contains("attempt publication", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.FailureDiagnostics is null, "a deadline failure publishes no payload (F129.2)");
        Assert.True(attempt.Result is null, "the completed fit is discarded when publication cancels");
    }

    [Fact]
    public void FitWithoutDeadlineIgnoresTheElapsedProvider()
    {
        CurveRegressor regressor = new(_ => TimeSpan.FromMinutes(30));
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");
        NumericContext context = NoDeadlineContext();

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(), context);

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
    }

    [Fact]
    public void FitCancellationIsCheckedAtPreflight()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<CurveFitResult> fit = regressor.Fit(observations, new CurveFitOptions(), new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.CancellationRequested, fit.ErrorCode);
        Assert.Contains("preflight", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(visited.Count == 0, "cancellation is observed before the deadline probe, so no phase clock is consulted");
    }

    [Fact]
    public void AttemptCancellationStopsBeforeAnyNumericalWork()
    {
        List<string> visited = [];
        CurveRegressor regressor = new(phase =>
        {
            visited.Add(phase);
            return TimeSpan.Zero;
        });
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        CurveFitAttempt attempt = regressor.Attempt(observations, new CurveFitOptions(), new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.CancellationRequested, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.Cancellation, attempt.Stage);
        Assert.True(visited.Count == 0, "cancellation is observed before the deadline probe, so no phase clock is consulted");
        Assert.True(attempt.FailureDiagnostics is null, "cancellation publishes no payload (F129.2)");
    }

    private static NumericContext Context(int maxIterations = 100_000, int maxMemoryMegabytes = 16)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static NumericContext TimedContext()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(1)));
    }

    private static NumericContext NoDeadlineContext()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, null));
    }
}
