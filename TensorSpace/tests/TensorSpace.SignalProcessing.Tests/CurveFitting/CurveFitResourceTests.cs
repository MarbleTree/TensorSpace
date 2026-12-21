using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// F127.4: the frozen version-1 formulas are
//   W_fit(N) = 108N + 254, W_attempt(N) = 110N + 273,
//   M_fit(N) = 80N + 2648, M_attempt(N) = 80N + 2840,
//   W_evalScalar = 9, W_evalBatch(N) = 9N + 32, M_evalScalar = 224, M_evalBatch(N) = 8N + 224.
// Admission is W <= budget, so exact equality is admitted and one unit below is rejected.
public class CurveFitResourceTests
{
    private readonly CurveRegressor _regressor = new();
    private readonly CurveModelEvaluator _evaluator = new();

    private const int FitSampleCount = 5;
    private const int FitWork = (108 * FitSampleCount) + 254;
    private const int AttemptWork = (110 * FitSampleCount) + 273;

    // 80N + 2648 crosses one megabyte between N = 13074 (1048568 bytes) and N = 13075 (1048648 bytes).
    private const int MemoryBoundaryLow = 13_074;
    private const int MemoryBoundaryHigh = 13_075;

    private const int BatchCoordinateCount = 4;
    private const int BatchWork = (9 * BatchCoordinateCount) + 32;

    [Fact]
    public void Fit_WorkEstimateIsAdmittedAtExactEquality()
    {
        ObservationSet observations = CreateObservations(FitSampleCount);

        NumericResult<CurveFitResult> atBoundary = _regressor.Fit(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: FitWork));
        Assert.True(atBoundary.IsSuccess, "the frozen work estimate must be admitted at equality");
    }

    [Fact]
    public void Fit_WorkEstimateIsRejectedOneUnitBelowBoundary()
    {
        ObservationSet observations = CreateObservations(FitSampleCount);

        NumericResult<CurveFitResult> belowBoundary = _regressor.Fit(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: FitWork - 1));

        Assert.False(belowBoundary.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, belowBoundary.ErrorCode);
        Assert.Contains("work v1", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{108 * FitSampleCount + 254}", belowBoundary.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Attempt_WorkEstimateChargesTheWrapper()
    {
        ObservationSet observations = CreateObservations(FitSampleCount);

        CurveFitAttempt atBoundary = _regressor.Attempt(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: AttemptWork));
        Assert.True(atBoundary.Success, "the attempt wrapper charge must still fit at equality");

        CurveFitAttempt belowBoundary = _regressor.Attempt(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: AttemptWork - 1));
        Assert.False(belowBoundary.Success);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, belowBoundary.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResourceBudget, belowBoundary.Stage);
        Assert.True(belowBoundary.FailureDiagnostics is null, "a resource rejection never carries a payload");

        // The same input is admissible for Fit, proving the wrapper is charged only on Attempt.
        NumericResult<CurveFitResult> fit = _regressor.Fit(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: AttemptWork - 1));
        Assert.True(fit.IsSuccess, "the Fit estimate is 2N + 19 units below the Attempt estimate");
    }

    [Fact]
    public void Fit_MemoryEstimateCrossesTheMegabyteBoundary()
    {
        ObservationSet low = CreateObservations(MemoryBoundaryLow);
        ObservationSet high = CreateObservations(MemoryBoundaryHigh);

        NumericResult<CurveFitResult> admitted = _regressor.Fit(
            low,
            new CurveFitOptions(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: 1));
        Assert.True(admitted.IsSuccess, "80N + 2648 bytes fits inside one megabyte at N = 13074");

        NumericResult<CurveFitResult> rejected = _regressor.Fit(
            high,
            new CurveFitOptions(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: 1));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("memory v1", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ScalarEvaluation_IsAdmittedAtNineIterationsOnly()
    {
        CurveModelSnapshot model = CreateSnapshot();

        NumericResult<double> admitted = _evaluator.Evaluate(model, 1d, Context(maxIterations: 9));
        Assert.True(admitted.IsSuccess, "W_evalScalar = 9 is admitted at exact equality");

        NumericResult<double> rejected = _evaluator.Evaluate(model, 1d, Context(maxIterations: 8));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("work v1", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BatchEvaluation_IsAdmittedAtNineNPlusThirtyTwoOnly()
    {
        CurveModelSnapshot model = CreateSnapshot();
        double[] coordinates = [0d, 1d, 2d, 3d];

        NumericResult<CurveEvaluationResult> admitted = _evaluator.EvaluateMany(model, coordinates, Context(maxIterations: BatchWork));
        Assert.True(admitted.IsSuccess, "W_evalBatch(4) = 68 is admitted at exact equality");
        Assert.Equal(BatchCoordinateCount, admitted.Value.Count);

        NumericResult<CurveEvaluationResult> rejected = _evaluator.EvaluateMany(model, coordinates, Context(maxIterations: BatchWork - 1));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("work v1", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Estimates_SaturateInsteadOfWrapping()
    {
        ObservationSet observations = CreateObservations(3);

        NumericResult<CurveFitResult> rejected = _regressor.Fit(
            observations,
            new CurveFitOptions(),
            Context(maxIterations: 1));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    private static ObservationSet CreateObservations(int count)
    {
        double[] coordinates = new double[count];
        double[] responses = new double[count];
        for (int index = 0; index < count; index++)
        {
            coordinates[index] = index;
            responses[index] = 3d + (2d * index);
        }

        return new(coordinates, responses, "sample", "unit");
    }

    private static CurveModelSnapshot CreateSnapshot()
    {
        CurveModelParameters parameters = new(
            5,
            2d,
            2d,
            0d,
            4d,
            [7d, 4d],
            "sample",
            "unit");
        return new(CurveModelDescriptor.Current, parameters);
    }

    private static NumericContext Context(int maxIterations = 100_000, int maxMemoryMegabytes = 16)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }
}
