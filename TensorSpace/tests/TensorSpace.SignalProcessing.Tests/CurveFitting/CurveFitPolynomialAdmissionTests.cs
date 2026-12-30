using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2-R1 F146: the degree-dependent v3 inventories and their admission boundaries, asserted
// against the predeclared formulas of docs/T7.2-CP0-DESIGN.md sections 4.3/4.4 rather than against
// production output. Admission is estimate <= budget, so exact equality is admitted and one unit
// below is rejected. The accepted v2 figures for degree one with retention None stay asserted by
// CurveFitResourceTests; nothing here re-asserts them.
public class CurveFitPolynomialAdmissionTests
{
    private readonly CurveRegressor _regressor = new();
    private readonly CurveModelEvaluator _evaluator = new();

    private static ObservationSet CreateObservations(int count)
    {
        double[] coordinates = new double[count];
        double[] responses = new double[count];
        for (int index = 0; index < count; index++)
        {
            coordinates[index] = index;
            responses[index] = (index % 11) - 5;
        }

        return new(coordinates, responses, "sample", "unit");
    }

    private static NumericContext WorkContext(int maxIterations)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, 16, TimeSpan.FromSeconds(30)));
    }

    // ---------------- F146.1: degree-dependent Fit and Attempt estimates ----------------

    private void CheckShape(int degree, int sampleCount)
    {
        long p = degree + 1L;
        long expectedFitWork = ((3L * p * p) + (17L * p) + 75L) * sampleCount
            + ((6L * p * p * p) + (3L * p * p) + (11L * p) + 147L);
        long expectedFitMemory = (88L + (24L * p)) * sampleCount
            + ((40L * p * p) + (104L * p) + 2296L);

        Assert.True(3 == CurveResourceEstimator.SelectedFitVersion(degree, CurveSingularValueRetention.None), "degree zero and above select the v3 fit model");
        Assert.Equal(expectedFitWork, CurveResourceEstimator.FitWork(sampleCount, degree));
        Assert.Equal(expectedFitWork + (2L * sampleCount) + 38L, CurveResourceEstimator.AttemptWork(sampleCount, degree));
        Assert.Equal(expectedFitMemory, CurveResourceEstimator.FitMemoryBytes(sampleCount, degree));
        Assert.Equal(expectedFitMemory + 800L, CurveResourceEstimator.AttemptMemoryBytes(sampleCount, degree));

        // Exact-budget admission and one-unit-below rejection on both surfaces.
        ObservationSet observations = CreateObservations(sampleCount);
        CurveFitOptions options = new CurveFitOptions(degree: degree);

        NumericResult<CurveFitResult> fitAtBoundary = _regressor.Fit(observations, options, WorkContext((int)expectedFitWork));
        Assert.True(fitAtBoundary.IsSuccess, "the v3 work estimate is admitted at exact equality");

        NumericResult<CurveFitResult> fitBelowBoundary = _regressor.Fit(observations, options, WorkContext((int)expectedFitWork - 1));
        Assert.False(fitBelowBoundary.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, fitBelowBoundary.ErrorCode);
        Assert.Contains("work v3", fitBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{expectedFitWork}", fitBelowBoundary.ErrorMessage, StringComparison.Ordinal);

        CurveFitAttempt attemptAtBoundary = _regressor.Attempt(observations, options, WorkContext((int)(expectedFitWork + (2L * sampleCount) + 38L)));
        Assert.True(attemptAtBoundary.Success, "the v3 attempt estimate is admitted at exact equality");

        CurveFitAttempt attemptBelowBoundary = _regressor.Attempt(observations, options, WorkContext((int)(expectedFitWork + (2L * sampleCount) + 38L) - 1));
        Assert.False(attemptBelowBoundary.Success);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, attemptBelowBoundary.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResourceBudget, attemptBelowBoundary.Stage);
        Assert.True(attemptBelowBoundary.FailureDiagnostics is null, "a resource rejection carries no payload");
        Assert.True(attemptBelowBoundary.SolverDiagnostics is null, "a resource rejection publishes no solver diagnostics");
        Assert.Contains("work v3", attemptBelowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{expectedFitWork + (2L * sampleCount) + 38L}", attemptBelowBoundary.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Estimates_DegreeDependentFitAndAttemptInventories()
    {
        // The §4.1 shapes of the checkpoint table, each with its own degree-dependent estimate.
        CheckShape(0, 3);
        CheckShape(2, 5);
        CheckShape(3, 5);
        CheckShape(6, 9);
        CheckShape(2, 4);
        CheckShape(2, 7);
        CheckShape(10, 11);
    }

    // ---------------- F146.2: retention work surcharges at the exact boundary ----------------

    private void CheckRetentionSurcharges(int degree, int sampleCount)
    {
        long p = degree + 1L;
        long plain = CurveResourceEstimator.FitWork(sampleCount, degree);
        long extrema = CurveResourceEstimator.FitWork(sampleCount, degree, CurveSingularValueRetention.Extrema);
        long fullArray = CurveResourceEstimator.FitWork(sampleCount, degree, CurveSingularValueRetention.FullArray);

        // §4.3: Extrema charges the p - 1 descending-order validations; FullArray adds the p copy
        // units of the published array. The base is the v3 unretained figure, which is what the
        // retention modes select; at degree one the unretained surface still selects v2.
        long v3Plain = ((3L * p * p) + (17L * p) + 75L) * sampleCount
            + ((6L * p * p * p) + (3L * p * p) + (11L * p) + 147L);
        Assert.Equal(v3Plain + (p - 1L), extrema);
        Assert.Equal(v3Plain + ((2L * p) - 1L), fullArray);
        if (degree != 1)
        {
            Assert.Equal(v3Plain, plain);
        }
        else
        {
            Assert.Equal((108L * sampleCount) + 254L, plain);
        }

        ObservationSet observations = CreateObservations(sampleCount);
        CurveSingularValueRetention[] retentions = [CurveSingularValueRetention.Extrema, CurveSingularValueRetention.FullArray];
        foreach (CurveSingularValueRetention retention in retentions)
        {
            long estimate = CurveResourceEstimator.FitWork(sampleCount, degree, retention);
            CurveFitOptions options = new CurveFitOptions(degree: degree) with { SingularValueRetention = retention };
            Assert.True(3 == CurveResourceEstimator.SelectedFitVersion(degree, retention), "retention selects the v3 model even at degree one");

            NumericResult<CurveFitResult> atBoundary = _regressor.Fit(observations, options, WorkContext((int)estimate));
            Assert.True(atBoundary.IsSuccess, "the retention-charged estimate is admitted at exact equality");

            NumericResult<CurveFitResult> belowBoundary = _regressor.Fit(observations, options, WorkContext((int)estimate - 1));
            Assert.False(belowBoundary.IsSuccess);
            Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, belowBoundary.ErrorCode);
            Assert.Contains("work v3", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"{estimate}", belowBoundary.ErrorMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Estimates_RetentionWorkSurchargesAdmitAndRejectAtTheExactBoundary()
    {
        CheckRetentionSurcharges(0, 3);
        CheckRetentionSurcharges(2, 5);
        CheckRetentionSurcharges(6, 9);
        CheckRetentionSurcharges(1, 5);
    }

    // ---------------- F146.3: evaluation-surface boundaries at degree zero and above ----------------

    private static CurveModelSnapshot CreateSnapshot(int degree, int trainingSampleCount)
    {
        ImmutableArray<double>.Builder coefficients = ImmutableArray.CreateBuilder<double>(degree + 1);
        for (int index = 0; index <= degree; index++)
        {
            coefficients.Add(index);
        }

        CurveModelParameters parameters = new(
            trainingSampleCount,
            0d,
            1d,
            -1d,
            1d,
            coefficients.ToImmutable(),
            "sample",
            "unit");
        return new(CurveModelDescriptor.Current, parameters);
    }

    private void CheckEvaluationBoundaries(int degree, int trainingSampleCount, int coordinateCount)
    {
        long p = degree + 1L;
        long scalarWork = (2L * p) + 5L;
        long batchWork = (scalarWork * coordinateCount) + 32L;

        Assert.True(3 == CurveResourceEstimator.SelectedEvaluationVersion(degree), "degree zero and above select the v3 evaluation model");
        Assert.Equal(scalarWork, CurveResourceEstimator.ScalarEvaluationWork(degree));
        Assert.Equal(batchWork, CurveResourceEstimator.BatchEvaluationWork(coordinateCount, degree));
        Assert.Equal(480L, CurveResourceEstimator.ScalarEvaluationMemoryBytes());
        Assert.Equal((32L * coordinateCount) + 304L, CurveResourceEstimator.BatchEvaluationMemoryBytes(coordinateCount));

        CurveModelSnapshot model = CreateSnapshot(degree, trainingSampleCount);
        Assert.Equal(degree, model.Parameters.Degree);

        NumericResult<double> scalarAtBoundary = _evaluator.Evaluate(model, 0d, WorkContext((int)scalarWork));
        Assert.True(scalarAtBoundary.IsSuccess, "the scalar evaluation estimate is admitted at exact equality");

        NumericResult<double> scalarBelowBoundary = _evaluator.Evaluate(model, 0d, WorkContext((int)scalarWork - 1));
        Assert.False(scalarBelowBoundary.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, scalarBelowBoundary.ErrorCode);
        Assert.Contains("work v3", scalarBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{scalarWork}", scalarBelowBoundary.ErrorMessage, StringComparison.Ordinal);

        double[] coordinates = new double[coordinateCount];
        NumericResult<CurveEvaluationResult> batchAtBoundary = _evaluator.EvaluateMany(model, coordinates, WorkContext((int)batchWork));
        Assert.True(batchAtBoundary.IsSuccess, "the batch evaluation estimate is admitted at exact equality");
        Assert.Equal(coordinateCount, batchAtBoundary.Value.Count);

        NumericResult<CurveEvaluationResult> batchBelowBoundary = _evaluator.EvaluateMany(model, coordinates, WorkContext((int)batchWork - 1));
        Assert.False(batchBelowBoundary.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ResourceBudgetExceeded, batchBelowBoundary.ErrorCode);
        Assert.Contains("work v3", batchBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{batchWork}", batchBelowBoundary.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluation_DegreeZeroAndHigherDegreeBoundaries()
    {
        // W_evalScalar = 2p + 5 and W_evalBatch = (2p + 5)N + 32 at p = 1, 3 and 7.
        CheckEvaluationBoundaries(0, 2, 4);
        CheckEvaluationBoundaries(2, 3, 4);
        CheckEvaluationBoundaries(6, 7, 3);
    }

    [Fact]
    public void Evaluation_DegreeOneStillSelectsTheFrozenV2Model()
    {
        Assert.Equal(2, CurveResourceEstimator.SelectedEvaluationVersion(1));
        Assert.Equal(9L, CurveResourceEstimator.ScalarEvaluationWork(1));
        Assert.Equal(68L, CurveResourceEstimator.BatchEvaluationWork(4, 1));
    }

    // ---------------- F146.8: the ceiling is independent of default-budget admission ----------------

    [Fact]
    public void DefaultBudget_RejectsTheMaximumSupportedDegree()
    {
        // §4.7: at the published ceiling p = 63 the minimal admissible fit needs W_fit = 2 335 368
        // units and M_fit = 268 408 bytes, so the default 100 000-iteration work budget rejects it
        // as curve.resource_budget_exceeded at ResourceBudget, never as curve.invalid_degree.
        const int sampleCount = 63;
        double[] coordinates = new double[sampleCount];
        double[] responses = new double[sampleCount];
        for (int index = 0; index < sampleCount; index++)
        {
            coordinates[index] = index;
            responses[index] = index % 3;
        }

        ObservationSet observations = new(coordinates, responses, "sample", "unit");
        CurveFitOptions ceiling = new CurveFitOptions(degree: 62);

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, ceiling, Context());
        Assert.False(fit.IsSuccess);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, fit.ErrorCode);
        Assert.Contains("work v3", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2335368", fit.ErrorMessage, StringComparison.Ordinal);

        CurveFitAttempt attempt = _regressor.Attempt(observations, ceiling, Context());
        Assert.False(attempt.Success);
        Assert.Equal(CurveFitErrorCodes.ResourceBudgetExceeded, attempt.FailureCode);
        Assert.Equal(CurveFitFailureStage.ResourceBudget, attempt.Stage);
        Assert.True(attempt.FailureDiagnostics is null, "a resource rejection carries no payload");
        Assert.True(attempt.SolverDiagnostics is null, "a resource rejection publishes no solver diagnostics");

        // The same shape is resource-admitted under the accepted boundary-test budgets, which is what
        // makes the ceiling a policy rather than a budget artefact. Any remaining failure at p = 63 is
        // a numerical decision of the design, never a budget rejection.
        NumericContext boundaryContext = new NumericContext(budget: new NumericBudget(3_000_000, 1, TimeSpan.FromSeconds(30)));
        NumericResult<CurveFitResult> boundary = _regressor.Fit(observations, ceiling, boundaryContext);
        Assert.True(
            boundary.ErrorCode != CurveFitErrorCodes.ResourceBudgetExceeded,
            "the ceiling shape is resource-admitted at 1 MiB and 3 000 000 iterations");
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }
}
