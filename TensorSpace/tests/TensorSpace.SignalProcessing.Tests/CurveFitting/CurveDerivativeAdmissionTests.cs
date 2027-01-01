using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.5 (R-1…R-6, C-1…C-4): work and memory admission at every entry point. The published
// figures are the version-4 derivative inventory; the default value and batch paths keep the
// accepted v2/v3 figures byte-for-byte, and only an explicit extrapolation opt-in moves them.
public class CurveDerivativeAdmissionTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void DerivativeWorkAdmissionIsComparedAgainstTheVersionFourFigure()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericContext exact = new(budget: new NumericBudget(40, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.EvaluateDerivative(snapshot, 2d, 1, exact, new CurveEvaluationOptions());
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(-2d, admitted.Value);

        NumericContext oneShort = new(budget: new NumericBudget(39, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.EvaluateDerivative(snapshot, 2d, 1, oneShort, new CurveEvaluationOptions());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated derivative evaluation work v4 40 exceeds MaxIterations 39.", rejected.ErrorMessage);
    }

    [Fact]
    public void DerivativeOrderTwoNeedsLessWorkThanOrderOne()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);

        NumericContext exact = new(budget: new NumericBudget(37, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.EvaluateDerivative(snapshot, 2d, 2, exact, new CurveEvaluationOptions());
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(-2d, admitted.Value);

        NumericContext oneShort = new(budget: new NumericBudget(36, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.EvaluateDerivative(snapshot, 2d, 2, oneShort, new CurveEvaluationOptions());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated derivative evaluation work v4 37 exceeds MaxIterations 36.", rejected.ErrorMessage);
    }

    [Fact]
    public void ExplicitExtrapolationChargesTheNormalizationProbe()
    {
        CurveModelSnapshot snapshot = Snapshot([1d, -4d, -4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericContext withoutCharge = new(budget: new NumericBudget(43, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.EvaluateDerivative(snapshot, 10d, 1, withoutCharge, allow);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated derivative evaluation work v4 44 exceeds MaxIterations 43.", rejected.ErrorMessage);

        NumericContext withCharge = new(budget: new NumericBudget(44, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.EvaluateDerivative(snapshot, 10d, 1, withCharge, allow);
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(-18d, admitted.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(admitted.Warnings).Code);
    }

    [Fact]
    public void DegreeSixtyTwoDerivativeAdmissionUsesTheCeilingFigure()
    {
        CurveModelSnapshot snapshot = Snapshot(AllOnes(63), 0d, 1d, -1d, 1d);

        NumericContext exact = new(budget: new NumericBudget(580, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.EvaluateDerivative(snapshot, 1d, 1, exact, new CurveEvaluationOptions());
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(1_953d, admitted.Value);

        NumericContext oneShort = new(budget: new NumericBudget(579, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.EvaluateDerivative(snapshot, 1d, 1, oneShort, new CurveEvaluationOptions());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated derivative evaluation work v4 580 exceeds MaxIterations 579.", rejected.ErrorMessage);
    }

    [Fact]
    public void DerivativeMemoryAdmissionAcceptsTheWholeInventoryAtOneMegabyte()
    {
        (int, int)[] foreachSet1 = [(0, 1), (1, 2), (2, 1), (10, 2), (62, 1), (62, 2)];
        foreach ((int degree, int order) in foreachSet1)
        {
            CurveModelSnapshot snapshot = Snapshot(AllOnes(degree + 1), 0d, 1d, -1d, 1d);
            NumericContext oneMegabyte = new(budget: new NumericBudget(100_000, 1, TimeSpan.FromSeconds(30)));

            NumericResult<double> derivative = _evaluator.EvaluateDerivative(snapshot, 1d, order, oneMegabyte, new CurveEvaluationOptions());
            Assert.True(
                derivative.IsSuccess,
                derivative.IsSuccess ? string.Empty : derivative.ErrorMessage);
            Assert.Empty(derivative.Warnings);
        }
    }

    [Fact]
    public void DefaultEvaluationAdmissionIsUnchanged()
    {
        CurveModelSnapshot linear = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);

        NumericContext scalarExact = new(budget: new NumericBudget(9, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.Evaluate(linear, 2d, scalarExact);
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(3d, admitted.Value);

        NumericContext scalarShort = new(budget: new NumericBudget(8, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.Evaluate(linear, 2d, scalarShort);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated evaluation work v2 9 exceeds MaxIterations 8.", rejected.ErrorMessage);

        NumericContext batchExact = new(budget: new NumericBudget(68, 16, TimeSpan.FromSeconds(30)));
        NumericResult<CurveEvaluationResult> batchAdmitted = _evaluator.EvaluateMany(
            linear,
            [0d, 2d, 4d, 2d],
            batchExact);
        Assert.True(batchAdmitted.IsSuccess, batchAdmitted.IsSuccess ? string.Empty : batchAdmitted.ErrorMessage);
        double[] expectedSet1 = [-2d, 3d, 8d, 3d];
        for (int setIndex1 = 0; setIndex1 < expectedSet1.Length; setIndex1++)
        {
            Assert.Equal(expectedSet1[setIndex1], batchAdmitted.Value.Values[setIndex1]);
        }

        Assert.Equal(0, batchAdmitted.Value.ExtrapolatedCoordinateCount);
        Assert.Empty(batchAdmitted.Warnings);

        NumericContext batchShort = new(budget: new NumericBudget(67, 16, TimeSpan.FromSeconds(30)));
        NumericResult<CurveEvaluationResult> batchRejected = _evaluator.EvaluateMany(
            linear,
            [0d, 2d, 4d, 2d],
            batchShort);
        Assert.False(batchRejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, batchRejected.ErrorCode);
        Assert.Contains("Estimated evaluation work v2 68 exceeds MaxIterations 67.", batchRejected.ErrorMessage);
    }

    [Fact]
    public void OptInExtrapolationMovesTheValueAndBatchEstimatesToVersionFour()
    {
        CurveModelSnapshot linear = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericContext scalarExact = new(budget: new NumericBudget(13, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> admitted = _evaluator.Evaluate(linear, 10d, scalarExact, allow);
        Assert.True(admitted.IsSuccess, admitted.IsSuccess ? string.Empty : admitted.ErrorMessage);
        Assert.Equal(23d, admitted.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(admitted.Warnings).Code);

        NumericContext scalarShort = new(budget: new NumericBudget(12, 16, TimeSpan.FromSeconds(30)));
        NumericResult<double> rejected = _evaluator.Evaluate(linear, 10d, scalarShort, allow);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("Estimated evaluation work v4 13 exceeds MaxIterations 12.", rejected.ErrorMessage);

        NumericContext batchExact = new(budget: new NumericBudget(84, 16, TimeSpan.FromSeconds(30)));
        NumericResult<CurveEvaluationResult> batchAdmitted = _evaluator.EvaluateMany(
            linear,
            [0d, 2d, 4d, 10d],
            batchExact,
            allow);
        Assert.True(batchAdmitted.IsSuccess, batchAdmitted.IsSuccess ? string.Empty : batchAdmitted.ErrorMessage);
        double[] expectedSet2 = [-2d, 3d, 8d, 23d];
        for (int setIndex2 = 0; setIndex2 < expectedSet2.Length; setIndex2++)
        {
            Assert.Equal(expectedSet2[setIndex2], batchAdmitted.Value.Values[setIndex2]);
        }

        Assert.Equal(1, batchAdmitted.Value.ExtrapolatedCoordinateCount);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(batchAdmitted.Warnings).Code);

        NumericContext batchShort = new(budget: new NumericBudget(83, 16, TimeSpan.FromSeconds(30)));
        NumericResult<CurveEvaluationResult> batchRejected = _evaluator.EvaluateMany(
            linear,
            [0d, 2d, 4d, 10d],
            batchShort,
            allow);
        Assert.False(batchRejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, batchRejected.ErrorCode);
        Assert.Contains("Estimated evaluation work v4 84 exceeds MaxIterations 83.", batchRejected.ErrorMessage);
    }

    [Fact]
    public void BatchMemoryAdmissionCoversTheWarningInventory()
    {
        CurveModelSnapshot linear = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        ImmutableArray<double>.Builder coordinates = ImmutableArray.CreateBuilder<double>(4_096);
        for (int index = 0; index < 4_096; index++)
        {
            coordinates.Add(10d);
        }

        NumericContext oneMegabyte = new(budget: new NumericBudget(1_000_000, 1, TimeSpan.FromSeconds(30)));
        NumericResult<CurveEvaluationResult> evaluated = _evaluator.EvaluateMany(
            linear,
            coordinates.ToImmutable(),
            oneMegabyte,
            allow);
        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(4_096, evaluated.Value.Count);
        Assert.Equal(4_096, evaluated.Value.ExtrapolatedCoordinateCount);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(evaluated.Warnings).Code);
    }

    [Fact]
    public void BatchExtrapolationMemoryAdmissionBoundaryAtOneMegabyte()
    {
        // F158: the opt-in batch estimate is 32N + 304 + 64 bytes, so the last batch admitted at the
        // whole-megabyte budget is N = 32_756 (1_048_560 bytes) and N = 32_757 (1_048_592 bytes) is
        // rejected. Both boundaries are executable through the public NumericBudget admission path.
        CurveModelSnapshot linear = Snapshot([3d, 5d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);
        NumericContext oneMegabyte = new(budget: new NumericBudget(1_000_000, 1, TimeSpan.FromSeconds(30)));

        ImmutableArray<double> admittedCoordinates = RepeatedCoordinate(32_756);
        NumericResult<CurveEvaluationResult> admittedBatch = _evaluator.EvaluateMany(
            linear,
            admittedCoordinates,
            oneMegabyte,
            allow);
        Assert.True(admittedBatch.IsSuccess, admittedBatch.IsSuccess ? string.Empty : admittedBatch.ErrorMessage);
        Assert.Equal(32_756, admittedBatch.Value.Count);
        Assert.Equal(32_756, admittedBatch.Value.ExtrapolatedCoordinateCount);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(admittedBatch.Warnings).Code);

        ImmutableArray<double> rejectedCoordinates = RepeatedCoordinate(32_757);
        NumericResult<CurveEvaluationResult> rejectedBatch = _evaluator.EvaluateMany(
            linear,
            rejectedCoordinates,
            oneMegabyte,
            allow);
        Assert.False(rejectedBatch.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejectedBatch.ErrorCode);
        Assert.Contains(
            "Estimated evaluation memory v4 1048592 bytes exceeds MaxMemoryMegabytes 1.",
            rejectedBatch.ErrorMessage);
        Assert.DoesNotContain("MaxIterations", rejectedBatch.ErrorMessage);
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

    private static ImmutableArray<double> RepeatedCoordinate(int count)
    {
        ImmutableArray<double>.Builder coordinates = ImmutableArray.CreateBuilder<double>(count);
        for (int index = 0; index < count; index++)
        {
            coordinates.Add(10d);
        }

        return coordinates.ToImmutable();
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
}
