using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.2 (P-1, P-2, P-3, P-4, P-5, P-6, P-7, P-11): structural derivative behaviour. Every
// published figure below is the frozen exact value from the reconciled reference generator
// (docs/T7.3-NUMERICAL-REFERENCES.md); the generator proves the value with 150-bit arithmetic, so
// the tests can assert exact equality wherever the recurrence is provably exact.
public class CurveDerivativeTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void DerivativeOrderIsValidatedBeforeExecutionPreflight()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext cancelled = new(cancellationToken: cancellation.Token);

        // P-6 row 2: the eager order check precedes the execution preflight, so an invalid order is a
        // programming error even when the caller has already cancelled the context.
        ArgumentOutOfRangeException invalidOrder = Assert.Throws<ArgumentOutOfRangeException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 0, cancelled, new CurveEvaluationOptions()));
        Assert.Contains("Derivative order must be 1 or 2.", invalidOrder.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cancellation", invalidOrder.Message, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> cancelledOrderOne = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            cancelled,
            new CurveEvaluationOptions());
        Assert.False(cancelledOrderOne.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.CancellationRequested, cancelledOrderOne.ErrorCode);
        Assert.Contains(
            "Cancellation was requested during evaluation preflight.",
            cancelledOrderOne.ErrorMessage,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DerivativeOrdersAboveTwoAreRejectedBeforeAnyOtherCheck()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        ArgumentOutOfRangeException thirdOrder = Assert.Throws<ArgumentOutOfRangeException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 3, Context(), new CurveEvaluationOptions()));
        Assert.Contains("Derivative order must be 1 or 2.", thirdOrder.Message, StringComparison.OrdinalIgnoreCase);

        ArgumentOutOfRangeException negativeOrder = Assert.Throws<ArgumentOutOfRangeException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, -1, Context(), new CurveEvaluationOptions()));
        Assert.Contains("Derivative order must be 1 or 2.", negativeOrder.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingDerivativeCapabilityIsRejectedBeforeResourcesAndCoordinates()
    {
        CurveModelSnapshot snapshot = SnapshotWithoutDerivativeCapability(
            [1d, -4d, -4d],
            2d,
            2d,
            0d,
            4d);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            Context(),
            new CurveEvaluationOptions());
        Assert.False(firstOrder.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.UnsupportedFeature, firstOrder.ErrorCode);
        Assert.Contains("evaluate.derivative.first", firstOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            2,
            Context(),
            new CurveEvaluationOptions());
        Assert.False(secondOrder.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.UnsupportedFeature, secondOrder.ErrorCode);
        Assert.Contains("evaluate.derivative.second", secondOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<double> nonFiniteCoordinate = _evaluator.EvaluateDerivative(
            snapshot,
            double.NaN,
            1,
            Context(),
            new CurveEvaluationOptions());
        Assert.False(nonFiniteCoordinate.IsSuccess);
        Assert.True(
            CurveModelErrorCodes.UnsupportedFeature == nonFiniteCoordinate.ErrorCode,
            "the capability check precedes coordinate validation");

        NumericResult<double> outOfDomain = _evaluator.EvaluateDerivative(
            snapshot,
            10d,
            1,
            Context(),
            new CurveEvaluationOptions());
        Assert.False(outOfDomain.IsSuccess);
        Assert.True(
            CurveModelErrorCodes.UnsupportedFeature == outOfDomain.ErrorCode,
            "the capability check precedes the domain policy");

        NumericContext tiny = new(budget: new NumericBudget(1, 1, TimeSpan.FromSeconds(30)));
        NumericResult<double> overBudget = _evaluator.EvaluateDerivative(
            snapshot,
            2d,
            1,
            tiny,
            new CurveEvaluationOptions());
        Assert.False(overBudget.IsSuccess);
        Assert.True(
            CurveModelErrorCodes.UnsupportedFeature == overBudget.ErrorCode,
            "the capability check precedes resource admission");
    }

    [Fact]
    public void ConstantPolynomialsHaveStructurallyZeroDerivatives()
    {
        CurveModelSnapshot snapshot = Snapshot([7d], 0d, 1d, -3d, 3d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 2.5, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(7d, value.Value);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(0d, firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.Equal(0d, secondOrder.Value);
        Assert.Empty(secondOrder.Warnings);
    }

    [Fact]
    public void LinearDerivativesAreTheSlopeInOriginalCoordinateUnits()
    {
        CurveModelSnapshot snapshot = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 2d, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(3d, value.Value);

        double[] slopeCoordinates = [2d, 0d, 4d];
        foreach (double coordinate in slopeCoordinates)
        {
            NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 1, Context(), new CurveEvaluationOptions());
            Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
            Assert.True(2.5d == firstOrder.Value, "the slope is 5 divided by the abscissa scale of 2");
            Assert.Empty(firstOrder.Warnings);
        }

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, 2d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.Equal(0d, secondOrder.Value);
        Assert.Empty(secondOrder.Warnings);
    }

    [Fact]
    public void QuadraticDerivativesMatchTheAnalyticPolynomial()
    {
        // p(x) = 1 - 4 z - 4 z^2 with z = (x - 2) / 2, so p'(x) = (-4 - 8 z) / 2 and p''(x) = -4.
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 2d, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(1d, value.Value);

        NumericResult<double> firstAtCenter = _evaluator.EvaluateDerivative(snapshot, 2d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtCenter.IsSuccess, firstAtCenter.IsSuccess ? string.Empty : firstAtCenter.ErrorMessage);
        Assert.Equal(-2d, firstAtCenter.Value);

        NumericResult<double> secondAtCenter = _evaluator.EvaluateDerivative(snapshot, 2d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtCenter.IsSuccess, secondAtCenter.IsSuccess ? string.Empty : secondAtCenter.ErrorMessage);
        Assert.Equal(-2d, secondAtCenter.Value);

        NumericResult<double> firstAtLeft = _evaluator.EvaluateDerivative(snapshot, 0d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtLeft.IsSuccess, firstAtLeft.IsSuccess ? string.Empty : firstAtLeft.ErrorMessage);
        Assert.Equal(2d, firstAtLeft.Value);

        NumericResult<double> secondAtRight = _evaluator.EvaluateDerivative(snapshot, 4d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtRight.IsSuccess, secondAtRight.IsSuccess ? string.Empty : secondAtRight.ErrorMessage);
        Assert.Equal(-2d, secondAtRight.Value);
    }

    [Fact]
    public void StationaryPointsHaveZeroFirstDerivativeAndNonZeroSecondDerivative()
    {
        // p(x) = -3 z + z^3 with z = (x - 10) / 4: stationary at x = 10 +/- 4/sqrt(3).
        CurveModelSnapshot snapshot = Snapshot([0d, -3d, 0d, 1d], 10d, 4d, 6d, 14d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 14d, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(-2d, value.Value);

        NumericResult<double> firstAtRight = _evaluator.EvaluateDerivative(snapshot, 14d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtRight.IsSuccess, firstAtRight.IsSuccess ? string.Empty : firstAtRight.ErrorMessage);
        Assert.Equal(0d, firstAtRight.Value);

        NumericResult<double> firstAtLeft = _evaluator.EvaluateDerivative(snapshot, 6d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtLeft.IsSuccess, firstAtLeft.IsSuccess ? string.Empty : firstAtLeft.ErrorMessage);
        Assert.Equal(0d, firstAtLeft.Value);

        NumericResult<double> firstAtCenter = _evaluator.EvaluateDerivative(snapshot, 10d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtCenter.IsSuccess, firstAtCenter.IsSuccess ? string.Empty : firstAtCenter.ErrorMessage);
        Assert.Equal(-0.75d, firstAtCenter.Value);

        NumericResult<double> secondAtCenter = _evaluator.EvaluateDerivative(snapshot, 10d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtCenter.IsSuccess, secondAtCenter.IsSuccess ? string.Empty : secondAtCenter.ErrorMessage);
        Assert.Equal(0d, secondAtCenter.Value);

        NumericResult<double> secondAtRight = _evaluator.EvaluateDerivative(snapshot, 14d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtRight.IsSuccess, secondAtRight.IsSuccess ? string.Empty : secondAtRight.ErrorMessage);
        Assert.Equal(0.375d, secondAtRight.Value);
    }

    [Fact]
    public void DegreeSixtyTwoDerivativesAreExactAtTheNormalizedEndpoints()
    {
        CurveModelSnapshot snapshot = Snapshot(AllOnes(63), 0d, 1d, -1d, 1d);

        NumericResult<double> valueAtOne = _evaluator.Evaluate(snapshot, 1d, Context());
        Assert.True(valueAtOne.IsSuccess, valueAtOne.IsSuccess ? string.Empty : valueAtOne.ErrorMessage);
        Assert.Equal(63d, valueAtOne.Value);

        NumericResult<double> firstAtOne = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtOne.IsSuccess, firstAtOne.IsSuccess ? string.Empty : firstAtOne.ErrorMessage);
        Assert.True(1_953d == firstAtOne.Value, "sum j for j = 1..62");

        NumericResult<double> secondAtOne = _evaluator.EvaluateDerivative(snapshot, 1d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtOne.IsSuccess, secondAtOne.IsSuccess ? string.Empty : secondAtOne.ErrorMessage);
        Assert.True(79_422d == secondAtOne.Value, "sum j (j - 1) for j = 2..62");

        NumericResult<double> valueAtMinusOne = _evaluator.Evaluate(snapshot, -1d, Context());
        Assert.True(valueAtMinusOne.IsSuccess, valueAtMinusOne.IsSuccess ? string.Empty : valueAtMinusOne.ErrorMessage);
        Assert.Equal(1d, valueAtMinusOne.Value);

        NumericResult<double> firstAtMinusOne = _evaluator.EvaluateDerivative(snapshot, -1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtMinusOne.IsSuccess, firstAtMinusOne.IsSuccess ? string.Empty : firstAtMinusOne.ErrorMessage);
        Assert.Equal(-31d, firstAtMinusOne.Value);

        NumericResult<double> secondAtMinusOne = _evaluator.EvaluateDerivative(snapshot, -1d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtMinusOne.IsSuccess, secondAtMinusOne.IsSuccess ? string.Empty : secondAtMinusOne.ErrorMessage);
        Assert.Equal(1_922d, secondAtMinusOne.Value);
    }

    [Fact]
    public void AlternatingCoefficientsKeepTheDerivativeExact()
    {
        CurveModelSnapshot snapshot = Snapshot(AlternatingOnes(63), 0d, 1d, -1d, 1d);

        NumericResult<double> valueAtOne = _evaluator.Evaluate(snapshot, 1d, Context());
        Assert.True(valueAtOne.IsSuccess, valueAtOne.IsSuccess ? string.Empty : valueAtOne.ErrorMessage);
        Assert.Equal(1d, valueAtOne.Value);

        NumericResult<double> firstAtOne = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtOne.IsSuccess, firstAtOne.IsSuccess ? string.Empty : firstAtOne.ErrorMessage);
        Assert.Equal(31d, firstAtOne.Value);

        NumericResult<double> secondAtOne = _evaluator.EvaluateDerivative(snapshot, 1d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtOne.IsSuccess, secondAtOne.IsSuccess ? string.Empty : secondAtOne.ErrorMessage);
        Assert.Equal(1_922d, secondAtOne.Value);

        NumericResult<double> firstAtMinusOne = _evaluator.EvaluateDerivative(snapshot, -1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtMinusOne.IsSuccess, firstAtMinusOne.IsSuccess ? string.Empty : firstAtMinusOne.ErrorMessage);
        Assert.Equal(-1_953d, firstAtMinusOne.Value);
    }

    [Fact]
    public void DerivativesAreReportedInOriginalCoordinateUnits()
    {
        // p(x) = 1.5 - 2.25 z + 0.5 z^2 with center 1e9 and scale 2.5e-4.
        CurveModelSnapshot snapshot = Snapshot(
            [1.5d, -2.25d, 0.5d],
            1e9,
            2.5e-4,
            999_999_999.998_75d,
            1_000_000_000.001_25d);

        NumericResult<double> firstAtCenter = _evaluator.EvaluateDerivative(snapshot, 1e9, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtCenter.IsSuccess, firstAtCenter.IsSuccess ? string.Empty : firstAtCenter.ErrorMessage);
        Assert.True(-9_000d == firstAtCenter.Value, "the normalized slope -2.25 divided by the scale 2.5e-4");

        NumericResult<double> secondAtCenter = _evaluator.EvaluateDerivative(snapshot, 1e9, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondAtCenter.IsSuccess, secondAtCenter.IsSuccess ? string.Empty : secondAtCenter.ErrorMessage);
        Assert.Equal(16_000_000d, secondAtCenter.Value);

        NumericResult<double> secondAtRight = _evaluator.EvaluateDerivative(
            snapshot,
            1_000_000_000.001_25d,
            2,
            Context(), new CurveEvaluationOptions());
        Assert.True(secondAtRight.IsSuccess, secondAtRight.IsSuccess ? string.Empty : secondAtRight.ErrorMessage);
        Assert.True(16_000_000d == secondAtRight.Value, "the second derivative of a quadratic is constant");

        NumericResult<double> firstAtRight = _evaluator.EvaluateDerivative(
            snapshot,
            1_000_000_000.001_25d,
            1,
            Context(), new CurveEvaluationOptions());
        Assert.True(firstAtRight.IsSuccess, firstAtRight.IsSuccess ? string.Empty : firstAtRight.ErrorMessage);
        Assert.True(
            Math.Abs(firstAtRight.Value - 11000.457763671875d) <= 1e-9d,
            $"the right-edge slope is the correctly rounded 11000.457763671875 within the accepted tolerance (observed {firstAtRight.Value:G17})");
    }

    [Fact]
    public void StructuralZeroCoefficientsPublishExactlyZeroDerivatives()
    {
        CurveModelSnapshot snapshot = Snapshot([5d, 0d], 0d, double.Epsilon, -1d, 1d);

        double[] structuralZeroCoordinates = [0d, double.Epsilon, -double.Epsilon];
        foreach (double coordinate in structuralZeroCoordinates)
        {
            NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 1, Context(), new CurveEvaluationOptions());
            Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
            Assert.Equal(0d, firstOrder.Value);
            Assert.Empty(firstOrder.Warnings);
        }
    }

    [Fact]
    public void ExactCancellationPublishesZeroWithoutAWarning()
    {
        CurveModelSnapshot snapshot = Snapshot([0d, 1d, -2d, 1d], 0d, 1d, 0d, 1d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 1d, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(0d, value.Value);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(0d, firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.Equal(2d, secondOrder.Value);

        NumericResult<double> firstAtZero = _evaluator.EvaluateDerivative(snapshot, 0d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstAtZero.IsSuccess, firstAtZero.IsSuccess ? string.Empty : firstAtZero.ErrorMessage);
        Assert.Equal(1d, firstAtZero.Value);
    }

    [Fact]
    public void DerivativeOrderTwoIsIndependentOfTheCoordinateForQuadratics()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        double[] fittedCoordinates = [0d, 1d, 2d, 3d, 4d];
        foreach (double coordinate in fittedCoordinates)
        {
            NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 2, Context(), new CurveEvaluationOptions());
            Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
            Assert.Equal(-2d, secondOrder.Value);
        }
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

    private static CurveModelSnapshot SnapshotWithoutDerivativeCapability(
        ImmutableArray<double> coefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax)
    {
        CurveModelDescriptor scalarOnly = new(
            CurveModelDescriptor.SupportedFamilyId,
            CurveModelDescriptor.SupportedModelTypeId,
            new(1, 0),
            [
                CurveModelDescriptor.ScalarEvaluationCapabilityId,
                CurveModelDescriptor.BatchEvaluationCapabilityId,
            ],
            CurveModelDescriptor.SupportedCoordinateSystemId,
            CurveModelDescriptor.SupportedCoefficientConventionId);
        return new CurveModelSnapshot(
            scalarOnly,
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

    private static ImmutableArray<double> AllOnes(int count)
    {
        ImmutableArray<double>.Builder coefficients = ImmutableArray.CreateBuilder<double>(count);
        for (int index = 0; index < count; index++)
        {
            coefficients.Add(1d);
        }

        return coefficients.ToImmutable();
    }

    private static ImmutableArray<double> AlternatingOnes(int count)
    {
        ImmutableArray<double>.Builder coefficients = ImmutableArray.CreateBuilder<double>(count);
        for (int index = 0; index < count; index++)
        {
            coefficients.Add(index % 2 == 0 ? 1d : -1d);
        }

        return coefficients.ToImmutable();
    }
}
