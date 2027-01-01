using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.6 (X-11, X-12): the derivative surface reuses the accepted preflight and publication
// checkpoints, so cancellation outranks an expired wall clock, both checks precede every model,
// capability and coordinate condition, and an interruption never publishes a partial payload.
public class CurveDerivativeExecutionTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void DerivativeCancellationIsReportedNotThrown()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<double> evaluated = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            new NumericContext(cancellationToken: cancellation.Token),
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, evaluated.ErrorCode);
        Assert.Contains("Cancellation was requested during evaluation preflight.", evaluated.ErrorMessage);
    }

    [Fact]
    public void TheDerivativeOrderCheckPrecedesTheExecutionPreflight()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => _evaluator.EvaluateDerivative(
                snapshot,
                2d,
                3,
                new NumericContext(cancellationToken: cancellation.Token),
                new CurveEvaluationOptions()));

        Assert.Contains("order", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cancellation", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OptionsAreValidatedBeforeTheDerivativeOrderCheck()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        ArgumentNullException failure = Assert.Throws<ArgumentNullException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 3, Context(), null!));

        Assert.Contains("options", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("order", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DerivativeDeadlineExpiresAtTheEvaluationPreflightCheckpoint()
    {
        CurveModelEvaluator timed = new(phase => phase == "evaluation preflight"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            2d,
            1,
            TimedContext(),
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("evaluation preflight", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DerivativeDeadlineExpiresAtTheCoordinateValidationCheckpoint()
    {
        CurveModelEvaluator timed = new(phase => phase == "coordinate validation"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            2d,
            1,
            TimedContext(),
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("coordinate validation", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DerivativeDeadlineAtTheEvaluationCheckpointPublishesNoDerivative()
    {
        CurveModelEvaluator timed = new(phase => phase == "derivative evaluation"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            2d,
            1,
            TimedContext(),
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("derivative evaluation", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(evaluated.Warnings);
    }

    [Fact]
    public void DerivativeDeadlineAtTheCompletionCheckpointPublishesNoDerivative()
    {
        // F131 analogue: the final checkpoint runs after the NumericResult<double> wrapper exists, so
        // an interruption there exposes neither the computed derivative nor its extrapolation warning.
        CurveModelEvaluator timed = new(phase => phase == "scalar result completion"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            10d,
            1,
            TimedContext(),
            allow);

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("scalar result completion", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(evaluated.Warnings);
    }

    [Fact]
    public void CancellationTakesPrecedenceOverAnExpiredWallClock()
    {
        CurveModelEvaluator timed = new(phase => TimeSpan.FromSeconds(1));
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericContext context = new(
            budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(10)),
            cancellationToken: cancellation.Token);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            2d,
            1,
            context,
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, evaluated.ErrorCode);
        Assert.Contains("Cancellation was requested", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MaxWallClockTime", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheExecutionPreflightPrecedesCapabilityValidation()
    {
        CurveModelSnapshot snapshot = ValueOnlySnapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<double> cancelled = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            new NumericContext(cancellationToken: cancellation.Token),
            new CurveEvaluationOptions());

        Assert.False(cancelled.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, cancelled.ErrorCode);
        Assert.Contains("evaluation preflight", cancelled.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> uncancelled = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            Context(),
            new CurveEvaluationOptions());

        Assert.False(uncancelled.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.UnsupportedFeature, uncancelled.ErrorCode);
        Assert.Contains(
            CurveModelDescriptor.FirstDerivativeCapabilityId,
            uncancelled.ErrorMessage,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADeadlineAtThePreflightMasksNoCapabilityRejection()
    {
        CurveModelEvaluator timed = new(phase => phase == "evaluation preflight"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = ValueOnlySnapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericResult<double> evaluated = timed.EvaluateDerivative(
            snapshot,
            2d,
            1,
            TimedContext(),
            new CurveEvaluationOptions());

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("evaluation preflight", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("capability", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BatchCancellationIsReportedUnderExplicitExtrapolation()
    {
        CurveModelSnapshot snapshot = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [0d, 10d],
            new NumericContext(cancellationToken: cancellation.Token),
            new CurveEvaluationOptions(allowExtrapolation: true));

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, evaluated.ErrorCode);
        Assert.Contains("evaluation preflight", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BatchDeadlineAtPublicationPublishesNoCoordinatesUnderExplicitExtrapolation()
    {
        CurveModelEvaluator timed = new(phase => phase == "evaluation result publication"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);

        NumericResult<CurveEvaluationResult> evaluated = timed.EvaluateMany(
            snapshot,
            [0d, 10d],
            TimedContext(),
            new CurveEvaluationOptions(allowExtrapolation: true));

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("evaluation result publication", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(evaluated.Warnings);
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static NumericContext TimedContext()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(10)));
    }

    private static CurveModelSnapshot Snapshot(
        ImmutableArray<double> coefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax)
    {
        return new CurveModelSnapshot(
            CurveModelDescriptor.Current,
            new CurveModelParameters(
                Math.Max(2, coefficients.Length),
                centerX,
                scaleX,
                trainingXMin,
                trainingXMax,
                coefficients,
                "sample",
                "unit"));
    }

    private static CurveModelSnapshot ValueOnlySnapshot(
        ImmutableArray<double> coefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax)
    {
        CurveModelDescriptor valueOnly = new(
            CurveModelDescriptor.SupportedFamilyId,
            CurveModelDescriptor.SupportedModelTypeId,
            CurveModelDescriptor.Current.SchemaVersion,
            [
                CurveModelDescriptor.ScalarEvaluationCapabilityId,
                CurveModelDescriptor.BatchEvaluationCapabilityId,
            ],
            CurveModelDescriptor.SupportedCoordinateSystemId,
            CurveModelDescriptor.SupportedCoefficientConventionId);

        return new CurveModelSnapshot(
            valueOnly,
            new CurveModelParameters(
                Math.Max(2, coefficients.Length),
                centerX,
                scaleX,
                trainingXMin,
                trainingXMax,
                coefficients,
                "sample",
                "unit"));
    }
}
