using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicFitAttemptRefinementTests
{
    private readonly HarmonicRegressor _regressor = new();

    private const int SampleCount = 64;
    private const int ParameterCount = 3;

    // Version-2 work estimate for the N = 64, p = 3 fixture (T2.6-NUMERICAL-SPEC.md section 4.1).
    private const int LegacyWork = 2540;

    // Refined version-3 charges: Extrema adds 8 work units, FullArray adds p + 10,
    // and the Attempt wrapper adds 19 fixed work units plus 2 per sample and five
    // 96-byte object allowances, because it owns the HarmonicFitTrace, the HarmonicFitAttempt
    // record, the replacement attempt record, the replacement numeric result built
    // when the final publication checkpoint interrupts an operation, and the
    // execution-control result returned alongside it.
    private const int AttemptWork = 2687;

    private const int WideSampleCount = 116_490;
    private const int WideMiB = 8;

    // The close-frequency fixture has one intercept plus two frequencies, so the
    // numerical-rank classification checkpoint runs five times.
    private const int CloseFrequencyParameterCount = 5;

    [Fact]
    public void RefinedAttempt_RetainedArrayIsExactlyParameterCountAndSingleOwned()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(attempt.Fit.Value.SolverDiagnostics);
        Assert.Equal(ParameterCount, carrier.SingularValues.Length);
        Assert.Equal(ParameterCount, carrier.ParameterCount);
        Assert.Equal(HarmonicSingularValueRetention.FullArray, carrier.Retention);
        Assert.True(carrier.MinimumSingularValue >= 0d && double.IsFinite(carrier.MinimumSingularValue),
            "the retained minimum extremum must be finite and non-negative");
        Assert.True(double.IsFinite(carrier.MaximumSingularValue) && carrier.MaximumSingularValue >= carrier.MinimumSingularValue,
            "the retained extrema must be finite and correctly ordered");
        Assert.Equal(carrier.SingularValues[0], carrier.MaximumSingularValue);
        Assert.Equal(carrier.SingularValues[carrier.SingularValues.Length - 1], carrier.MinimumSingularValue);
    }

    [Fact]
    public void RefinedAttempt_RejectedFullArraySharesOneRetainedArrayWithExtrema()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { 7d / SampleCount, Math.BitIncrement(7d / SampleCount) },
                retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.Equal(5, diagnostics.SingularValues.Length);
        Assert.Equal(diagnostics.SingularValues[0], diagnostics.MaximumSingularValue);
        Assert.Equal(diagnostics.SingularValues[diagnostics.SingularValues.Length - 1], diagnostics.MinimumSingularValue);
        Assert.True(diagnostics.MinimumSingularValue >= 0d && double.IsFinite(diagnostics.MaximumSingularValue),
            "the shared retained buffer and the extrema must describe the same provider values");
        Assert.False(diagnostics.ConditionNumberAvailable,
            "rank rejection happens before the condition number is computed");
        Assert.Equal(0d, diagnostics.ConditionNumber);
    }

    [Fact]
    public void RefinedAttempt_ExtremaRetentionAllocatesNoRetainedArray()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));

        HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(attempt.Fit.Value.SolverDiagnostics);
        Assert.Empty(carrier.SingularValues);
        Assert.True(double.IsFinite(carrier.MaximumSingularValue) && double.IsFinite(carrier.MinimumSingularValue),
            "extrema retention still publishes finite extrema");
        Assert.True(carrier.MinimumSingularValue <= carrier.MaximumSingularValue,
            "the extrema must be correctly ordered");
    }

    [Fact]
    public void RefinedAttempt_ExactWorkBoundaryAtRefinedWrapperCharge()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt atBoundary = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: AttemptWork));
        HarmonicFitAttempt belowBoundary = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: AttemptWork - 1));

        Assert.Equal(HarmonicFitOutcome.Succeeded, atBoundary.Outcome);
        Assert.True(atBoundary.Fit.IsSuccess, "the refined wrapper charge must be accepted at exact equality");
        Assert.Equal(HarmonicFitOutcome.Rejected, belowBoundary.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, belowBoundary.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.ResourceBudget, belowBoundary.FailureStage);
        Assert.Contains("work v3", belowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(belowBoundary.Diagnostics is null,
            "a wrapper-charge rejection must not publish partial diagnostics");
    }

    [Fact]
    public void RefinedAttempt_LegacyFitNoneStillUsesVersionTwoEstimates()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> atBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / SampleCount]),
            Context(maxIterations: LegacyWork));
        NumericResult<HarmonicFitResult> belowBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / SampleCount]),
            Context(maxIterations: LegacyWork - 1));

        Assert.True(atBoundary.IsSuccess, "the version-2 work estimate is unchanged by the refinement");
        Assert.False(belowBoundary.IsSuccess);
        Assert.Contains("work v2", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        SampledSeries wide = SeriesFactory.CreateUniformSeries(CreateTone(WideSampleCount, 1d / WideSampleCount, 1d, 0d, 0d));
        NumericResult<HarmonicFitResult> legacyMemory = _regressor.Fit(
            wide,
            new HarmonicFitOptions([]),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));
        Assert.True(legacyMemory.IsSuccess, "the version-2 memory reservation is unchanged by the refinement");
    }

    [Fact]
    public void RefinedAttempt_WrapperMemoryChargeStaysWithinTheNextMegabyte()
    {
        SampledSeries wide = SeriesFactory.CreateUniformSeries(CreateTone(WideSampleCount, 1d / WideSampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt rejected = _regressor.Attempt(
            wide,
            Options(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));
        HarmonicFitAttempt accepted = _regressor.Attempt(
            wide,
            Options(),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB + 1));

        Assert.Equal(HarmonicFitOutcome.Rejected, rejected.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, rejected.FailureCode);
        Assert.Contains("memory v3", rejected.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(rejected.Diagnostics is null, "the wrapper reservation is checked before numerical processing");
        Assert.Equal(HarmonicFitOutcome.Succeeded, accepted.Outcome);
        Assert.True(accepted.Fit.IsSuccess,
            "the refined 480-byte wrapper charge still fits inside the next whole-megabyte budget");
    }

    [Fact]
    public void RefinedAttempt_CancellationObservedAtPublicationOfRejectedAttemptSuppressesDiagnostics()
    {
        using CancellationTokenSource cancellation = new();
        int rankCheckpoints = 0;
        HarmonicRegressor regressor = new(phase =>
        {
            if (phase == "numerical-rank classification")
            {
                rankCheckpoints++;
            }

            if (rankCheckpoints == CloseFrequencyParameterCount)
            {
                cancellation.Cancel();
            }

            return TimeSpan.Zero;
        });
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);

        HarmonicFitAttempt attempt = regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { firstFrequency, secondFrequency },
                retention: HarmonicSingularValueRetention.FullArray),
            new NumericContext(
                budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(10)),
                cancellationToken: cancellation.Token));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.CancellationRequested, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.Cancellation, attempt.FailureStage);
        Assert.Contains("attempt publication", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "a publication checkpoint that cancels an ordinary rejection publishes no diagnostics");
    }

    [Fact]
    public void RefinedAttempt_ExactDeadlineEqualityAtPublicationOfRejectedAttemptSuppressesDiagnostics()
    {
        HarmonicRegressor regressor = new(phase => phase == "attempt publication" ? TimeSpan.FromTicks(1) : TimeSpan.Zero);
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);

        HarmonicFitAttempt attempt = regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { firstFrequency, secondFrequency },
                retention: HarmonicSingularValueRetention.Extrema),
            new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromTicks(1))));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.TimeBudget, attempt.FailureStage);
        Assert.Contains("attempt publication", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "exact deadline equality at the final checkpoint suppresses the rejected diagnostics");
    }

    [Fact]
    public void RefinedAttempt_PreexistingExecutionControlFailureIsNotOverwritten()
    {
        using CancellationTokenSource cancellation = new();
        HarmonicRegressor regressor = new(phase =>
        {
            if (phase == "SVD completion")
            {
                cancellation.Cancel();
            }

            return TimeSpan.Zero;
        });
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt attempt = regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            new NumericContext(
                budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(10)),
                cancellationToken: cancellation.Token));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.CancellationRequested, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.Cancellation, attempt.FailureStage);
        Assert.Contains("SVD singular-value validation", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("attempt publication", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "an underlying execution-control failure never carries diagnostic payload");
    }

    [Fact]
    public void RefinedAttempt_OrdinaryRejectionKeepsItsOwnCodeAndMessageThroughPublication()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { 7d / SampleCount, Math.BitIncrement(7d / SampleCount) },
                retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, attempt.Fit.ErrorCode);
        Assert.Equal(attempt.Fit.ErrorMessage, attempt.FailureMessage);
        Assert.Equal(HarmonicFitFailureStage.RankRejection, attempt.FailureStage);
        Assert.Equal(attempt.Fit.Warnings.Length, attempt.Warnings.Length);
    }

    [Fact]
    public void RefinedAttempt_LegacyFitNoneSkipsTheSolverDiagnosticsCheckpoint()
    {
        List<string> nonePhases = new();
        List<string> extremaPhases = new();
        HarmonicRegressor recorder = new(phase =>
        {
            nonePhases.Add(phase);
            return TimeSpan.Zero;
        });
        HarmonicRegressor extremaRecorder = new(phase =>
        {
            extremaPhases.Add(phase);
            return TimeSpan.Zero;
        });

        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        NumericContext context = Context(maxIterations: 100_000);
        _regressor.Fit(input, Options(frequencies: new double[] { 7d / SampleCount }), context);
        recorder.Fit(input, Options(frequencies: new double[] { 7d / SampleCount }), context);
        extremaRecorder.Fit(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.Extrema),
            context);

        Assert.DoesNotContain("solver diagnostics publication", nonePhases);
        Assert.Contains("solver diagnostics publication", extremaPhases);
        Assert.Equal(nonePhases.Count + 1, extremaPhases.Count);

        bool aligned = true;
        int noneIndex = 0;
        foreach (var phase in extremaPhases)
        {
            if (phase == "solver diagnostics publication")
            {
                continue;
            }

            if (noneIndex >= nonePhases.Count || nonePhases[noneIndex] != phase)
            {
                aligned = false;
                break;
            }

            noneIndex++;
        }

        Assert.True(aligned && noneIndex == nonePhases.Count,
            "retention adds only the solver-diagnostics checkpoint to the legacy checkpoint sequence");
    }

    [Fact]
    public void RefinedAttempt_NonFiniteObservationReportsInputValidationStage()
    {
        double[] values = CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d);
        values[3] = double.PositiveInfinity;
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.NonFiniteInput, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.InputValidation, attempt.FailureStage);
        Assert.True(attempt.Diagnostics is null, "input validation precedes any solver diagnostics");
    }

    [Fact]
    public void RefinedAttempt_MissingObservationReportsInputValidationStage()
    {
        double[] values = CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d);
        values[5] = double.NaN;
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.MissingObservation, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.InputValidation, attempt.FailureStage);
        Assert.True(attempt.Diagnostics is null, "a missing observation never publishes solver diagnostics");
    }

    [Fact]
    public void RefinedAttempt_InsufficientSamplesReportsInsufficientSamplesStage()
    {
        double[] values = CreateTone(2, 1d / 8d, 1d, 0d, 0d);
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 1d / 8d }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.InsufficientSamples, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.InsufficientSamples, attempt.FailureStage);
        Assert.True(attempt.Diagnostics is null, "the sample-count guard never publishes solver diagnostics");
    }

    [Fact]
    public void RefinedAttempt_DesignNormalizationGuardRejectsUnusableColumnNorms()
    {
        // The production DesignNormalization stage is defensive: every accepted
        // harmonic design column carries an entry of magnitude at least one, so
        // the guard is exercised through the extracted production predicate rather
        // than by injecting an artificial design into a completed regression.
        Assert.False(HarmonicFitPolicy.TryNormalizedDesignColumnNorm(0d, 1d, out _),
            "a zero scale yields a zero column norm that cannot divide the column");
        Assert.False(HarmonicFitPolicy.TryNormalizedDesignColumnNorm(double.PositiveInfinity, 0d, out _),
            "a non-finite column norm cannot divide the column");
        Assert.True(HarmonicFitPolicy.TryNormalizedDesignColumnNorm(1e-200d, 1e200d, out double columnNorm),
            "a rescaled column norm remains usable");
        Assert.True(columnNorm != 0d && double.IsFinite(columnNorm),
            "the reported norm is the usable value");
    }

    [Fact]
    public void RefinedAttempt_RankRejectionPublishesRankDiagnosticsAtItsStage()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { 7d / SampleCount, Math.BitIncrement(7d / SampleCount) },
                retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitFailureStage.RankRejection, attempt.FailureStage);
        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.NumericalRank < 5, "rank rejection reports a rank below the parameter count");
        Assert.True(diagnostics.RankTolerance > 0d && double.IsFinite(diagnostics.RankTolerance),
            "rank rejection publishes a finite positive rank tolerance");
        Assert.True(diagnostics.MaximumSingularValue >= diagnostics.MinimumSingularValue,
            "the published extrema are correctly ordered");
        Assert.Empty(diagnostics.SingularValues);
        Assert.False(diagnostics.ConditionNumberAvailable);
        Assert.Equal(0d, diagnostics.ConditionNumber);
    }

    [Fact]
    public void RefinedAttempt_ConditionRejectionMarksTheConditionNumberAvailable()
    {
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { firstFrequency, secondFrequency },
                retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 1_000_000));

        Assert.Equal(HarmonicFitFailureStage.ConditionRejection, attempt.FailureStage);
        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.ConditionNumberAvailable, "condition rejection marks the condition number available");
        Assert.True(double.IsFinite(diagnostics.ConditionNumber),
            "an available condition number is never infinity or NaN");
        Assert.Equal(5, diagnostics.NumericalRank);
        Assert.True(diagnostics.MinimumSingularValue > 0d, "a full-rank rejection retains a positive minimum extremum");
    }

    [Fact]
    public void RefinedAttempt_ReconstructionUnderflowReportsReconstructionStage()
    {
        double[] values = new double[SampleCount];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = 5e-324 * (index + 1);
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(includeLinearTrend: true, retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.Reconstruction, attempt.FailureStage);
        Assert.Contains("reconstructed value at sample", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.ConditionNumberAvailable,
            "coefficient and reconstruction failures happen after the condition number is computed");
        Assert.True(double.IsFinite(diagnostics.ConditionNumber),
            "an available condition number is never infinity or NaN");
    }

    [Fact]
    public void RefinedAttempt_CoefficientRecoveryUnderflowReportsCoefficientRecoveryStage()
    {
        double[] values = new double[SampleCount];
        values[0] = 5e-324;
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.NumericalFailure, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.CoefficientRecovery, attempt.FailureStage);
        Assert.Contains("parameter 0", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.ConditionNumberAvailable,
            "coefficient recovery happens after the condition number is computed");
        Assert.True(double.IsFinite(diagnostics.ConditionNumber),
            "an available condition number is never infinity or NaN");
    }

    [Fact]
    public void RefinedAttempt_DiagnosticAvailabilityFollowsTheFailureStage()
    {
        SampledSeries tone = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt rankRejected = _regressor.Attempt(
            tone,
            Options(
                frequencies: new double[] { 7d / SampleCount, Math.BitIncrement(7d / SampleCount) },
                retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));
        HarmonicFitAttempt missing = _regressor.Attempt(
            SeriesFactory.CreateUniformSeries(WithNaNAt(tone, 4)),
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        HarmonicFitFailureDiagnostics rankDiagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(rankRejected.Diagnostics);
        Assert.True(missing.Diagnostics is null, "input validation publishes no diagnostics");
        Assert.False(rankDiagnostics.ConditionNumberAvailable);
        Assert.Equal(5, rankDiagnostics.SingularValues.Length);
    }

    private static HarmonicFitOptions Options(
        double[]? frequencies = null,
        bool includeLinearTrend = false,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject,
        HarmonicSingularValueRetention retention = HarmonicSingularValueRetention.None)
    {
        return new(frequencies ?? new double[0], includeLinearTrend, illConditioningPolicy, retention);
    }

    private static NumericContext Context(int maxIterations = 100000, int maxMemoryMegabytes = 16)
    {
        return new(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static double[] CreateTone(int sampleCount, double frequency, double amplitude, double phase, double offset)
    {
        double[] values = new double[sampleCount];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = offset + (amplitude * Math.Cos(2d * Math.PI * frequency * index + phase));
        }

        return values;
    }

    private static double[] WithNaNAt(SampledSeries input, int index)
    {
        double[] values = new double[input.Count];
        for (var position = 0; position < values.Length; position++)
        {
            values[position] = position == index ? double.NaN : input[position];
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
