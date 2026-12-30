using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// F129: CurveFitFailureDiagnostics is published exactly when the trace computed the numerical
// rank. Availability is never derived from the failure-stage ordinal, and no payload is ever
// attached to a cancellation, deadline or resource failure.
public class CurveFitAttemptTests
{
    private readonly CurveRegressor _regressor = new();

    [Fact]
    public void Attempt_MirrorsFitOnTheSuccessPath()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, "the shared kernel must succeed");
        Assert.True(attempt.Success, "the wrapper must agree with Fit");
        Assert.True(attempt.Result is not null, "a successful attempt carries the result");
        Assert.Equal(CurveFitFailureStage.ResultPublication, attempt.Stage);
        Assert.True(attempt.FailureCode is null, "a successful attempt carries no failure code");
        Assert.True(attempt.FailureMessage is null, "a successful attempt carries no failure message");
        Assert.True(attempt.FailureDiagnostics is null, "a successful attempt carries no failure diagnostics");

        Assert.Equal(fit.Value.NormalizedCoefficients[0], attempt.Result.NormalizedCoefficients[0]);
        Assert.Equal(fit.Value.NormalizedCoefficients[1], attempt.Result.NormalizedCoefficients[1]);
        Assert.Equal(fit.Value.ResidualRootMeanSquare, attempt.Result.ResidualRootMeanSquare);
        Assert.Equal(fit.Value.Count, attempt.Result.Count);
    }

    [Fact]
    public void Attempt_DegenerateRangePublishesNoPayload()
    {
        ObservationSet observations = new([2d, 2d, 2d], [1d, 2d, 3d], "sample", "unit");

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.CoordinateNormalization, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null,
            "no singular value was computed, so RankComputed is false (F129)");
    }

    [Fact]
    public void Attempt_ResidualOverflowPublishesPayload()
    {
        double extreme = double.MaxValue;
        ObservationSet observations = new([0d, 1d, 2d], [extreme, -extreme, extreme], "sample", "unit");

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        AssertFailure(fit, CurveFitErrorCodes.NumericalFailure);
        Assert.Contains("residual", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitFailureStage.ResidualAssembly, attempt.Stage);
        CurveFitFailureDiagnostics? diagnostics = attempt.FailureDiagnostics;
        Assert.True(diagnostics is not null, "the rank was computed before the failure, so the payload is published (F129)");
        Assert.Equal(2, diagnostics!.NumericalRank);
        Assert.True(diagnostics!.RankTolerance > 0 && double.IsFinite(diagnostics!.RankTolerance), "the published tolerance is finite");
        Assert.True(diagnostics!.ConditionNumberAvailable, "sigma minimum was validated positive");
        Assert.True(diagnostics!.ConditionNumber is not null, "the condition number was computed and validated");
    }

    [Fact]
    public void Attempt_CancellationNeverPublishesAPayload()
    {
        ObservationSet observations = new([0d, 1d, 2d], [3d, 5d, 7d], "sample", "unit");
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), context);
        AssertFailure(fit, CurveFitErrorCodes.CancellationRequested);

        CurveFitAttempt attempt = _regressor.Attempt(observations, new CurveFitOptions(), context);
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitFailureStage.Cancellation, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null, "cancellation never carries a payload (F129.2)");
        Assert.True(attempt.Result is null, "no partial result is published");
    }

    [Fact]
    public void Attempt_DeadlineNeverPublishesAPayload()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");
        NumericContext context = Context(maxWallClockSeconds: 1);

        CurveRegressor regressor = new(phase => phase == "coordinate normalization"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);

        CurveFitAttempt attempt = regressor.Attempt(observations, new CurveFitOptions(), context);

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.TimeBudget, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null, "a deadline failure never carries a payload (F129.2)");
        Assert.Contains("coordinate normalization", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Attempt_ExecutionControlFailuresAreReportedNotThrown()
    {
        ObservationSet observations = new([0d, 1d, 2d], [3d, 5d, 7d], "sample", "unit");

        CurveFitAttempt belowWork = _regressor.Attempt(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: 100));

        Assert.False(belowWork.Success);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, belowWork.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResourceBudget, belowWork.Stage);
        Assert.True(belowWork.FailureDiagnostics is null, "a resource rejection never carries a payload (F129.2)");
        Assert.Contains("work v2", belowWork.FailureMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Attempt_StageRecordsWhereExecutionReached()
    {
        ObservationSet observations = new([0d, 1d, 2d], [3d, 5d, 7d], "sample", "unit");

        // T7.2 (docs/T7.2-CP0-DESIGN.md section 7): degree two is admissible, so the attempt
        // reaches ResultPublication rather than DegreeRejection.
        CurveFitAttempt degreeTwo = _regressor.Attempt(
            observations,
            new CurveFitOptions(degree: 2),
            Context());
        Assert.True(degreeTwo.Success, "degree two is admissible");
        Assert.Equal(CurveFitFailureStage.ResultPublication, degreeTwo.Stage);

        CurveFitAttempt tooFew = _regressor.Attempt(
            new([1d], [2d], "sample", "unit"),
            new CurveFitOptions(),
            Context());
        Assert.False(tooFew.Success);
        Assert.Equal(CurveFitFailureStage.InsufficientSamples, tooFew.Stage);
        Assert.Equal(CurveFitErrorCodes.InsufficientSamples, tooFew.FailureCode);
        Assert.Contains("at least 2", tooFew.FailureMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static NumericContext Context(int maxIterations = 100_000, int maxMemoryMegabytes = 16, int maxWallClockSeconds = 30)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(maxWallClockSeconds)));
    }

    private static void AssertFailure(NumericResult<CurveFitResult> result, string expectedCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.ErrorCode);
    }
}
