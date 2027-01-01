using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.2 (P-8, P-9, P-13, X-1…X-8): the explicit extrapolation policy, the inclusive domain,
// the extrapolated-coordinate count and its coupling to the single warning, and the all-or-nothing
// batch publication. The frozen EXT1 and the batch fixtures come from the reconciled reference
// generator (docs/T7.3-NUMERICAL-REFERENCES.md).
public class CurveModelExtrapolationTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void DefaultPolicyRejectsAnOutOfRangeCoordinate()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);

        NumericResult<double> below = _evaluator.Evaluate(snapshot, -0.5, Context());
        Assert.False(below.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, below.ErrorCode);
        Assert.Contains("extrapolation", below.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> above = _evaluator.Evaluate(snapshot, 10d, Context());
        Assert.False(above.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, above.ErrorCode);
        Assert.Contains("extrapolation", above.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(above.Warnings);
    }

    [Fact]
    public void ExplicitPolicyPublishesTheExtrapolatedValue()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<double> evaluated = _evaluator.Evaluate(snapshot, 10d, Context(), allow);
        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(23d, evaluated.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(evaluated.Warnings).Code);

        NumericResult<double> derivative = _evaluator.EvaluateDerivative(snapshot, 10d, 1, Context(), allow);
        Assert.True(derivative.IsSuccess, derivative.IsSuccess ? string.Empty : derivative.ErrorMessage);
        Assert.Equal(2d, derivative.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(derivative.Warnings).Code);

        NumericResult<double> secondDerivative = _evaluator.EvaluateDerivative(snapshot, 10d, 2, Context(), allow);
        Assert.True(secondDerivative.IsSuccess, secondDerivative.IsSuccess ? string.Empty : secondDerivative.ErrorMessage);
        Assert.Equal(0d, secondDerivative.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(secondDerivative.Warnings).Code);
    }

    [Fact]
    public void DomainBoundariesAreInclusiveAndNeverCounted()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<double> lower = _evaluator.Evaluate(snapshot, 0d, Context());
        Assert.True(lower.IsSuccess, lower.IsSuccess ? string.Empty : lower.ErrorMessage);
        Assert.Equal(3d, lower.Value);
        Assert.Empty(lower.Warnings);

        NumericResult<double> upper = _evaluator.Evaluate(snapshot, 4d, Context(), allow);
        Assert.True(upper.IsSuccess, upper.IsSuccess ? string.Empty : upper.ErrorMessage);
        Assert.Equal(11d, upper.Value);
        Assert.Empty(upper.Warnings);

        NumericResult<CurveEvaluationResult> boundaries = _evaluator.EvaluateMany(
            snapshot,
            [0d, 4d],
            Context(),
            allow);
        Assert.True(boundaries.IsSuccess, boundaries.IsSuccess ? string.Empty : boundaries.ErrorMessage);
        Assert.Equal(0, boundaries.Value.ExtrapolatedCoordinateCount);
        Assert.Empty(boundaries.Warnings);
    }

    [Fact]
    public void MixedBatchIsRejectedUnderTheDefaultPolicy()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);

        NumericResult<CurveEvaluationResult> rejected = _evaluator.EvaluateMany(
            snapshot,
            [0d, 2d, 4d, 10d, 2d, -1d],
            Context());

        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, rejected.ErrorCode);
        Assert.Contains("extrapolation", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MixedBatchPublishesCompleteValuesUnderTheExplicitPolicy()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);
        ImmutableArray<double> coordinates = [0d, 2d, 4d, 10d, 2d, -1d];

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            coordinates,
            Context(),
            allow);

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        CurveEvaluationResult result = evaluated.Value;
        Assert.Equal(6, result.Count);
        for (int coordinateIndex1 = 0; coordinateIndex1 < coordinates.Length; coordinateIndex1++)
        {
            Assert.Equal(coordinates[coordinateIndex1], result.Coordinates[coordinateIndex1]);
        }
        double[] expectedSet1 = [3d, 7d, 11d, 23d, 7d, 1d];
        for (int setIndex1 = 0; setIndex1 < expectedSet1.Length; setIndex1++)
        {
            Assert.Equal(expectedSet1[setIndex1], result.Values[setIndex1]);
        }

        Assert.Equal(2, result.ExtrapolatedCoordinateCount);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationEvaluated, Assert.Single(evaluated.Warnings).Code);
    }

    [Fact]
    public void DuplicatedBoundaryCoordinatesAreNeverCounted()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [0d, 0d, 4d, 4d, 2d, 2d],
            Context(),
            allow);

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(6, evaluated.Value.Count);
        double[] expectedSet2 = [1d, 1d, -7d, -7d, 1d, 1d];
        for (int setIndex2 = 0; setIndex2 < expectedSet2.Length; setIndex2++)
        {
            Assert.Equal(expectedSet2[setIndex2], evaluated.Value.Values[setIndex2]);
        }

        Assert.Equal(0, evaluated.Value.ExtrapolatedCoordinateCount);
        Assert.Empty(evaluated.Warnings);
    }

    [Fact]
    public void EmptyBatchPublishesAnEmptyResultWithoutWarning()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [],
            Context(),
            allow);

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(0, evaluated.Value.Count);
        Assert.Equal(0, evaluated.Value.ExtrapolatedCoordinateCount);
        Assert.Empty(evaluated.Warnings);
    }

    [Fact]
    public void NonFiniteCoordinatesAreInvalidInEveryPolicyMode()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<CurveEvaluationResult> batch = _evaluator.EvaluateMany(
            snapshot,
            [2d, double.NaN, 10d],
            Context(),
            allow);
        Assert.False(batch.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.InvalidCoordinate, batch.ErrorCode);
        Assert.Contains("position 1", batch.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            CurveModelErrorCodes.ExtrapolationNotAllowed,
            batch.ErrorMessage,
            StringComparison.OrdinalIgnoreCase);

        NumericResult<double> scalar = _evaluator.Evaluate(snapshot, double.PositiveInfinity, Context(), allow);
        Assert.False(scalar.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.InvalidCoordinate, scalar.ErrorCode);

        NumericResult<double> derivative = _evaluator.EvaluateDerivative(
            snapshot,
            double.NegativeInfinity,
            1,
            Context(),
            allow);
        Assert.False(derivative.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.InvalidCoordinate, derivative.ErrorCode);
    }

    [Fact]
    public void CountAndWarningAreCoupledInBothDirections()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        ImmutableArray<double>[] foreachSet1 = [ [0d, 2d], [0d, 10d], [10d, 10d, -1d], []];
        foreach (ImmutableArray<double> coordinates in foreachSet1)
        {
            NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
                snapshot,
                coordinates,
                Context(),
                allow);
            Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
            int extrapolated = evaluated.Value.ExtrapolatedCoordinateCount;
            Assert.True(
                extrapolated <= coordinates.Length,
                "the count never exceeds the coordinate count (C-3)");
            Assert.Equal(extrapolated == 0 ? 0 : 1, evaluated.Warnings.Length);
            if (extrapolated != 0)
            {
                Assert.Equal(
                    CurveModelErrorCodes.ExtrapolationEvaluated,
                    evaluated.Warnings[0].Code);
            }
        }
    }

    [Fact]
    public void InDomainNumericalFailureIsNotAnExtrapolationRejection()
    {
        CurveModelSnapshot snapshot = Snapshot(
            [1d, 1d],
            -double.MaxValue,
            2d,
            -double.MaxValue,
            double.MaxValue);

        NumericResult<CurveEvaluationResult> failed = _evaluator.EvaluateMany(
            snapshot,
            [double.MaxValue, 0d],
            Context());
        Assert.False(failed.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, failed.ErrorCode);
        Assert.Contains("normalized coordinate", failed.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            CurveModelErrorCodes.ExtrapolationNotAllowed,
            failed.ErrorMessage,
            StringComparison.OrdinalIgnoreCase);
        Assert.Empty(failed.Warnings);
    }

    [Fact]
    public void InDomainNormalizationOverflowIsNeverFallbackEligible()
    {
        // F157: the coordinate is inside the inclusive training interval, so the overflow-aware
        // normalization fallback is not eligible under either policy and the accepted numerical
        // failure is what publishes. No extrapolation warning may accompany the request.
        CurveModelSnapshot snapshot = Snapshot(
            [1d, 1d],
            -double.MaxValue,
            2d,
            -double.MaxValue,
            double.MaxValue);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<double> defaulted = _evaluator.Evaluate(snapshot, double.MaxValue, Context());
        Assert.False(defaulted.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, defaulted.ErrorCode);
        Assert.Contains("normalized coordinate", defaulted.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(defaulted.Warnings);

        NumericResult<double> explicitPolicy = _evaluator.Evaluate(snapshot, double.MaxValue, Context(), allow);
        Assert.False(explicitPolicy.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, explicitPolicy.ErrorCode);
        Assert.Contains("normalized coordinate", explicitPolicy.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(explicitPolicy.Warnings);

        NumericResult<CurveEvaluationResult> batch = _evaluator.EvaluateMany(
            snapshot,
            [double.MaxValue, 0d],
            Context(),
            allow);
        Assert.False(batch.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, batch.ErrorCode);
        Assert.DoesNotContain(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            batch.ErrorMessage,
            StringComparison.OrdinalIgnoreCase);
        Assert.Empty(batch.Warnings);
    }

    [Fact]
    public void NoCoordinateIsClampedToTheDomain()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            snapshot,
            [-1_000d, 1_000d],
            Context(),
            allow);

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        double[] expectedSet3 = [-1_000d, 1_000d];
        for (int setIndex3 = 0; setIndex3 < expectedSet3.Length; setIndex3++)
        {
            Assert.Equal(expectedSet3[setIndex3], evaluated.Value.Coordinates[setIndex3]);
        }

        double[] expectedSet4 = [-1_997d, 2_003d];
        for (int setIndex4 = 0; setIndex4 < expectedSet4.Length; setIndex4++)
        {
            Assert.Equal(expectedSet4[setIndex4], evaluated.Value.Values[setIndex4]);
        }

        Assert.Equal(2, evaluated.Value.ExtrapolatedCoordinateCount);
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static CurveModelSnapshot Snapshot(
        ImmutableArray<double> coefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax)
    {
        int sampleCount = Math.Max(2, coefficients.Length);
        return new CurveModelSnapshot(
            CurveModelDescriptor.Current,
            new CurveModelParameters(
                sampleCount,
                centerX,
                scaleX,
                trainingXMin,
                trainingXMax,
                coefficients,
                "sample",
                "unit"));
    }
}
