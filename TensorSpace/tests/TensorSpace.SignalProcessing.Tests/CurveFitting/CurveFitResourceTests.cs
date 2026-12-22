using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// F127/F130: the frozen version-2 formulas are
//   W_fit(N) = 108N + 254, W_attempt(N) = 110N + 292,
//   M_fit(N) = 112N + 2488, M_attempt(N) = 112N + 3288,
//   W_evalScalar = 9, W_evalBatch(N) = 9N + 32, M_evalScalar = 480, M_evalBatch(N) = 32N + 304.
// Admission is estimate <= budget, so exact equality is admitted and one unit below is rejected.
public class CurveFitResourceTests
{
    private readonly CurveRegressor _regressor = new();
    private readonly CurveModelEvaluator _evaluator = new();

    private const int FitSampleCount = 5;
    private const int FitWork = (108 * FitSampleCount) + 254;
    private const int AttemptWork = (110 * FitSampleCount) + 292;

    // 112N + 2488 crosses one megabyte between N = 9340 (1048568 bytes) and N = 9341 (1048680 bytes).
    private const int FitMemoryBoundaryLow = 9_340;
    private const int FitMemoryBoundaryHigh = 9_341;

    // 112N + 3288 crosses one megabyte between N = 9332 (1048472 bytes) and N = 9333
    // (1048584 bytes); 112N + 2488 is still admitted at N = 9333 (1047784 bytes).
    private const int AttemptMemoryBoundaryLow = 9_332;
    private const int AttemptMemoryBoundaryHigh = 9_333;
    private const int BoundaryWorkBudget = 3_000_000;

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
        Assert.Contains("work v2", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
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
        Assert.True(fit.IsSuccess, "the Fit estimate is 2N + 38 units below the Attempt estimate");
    }

    [Fact]
    public void Attempt_MemoryEstimateChargesThePublicationWrapper()
    {
        // F130: the interrupted-publication path allocates a second attempt wrapper and its
        // failure message, so the attempt inventory sits a fixed 800 bytes above the fit
        // inventory for every sample count.
        for (int sampleCount = 2; sampleCount <= 64; sampleCount += 31)
        {
            long difference = CurveResourceEstimator.AttemptMemoryBytes(sampleCount)
                - CurveResourceEstimator.FitMemoryBytes(sampleCount);
            Assert.Equal(800L, difference);
        }

        ObservationSet observations = CreateObservations(FitSampleCount);
        CurveFitAttempt admitted = _regressor.Attempt(
            observations,
            new CurveFitOptions(),
            Context(maxMemoryMegabytes: 1));
        Assert.True(admitted.Success, "112N + 3288 bytes is admitted inside one megabyte for N = 5");
    }

    [Fact]
    public void Fit_MemoryEstimateCrossesTheMegabyteBoundary()
    {
        ObservationSet low = CreateObservations(FitMemoryBoundaryLow);
        ObservationSet high = CreateObservations(FitMemoryBoundaryHigh);

        NumericResult<CurveFitResult> admitted = _regressor.Fit(
            low,
            new CurveFitOptions(),
            Context(maxIterations: BoundaryWorkBudget, maxMemoryMegabytes: 1));
        Assert.True(admitted.IsSuccess, "112N + 2488 bytes fits inside one megabyte at N = 9340");

        NumericResult<CurveFitResult> rejected = _regressor.Fit(
            high,
            new CurveFitOptions(),
            Context(maxIterations: BoundaryWorkBudget, maxMemoryMegabytes: 1));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("memory v2", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{112 * FitMemoryBoundaryHigh + 2488}", rejected.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Attempt_MemoryEstimateCrossesTheMegabyteBoundary()
    {
        // F130 (final validation correction): the attempt inventory sits 800 bytes above the fit
        // inventory, so it crosses one megabyte 8 samples earlier than Fit does.
        ObservationSet low = CreateObservations(AttemptMemoryBoundaryLow);
        ObservationSet high = CreateObservations(AttemptMemoryBoundaryHigh);

        CurveFitAttempt admitted = _regressor.Attempt(
            low,
            new CurveFitOptions(),
            Context(maxIterations: BoundaryWorkBudget, maxMemoryMegabytes: 1));
        Assert.True(admitted.Success, "112N + 3288 bytes is admitted inside one megabyte at N = 9332");

        CurveFitAttempt rejected = _regressor.Attempt(
            high,
            new CurveFitOptions(),
            Context(maxIterations: BoundaryWorkBudget, maxMemoryMegabytes: 1));
        Assert.False(rejected.Success);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, rejected.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResourceBudget, rejected.Stage);
        Assert.True(rejected.FailureDiagnostics is null, "a resource rejection never carries a payload");
        Assert.Contains("memory v2", rejected.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{112 * AttemptMemoryBoundaryHigh + 3288}", rejected.FailureMessage, StringComparison.Ordinal);

        // The same sample count is still admissible for Fit under the same one-megabyte budget.
        NumericResult<CurveFitResult> fit = _regressor.Fit(
            high,
            new CurveFitOptions(),
            Context(maxIterations: BoundaryWorkBudget, maxMemoryMegabytes: 1));
        Assert.True(fit.IsSuccess, "112N + 2488 bytes is admitted at N = 9333, 800 bytes below the attempt estimate");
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
        Assert.Contains("work v2", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ScalarEvaluation_MemoryEstimateIsAdmittedAtTheSmallestBudget()
    {
        Assert.Equal(480L, CurveResourceEstimator.ScalarEvaluationMemoryBytes());

        CurveModelSnapshot model = CreateSnapshot();
        NumericResult<double> admitted = _evaluator.Evaluate(
            model,
            1d,
            Context(maxIterations: 100_000, maxMemoryMegabytes: 1));
        Assert.True(admitted.IsSuccess, "480 bytes is admitted inside the smallest representable budget");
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
        Assert.Contains("work v2", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BatchEvaluation_MemoryEstimateCrossesTheMegabyteBoundary()
    {
        // F130: the batch inventory charges two builder-plus-immutable copies per coordinate,
        // so 32N + 304 crosses one megabyte at N = 32759.
        double[] low = new double[32_758];
        double[] high = new double[32_759];
        CurveModelSnapshot model = CreateSnapshot();

        NumericResult<CurveEvaluationResult> admitted = _evaluator.EvaluateMany(
            model,
            low,
            Context(maxIterations: 1_000_000, maxMemoryMegabytes: 1));
        Assert.True(admitted.IsSuccess, "32N + 304 bytes fits inside one megabyte at N = 32758");
        Assert.Equal(32_758, admitted.Value.Count);

        NumericResult<CurveEvaluationResult> rejected = _evaluator.EvaluateMany(
            model,
            high,
            Context(maxIterations: 1_000_000, maxMemoryMegabytes: 1));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("memory v2", rejected.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InterruptedPublication_StillChargesTheAttemptEstimate()
    {
        // F130/F131: a deadline that expires at the publication checkpoint is charged by the
        // attempt estimate, and the discarded result exposes neither a partial result nor
        // diagnostics.
        CurveRegressor timed = new(phase => phase == "attempt publication"
            ? TimeSpan.FromMilliseconds(1)
            : TimeSpan.Zero);
        ObservationSet observations = CreateObservations(FitSampleCount);

        CurveFitAttempt attempt = timed.Attempt(
            observations,
            new CurveFitOptions(),
            new NumericContext(budget: new NumericBudget(AttemptWork, 16, TimeSpan.FromMilliseconds(1))));

        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.TimeBudget, attempt.Stage);
        Assert.True(attempt.Result is null, "the completed result is discarded when publication cancels");
        Assert.True(attempt.FailureDiagnostics is null, "an interrupted publication exposes no diagnostics");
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
