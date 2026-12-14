using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

// F81 and F82 closure corrections. F81 replaces the "everything fits in 64 bytes"
// assumption with explicit engineering allowances: one 96-byte object allowance per
// simultaneously live object, a 32-byte array-header allowance, and per-sample charges
// for the trace stage updates the wrapper performs. F82 removes the redundant warnings
// parameter from the attempt constructor, derives Warnings from the wrapped numeric
// result, and ties execution-control failure codes to their required stages (T2.6-NUMERICAL-SPEC.md
// section 4.1).
public class HarmonicFitAttemptClosureTests
{
    private readonly HarmonicRegressor _regressor = new();

    private const int SampleCount = 64;
    private const int ParameterCount = 3;
    private const int LegacyWork = 2540;

    // Engineering allowances established by F81 (T2.6-NUMERICAL-SPEC.md section 4.1):
    // one 96-byte object allowance per simultaneously live object and a 32-byte
    // array-header allowance.

    // Intercept-only (p = 1) fixtures. The version-2 byte count is 72N + 1232, so each
    // fixture places one version-3 charge on exact equality with a whole-megabyte
    // budget: 116490 leaves 96 bytes (the extrema carrier), 87361 leaves 232 bytes
    // (8p + 32 header + two object allowances for builder and carrier) and 72794 leaves
    // 480 bytes (five wrapper object allowances).
    private const int CarrierSampleCount = 116_490;
    private const int CarrierMiB = 8;
    private const int ArraySampleCount = 87_361;
    private const int ArrayMiB = 6;
    private const int WrapperSampleCount = 72_794;
    private const int WrapperMiB = 5;

    [Fact]
    public void ClosureAttempt_ExtremaChargeIsOneObjectAllowance()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(CarrierSampleCount, 1d / CarrierSampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> legacy = _regressor.Fit(
            input,
            new HarmonicFitOptions([]),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: CarrierMiB));
        NumericResult<HarmonicFitResult> extrema = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: CarrierMiB));
        NumericResult<HarmonicFitResult> extremaBelow = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: CarrierMiB - 1));
        NumericResult<HarmonicFitResult> fullArray = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: CarrierMiB));

        Assert.True(legacy.IsSuccess, "the version-2 reservation keeps 96 bytes of slack at this budget");
        Assert.True(extrema.IsSuccess, "one 96-byte object allowance lands on exact equality with the budget");
        Assert.False(extremaBelow.IsSuccess);
        Assert.Contains("memory v3", extremaBelow.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(fullArray.IsSuccess, "the full-array charge must exceed the extrema carrier allowance");
        Assert.Contains("memory v3", fullArray.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        Assert.True(extrema.IsSuccess);
        HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(extrema.Value.SolverDiagnostics);
        Assert.Empty(carrier.SingularValues);
    }

    [Fact]
    public void ClosureAttempt_FullArrayChargeCoversBuilderArrayHeaderAndCarrier()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(ArraySampleCount, 1d / ArraySampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> legacy = _regressor.Fit(
            input,
            new HarmonicFitOptions([]),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: ArrayMiB));
        NumericResult<HarmonicFitResult> extrema = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: ArrayMiB));
        NumericResult<HarmonicFitResult> fullArray = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: ArrayMiB));
        NumericResult<HarmonicFitResult> fullArrayBelow = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: ArrayMiB - 1));
        HarmonicFitAttempt wrapped = _regressor.Attempt(
            input,
            Options(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: ArrayMiB));

        Assert.True(legacy.IsSuccess, "the version-2 reservation keeps 232 bytes of slack at this budget");
        Assert.True(extrema.IsSuccess, "the carrier allowance alone stays inside the same budget");
        Assert.True(fullArray.IsSuccess,
            "8p payload plus a 32-byte header allowance plus builder and carrier allowances land on exact equality");
        Assert.False(fullArrayBelow.IsSuccess);
        Assert.Contains("memory v3", fullArrayBelow.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HarmonicFitOutcome.Rejected, wrapped.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, wrapped.FailureCode);
        Assert.Contains("memory v3", wrapped.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(wrapped.Diagnostics is null, "the reservation is checked before any numerical processing");

        Assert.True(fullArray.IsSuccess);
        HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(fullArray.Value.SolverDiagnostics);
        Assert.Single(carrier.SingularValues);
        Assert.Equal(carrier.SingularValues[0], carrier.MaximumSingularValue);
        Assert.Equal(carrier.SingularValues[0], carrier.MinimumSingularValue);
    }

    [Fact]
    public void ClosureAttempt_WrapperChargeIsFiveObjectAllowances()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(WrapperSampleCount, 1d / WrapperSampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> legacy = _regressor.Fit(
            input,
            new HarmonicFitOptions([]),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WrapperMiB));
        HarmonicFitAttempt atBoundary = _regressor.Attempt(
            input,
            Options(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WrapperMiB));
        HarmonicFitAttempt belowBoundary = _regressor.Attempt(
            input,
            Options(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WrapperMiB - 1));

        Assert.True(legacy.IsSuccess, "the version-2 reservation keeps 480 bytes of slack at this budget");
        Assert.Equal(HarmonicFitOutcome.Succeeded, atBoundary.Outcome);
        Assert.True(atBoundary.Fit.IsSuccess,
            "five object allowances (trace, attempt, replacement attempt, replacement result, execution-control result) land on exact equality");
        Assert.Equal(HarmonicFitOutcome.Rejected, belowBoundary.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, belowBoundary.FailureCode);
        Assert.Contains("memory v3", belowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(belowBoundary.Diagnostics is null, "an execution-control rejection never publishes diagnostics");
    }

    [Fact]
    public void ClosureAttempt_PerSampleTraceStageWorkIsCharged()
    {
        SampledSeries narrow = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        SampledSeries wide = SeriesFactory.CreateUniformSeries(CreateTone(2 * SampleCount, 7d / (2 * SampleCount), 1d, 0d, 0d));

        // The version-2 work estimate for N = 128, p = 3 and the wrapper charge of 19
        // fixed units plus 2 units per sample.
        const int wideLegacyWork = 4972;
        const int wideAttemptWork = wideLegacyWork + 19 + (2 * (2 * SampleCount));
        const int narrowAttemptWork = LegacyWork + 19 + (2 * SampleCount);

        HarmonicFitAttempt narrowAtBoundary = _regressor.Attempt(
            narrow,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: narrowAttemptWork));
        HarmonicFitAttempt narrowBelowBoundary = _regressor.Attempt(
            narrow,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: narrowAttemptWork - 1));
        HarmonicFitAttempt wideAtBoundary = _regressor.Attempt(
            wide,
            Options(frequencies: new double[] { 7d / (2 * SampleCount) }),
            Context(maxIterations: wideAttemptWork));
        HarmonicFitAttempt wideBelowBoundary = _regressor.Attempt(
            wide,
            Options(frequencies: new double[] { 7d / (2 * SampleCount) }),
            Context(maxIterations: wideAttemptWork - 1));

        Assert.Equal(HarmonicFitOutcome.Succeeded, narrowAtBoundary.Outcome);
        Assert.Equal(HarmonicFitOutcome.Rejected, narrowBelowBoundary.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, narrowBelowBoundary.FailureCode);
        Assert.Contains("work v3", narrowBelowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HarmonicFitOutcome.Succeeded, wideAtBoundary.Outcome);
        Assert.Equal(HarmonicFitOutcome.Rejected, wideBelowBoundary.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, wideBelowBoundary.FailureCode);
        Assert.Contains("work v3", wideBelowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);

        // Doubling the sample count grows the wrapper charge by two units per added sample
        // on top of the growth the version-2 estimate already charges.
        Assert.Equal((wideAttemptWork - narrowAttemptWork) - (wideLegacyWork - LegacyWork), 2 * SampleCount);
    }

    [Fact]
    public void ClosureAttempt_ExecutionControlCodesRequireTheirOwnStage()
    {
        NumericResult<HarmonicFitResult> cancelled = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.CancellationRequested,
            "Harmonic fit cancelled at fit preflight.");
        NumericResult<HarmonicFitResult> timedOut = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.TimeBudgetExceeded,
            "Harmonic fit exceeded the time budget at solver diagnostics publication.");
        NumericResult<HarmonicFitResult> budget = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.ResourceBudgetExceeded,
            "Harmonic fit exceeded the work budget (work v3).");

        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, cancelled, HarmonicFitFailureStage.TimeBudget, HarmonicFitErrorCodes.CancellationRequested, cancelled.ErrorMessage, null));
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, cancelled, HarmonicFitFailureStage.ResourceBudget, HarmonicFitErrorCodes.CancellationRequested, cancelled.ErrorMessage, null));
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, timedOut, HarmonicFitFailureStage.Cancellation, HarmonicFitErrorCodes.TimeBudgetExceeded, timedOut.ErrorMessage, null));
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, budget, HarmonicFitFailureStage.RankRejection, HarmonicFitErrorCodes.ResourceBudgetExceeded, budget.ErrorMessage, null));

        HarmonicFitAttempt consistent = new HarmonicFitAttempt(
            HarmonicFitOutcome.Rejected,
            cancelled,
            HarmonicFitFailureStage.Cancellation,
            HarmonicFitErrorCodes.CancellationRequested,
            cancelled.ErrorMessage,
            null);
        Assert.Equal(HarmonicFitFailureStage.Cancellation, consistent.FailureStage);
        Assert.Equal(HarmonicFitErrorCodes.CancellationRequested, consistent.FailureCode);
    }

    [Fact]
    public void ClosureAttempt_ExecutionControlCodesNeverCarryDiagnostics()
    {
        HarmonicFitFailureDiagnostics diagnostics = new HarmonicFitFailureDiagnostics(
            numericalRank: 2,
            rankTolerance: 1e-12,
            maximumSingularValue: 8d,
            minimumSingularValue: 1e-9,
            singularValues: [8d, 1e-9],
            conditionNumberAvailable: false,
            conditionNumber: 0d);

        NumericResult<HarmonicFitResult> cancelled = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.CancellationRequested,
            "Harmonic fit cancelled during numerical processing.");
        NumericResult<HarmonicFitResult> budget = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.ResourceBudgetExceeded,
            "Harmonic fit exceeded the work budget (work v3).");

        // The stage is irrelevant: an execution-control code rejects diagnostics outright.
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, cancelled, HarmonicFitFailureStage.LeastSquaresSolve, HarmonicFitErrorCodes.CancellationRequested, cancelled.ErrorMessage, diagnostics));
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, cancelled, HarmonicFitFailureStage.ResultPublication, HarmonicFitErrorCodes.CancellationRequested, cancelled.ErrorMessage, diagnostics));
        Assert.Throws<ArgumentException>(
            () => new HarmonicFitAttempt(HarmonicFitOutcome.Rejected, budget, HarmonicFitFailureStage.ResourceBudget, HarmonicFitErrorCodes.ResourceBudgetExceeded, budget.ErrorMessage, diagnostics));

        // A solver stage with a solver code still publishes diagnostics.
        NumericResult<HarmonicFitResult> rankDeficient = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.RankDeficient,
            "Harmonic fit rejected because the design matrix is rank deficient.");
        HarmonicFitAttempt published = new HarmonicFitAttempt(
            HarmonicFitOutcome.Rejected,
            rankDeficient,
            HarmonicFitFailureStage.RankRejection,
            HarmonicFitErrorCodes.RankDeficient,
            rankDeficient.ErrorMessage,
            diagnostics);
        Assert.True(published.Diagnostics is not null, "a solver-stage rejection still publishes diagnostics");
        Assert.Equal(HarmonicFitFailureStage.RankRejection, published.FailureStage);
    }

    [Fact]
    public void ClosureAttempt_WarningsComeFromTheWrappedResult()
    {
        NumericResult<HarmonicFitResult> fit = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.RankDeficient,
            "Harmonic fit rejected because the design matrix is rank deficient.",
            [
                new NumericWarning(HarmonicFitErrorCodes.RankDeficient, "Design column 1 cannot be normalized."),
                new NumericWarning(HarmonicFitErrorCodes.IllConditioned, "The design matrix is ill-conditioned."),
            ]);

        HarmonicFitAttempt attempt = new HarmonicFitAttempt(
            HarmonicFitOutcome.Rejected,
            fit,
            HarmonicFitFailureStage.RankRejection,
            HarmonicFitErrorCodes.RankDeficient,
            fit.ErrorMessage,
            null);

        Assert.Equal(fit.Warnings.Length, attempt.Warnings.Length);
        for (var index = 0; index < fit.Warnings.Length; index++)
        {
            Assert.Equal(fit.Warnings[index].Code, attempt.Warnings[index].Code);
            Assert.Equal(fit.Warnings[index].Message, attempt.Warnings[index].Message);
        }

        NumericResult<HarmonicFitResult> unwarned = NumericResult<HarmonicFitResult>.Failure(
            HarmonicFitErrorCodes.RankDeficient,
            "Harmonic fit rejected because the design matrix is rank deficient.");
        HarmonicFitAttempt rejected = new HarmonicFitAttempt(
            HarmonicFitOutcome.Rejected,
            unwarned,
            HarmonicFitFailureStage.RankRejection,
            HarmonicFitErrorCodes.RankDeficient,
            unwarned.ErrorMessage,
            null);
        Assert.Empty(rejected.Warnings);
    }

    [Fact]
    public void ClosureAttempt_WarningsTrackTheFitThroughThePublicApi()
    {
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        HarmonicFitOptions options = Options(
            frequencies: new double[] { firstFrequency, secondFrequency },
            illConditioningPolicy: IllConditioningPolicy.AllowWithWarning,
            retention: HarmonicSingularValueRetention.Extrema);
        NumericContext context = Context(maxIterations: 1_000_000, maxMemoryMegabytes: 16);

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(input, options, context);
        HarmonicFitAttempt attempt = _regressor.Attempt(input, options, context);

        Assert.True(fit.IsSuccess);
        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(fit.Warnings.Length, attempt.Warnings.Length);
        for (var index = 0; index < fit.Warnings.Length; index++)
        {
            Assert.Equal(fit.Warnings[index].Code, attempt.Warnings[index].Code);
            Assert.Equal(fit.Warnings[index].Message, attempt.Warnings[index].Message);
        }

        Assert.Contains(attempt.Warnings, warning => warning.Code == HarmonicFitErrorCodes.IllConditioned);
    }

    private static HarmonicFitOptions Options(
        double[]? frequencies = null,
        bool includeLinearTrend = false,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject,
        HarmonicSingularValueRetention retention = HarmonicSingularValueRetention.None)
    {
        return new(frequencies ?? new double[0], includeLinearTrend, illConditioningPolicy, retention);
    }

    private static NumericContext Context(int maxIterations = 100_000, int maxMemoryMegabytes = 16)
    {
        return new(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static double[] CreateTone(int sampleCount, double frequency, double amplitude, double phase, double offset)
    {
        double[] values = new double[sampleCount];
        for (var index = 0; index < sampleCount; index++)
        {
            values[index] = offset + (amplitude * Math.Cos(2d * Math.PI * frequency * index + phase));
        }

        return values;
    }

    private static (SampledSeries Input, double FirstFrequency, double SecondFrequency) CreateCloseFrequencySeries(
        double separation,
        double observationScale)
    {
        var firstFrequency = 8d / 128d;
        var secondFrequency = firstFrequency + separation;
        var values = new double[128];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = observationScale * Math.Cos(2d * Math.PI * firstFrequency * index);
        }

        return (SeriesFactory.CreateUniformSeries(values), firstFrequency, secondFrequency);
    }
}
