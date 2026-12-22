using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7-TEST-PLAN.md section 2.5: in-domain scalar and batch evaluation, the frozen evaluation
// estimates, and the extrapolation prohibition.
public class CurveModelEvaluatorTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    private const double TauScale = 2.8421709430404007e-14; // 2^-45

    [Fact]
    public void ScalarEvaluationReproducesTheFittedValue()
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);

        NumericResult<double> evaluated = _evaluator.Evaluate(snapshot, 2d, Context());

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(result.FittedValues[2], evaluated.Value);
        Assert.True(Math.Abs(evaluated.Value - 7d) <= TauScale * Math.Max(1d, 7d), "the scalar evaluation reproduces the fitted value within tau");
    }

    [Fact]
    public void BatchEvaluationAlignsWithFittedValues()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        CurveModelSnapshot snapshot = result.ToModelSnapshot();

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            result.IndependentValues,
            Context());

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        CurveEvaluationResult values = evaluated.Value;
        Assert.Equal(result.Count, values.Count);
        Assert.Equal(result.DependentUnit, values.DependentUnit);
        Assert.Equal(CurveModelDescriptor.SupportedModelTypeId, values.ModelTypeId);
        Assert.Equal(0, values.ExtrapolatedCoordinateCount);
        for (int index = 0; index < values.Count; index++)
        {
            Assert.Equal(result.IndependentValues[index], values.Coordinates[index]);
            Assert.Equal(result.FittedValues[index], values.Values[index]);
        }
    }

    [Fact]
    public void NegativeCoefficientsEvaluateExactly()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [5d, 2d, -1d, -4d, -7d]);
        Assert.True(result.NormalizedCoefficients[0] < 0, "negative normalized intercept");
        Assert.True(result.NormalizedCoefficients[1] < 0, "negative normalized slope");

        CurveModelSnapshot snapshot = result.ToModelSnapshot();
        NumericResult<double> evaluated = _evaluator.Evaluate(snapshot, 4d, Context());

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.True(Math.Abs(evaluated.Value + 7d) <= TauScale * Math.Max(1d, 7d), "a negative slope evaluates to the negative fixture within tau");
    }

    [Fact]
    public void ZeroResponsesEvaluateToZero()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [0d, 0d, 0d, 0d, 0d]);
        Assert.True(result.NormalizedCoefficients[0] == 0d, "zero intercept");
        Assert.True(result.NormalizedCoefficients[1] == 0d, "zero slope");
        Assert.True(result.ResidualRootMeanSquare == 0d, "zero RMS");

        CurveModelSnapshot snapshot = result.ToModelSnapshot();
        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [0d, 2d, 4d],
            Context());

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.True(evaluated.Value.Values[0] == 0d, "zero response evaluation");
        Assert.True(evaluated.Value.Values[1] == 0d, "zero response evaluation");
        Assert.True(evaluated.Value.Values[2] == 0d, "zero response evaluation");
    }

    [Fact]
    public void DomainBoundariesAreInclusive()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        CurveModelSnapshot snapshot = result.ToModelSnapshot();

        Assert.True(_evaluator.Evaluate(snapshot, result.TrainingXMin, Context()).IsSuccess, "lower bound is in-domain");
        Assert.True(_evaluator.Evaluate(snapshot, result.TrainingXMax, Context()).IsSuccess, "upper bound is in-domain");
    }

    [Fact]
    public void OutsideDomainIsRejectedNotExtrapolated()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        CurveModelSnapshot snapshot = result.ToModelSnapshot();

        NumericResult<double> below = _evaluator.Evaluate(snapshot, -0.5, Context());
        Assert.False(below.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, below.ErrorCode);
        Assert.Contains("extrapolation", below.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> above = _evaluator.Evaluate(snapshot, 4.5, Context());
        Assert.False(above.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, above.ErrorCode);
        Assert.Contains("extrapolation", above.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NonFiniteCoordinatesAreRejected()
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);

        NumericResult<double> nan = _evaluator.Evaluate(snapshot, double.NaN, Context());
        Assert.False(nan.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.InvalidCoordinate, nan.ErrorCode);

        NumericResult<CurveEvaluationResult> infinite = _evaluator.EvaluateMany(
            snapshot,
            [0d, double.PositiveInfinity],
            Context());
        Assert.False(infinite.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.InvalidCoordinate, infinite.ErrorCode);
        Assert.Contains("position 1", infinite.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmptyBatchEvaluatesToAnEmptyResult()
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [],
            Context());

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(0, evaluated.Value.Count);
        Assert.Equal(0, evaluated.Value.ExtrapolatedCoordinateCount);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(8)]
    public void ScalarWorkBudgetBoundary(int maxIterations)
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        NumericContext context = new(budget: new NumericBudget(maxIterations, 16, TimeSpan.FromSeconds(30)));

        NumericResult<double> evaluated = _evaluator.Evaluate(snapshot, 2d, context);

        Assert.Equal(9L, CurveResourceEstimator.ScalarEvaluationWork());
        Assert.True(maxIterations >= 9 ? evaluated.IsSuccess : !evaluated.IsSuccess,
            maxIterations >= 9 ? "the frozen scalar work estimate is admitted" : "one below the boundary is rejected");
        if (maxIterations < 9)
        {
            Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, evaluated.ErrorCode);
            Assert.Contains("evaluation work v2", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(68)]
    [InlineData(67)]
    public void BatchWorkBudgetBoundary(int maxIterations)
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d]);
        NumericContext context = new(budget: new NumericBudget(maxIterations, 16, TimeSpan.FromSeconds(30)));

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [0d, 1d, 2d, 3d],
            context);

        Assert.Equal(68L, CurveResourceEstimator.BatchEvaluationWork(4));
        Assert.True(maxIterations >= 68 ? evaluated.IsSuccess : !evaluated.IsSuccess,
            maxIterations >= 68 ? "the frozen batch work estimate is admitted" : "one below the boundary is rejected");
        if (maxIterations < 68)
        {
            Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, evaluated.ErrorCode);
            Assert.Contains("evaluation work v2", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void CapabilityHandlingIsOperationSpecific()
    {
        CurveFitResult result = FitOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        CurveModelSnapshot bridge = result.ToModelSnapshot();

        CurveModelDescriptor batchOnly = new(
            CurveModelDescriptor.SupportedFamilyId,
            CurveModelDescriptor.SupportedModelTypeId,
            CurveModelDescriptor.Current.SchemaVersion,
            [CurveModelDescriptor.BatchEvaluationCapabilityId],
            CurveModelDescriptor.SupportedCoordinateSystemId,
            CurveModelDescriptor.SupportedCoefficientConventionId);
        CurveModelSnapshot batchSnapshot = new(batchOnly, bridge.Parameters);

        NumericResult<double> scalar = _evaluator.Evaluate(batchSnapshot, 2d, Context());
        Assert.False(scalar.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.UnsupportedFeature, scalar.ErrorCode);
        Assert.Contains("evaluate.scalar", scalar.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<CurveEvaluationResult> batch = _evaluator.EvaluateMany(batchSnapshot, [1d, 2d], Context());
        Assert.True(batch.IsSuccess, "a batch-only snapshot still evaluates in batch");
        Assert.Equal(2, batch.Value.Count);

        CurveModelDescriptor scalarOnly = new(
            CurveModelDescriptor.SupportedFamilyId,
            CurveModelDescriptor.SupportedModelTypeId,
            CurveModelDescriptor.Current.SchemaVersion,
            [CurveModelDescriptor.ScalarEvaluationCapabilityId],
            CurveModelDescriptor.SupportedCoordinateSystemId,
            CurveModelDescriptor.SupportedCoefficientConventionId);
        CurveModelSnapshot scalarSnapshot = new(scalarOnly, bridge.Parameters);

        NumericResult<double> scalarAdmitted = _evaluator.Evaluate(scalarSnapshot, 2d, Context());
        Assert.True(scalarAdmitted.IsSuccess, "a scalar-only snapshot still evaluates in scalar");
        Assert.Equal(result.FittedValues[2], scalarAdmitted.Value);

        NumericResult<CurveEvaluationResult> batchRejected = _evaluator.EvaluateMany(scalarSnapshot, [1d, 2d], Context());
        Assert.False(batchRejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.UnsupportedFeature, batchRejected.ErrorCode);
        Assert.Contains("evaluate.batch", batchRejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluationCancellationIsReportedNotThrown()
    {
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<double> evaluated = _evaluator.Evaluate(
            snapshot,
            2d,
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, evaluated.ErrorCode);
        Assert.Contains("evaluation preflight", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluationDeadlineExpiresAtTheCoordinatePhase()
    {
        CurveModelEvaluator timed = new(phase => phase == "coordinate validation"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        NumericContext context = new(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(10)));

        NumericResult<CurveEvaluationResult> evaluated = timed.EvaluateMany(
            snapshot,
            [0d, 1d, 2d],
            context);

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("coordinate validation", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateDeadlineExpiresAtTheScalarResultCompletionCheckpoint()
    {
        // F131: the final scalar checkpoint runs after the NumericResult<double> wrapper exists,
        // so an interruption there exposes neither the value nor a partial batch result.
        CurveModelEvaluator timed = new(phase => phase == "scalar result completion"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        NumericContext context = new(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(10)));

        NumericResult<double> evaluated = timed.Evaluate(snapshot, 2d, context);

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("scalar result completion", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateManyDeadlineExpiresAtTheResultPublicationCheckpoint()
    {
        // F131: the final batch checkpoint runs after the complete CurveEvaluationResult wrapper
        // exists, so an interruption there exposes no coordinate or value array.
        CurveModelEvaluator timed = new(phase => phase == "evaluation result publication"
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.Zero);
        CurveModelSnapshot snapshot = SnapshotOf([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d]);
        NumericContext context = new(budget: new NumericBudget(100_000, 16, TimeSpan.FromMilliseconds(10)));

        NumericResult<CurveEvaluationResult> evaluated = timed.EvaluateMany(snapshot, [0d, 1d, 2d], context);

        Assert.False(evaluated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.TimeBudgetExceeded, evaluated.ErrorCode);
        Assert.Contains("evaluation result publication", evaluated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static CurveFitResult FitOf(IReadOnlyList<double> independent, IReadOnlyList<double> dependent)
    {
        ObservationSet observations = new(independent, dependent, "sample", "unit");
        NumericResult<CurveFitResult> fit = new CurveRegressor().Fit(observations, new CurveFitOptions(), Context());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        return fit.Value;
    }

    private static CurveModelSnapshot SnapshotOf(IReadOnlyList<double> independent, IReadOnlyList<double> dependent)
    {
        return FitOf(independent, dependent).ToModelSnapshot();
    }
}
