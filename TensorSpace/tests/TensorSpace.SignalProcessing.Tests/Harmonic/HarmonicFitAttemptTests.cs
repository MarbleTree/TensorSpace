using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicFitAttemptTests
{
    private readonly HarmonicRegressor _regressor = new();

    // Version-2 work estimate for the N = 64, p = 3 fixture used throughout this suite.
    private const int SampleCount = 64;
    private const int ParameterCount = 3;
    private const int LegacyWork = 2540;

    // Version-3 charges: Extrema adds 8 work units and one 96-byte object allowance;
    // FullArray adds p + 10 work units and 8p + 224 bytes (the ImmutableArray builder
    // that produces the retained buffer, the retained buffer with its 32-byte header
    // allowance and the diagnostics carrier); the Attempt wrapper adds 19 fixed work
    // units plus 2 per sample (the two per-sample stage updates) and five 96-byte
    // object allowances, covering the HarmonicFitTrace, the HarmonicFitAttempt record,
    // the replacement attempt and numeric result built after an interrupted publication
    // and the execution-control result (T2.6-NUMERICAL-SPEC.md section 4.1).
    private const int ExtremaWork = 2548;
    private const int FullArrayWork = 2553;
    private const int AttemptWork = 2687;

    // Intercept-only fixture used for the memory-boundary tests: p = 1, so the
    // version-2 byte count is 72N + 1232.
    private const int WideSampleCount = 116_490;
    private const int WideMiB = 8;

    [Fact]
    public void Attempt_ExtendedWorkEstimateChargesRetentionAndWrapper()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> legacyAtBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / SampleCount]),
            Context(maxIterations: LegacyWork));
        NumericResult<HarmonicFitResult> legacyBelowBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / SampleCount]),
            Context(maxIterations: LegacyWork - 1));

        Assert.True(legacyAtBoundary.IsSuccess, "the version-2 estimate must be accepted at exact equality");
        AssertFailure(legacyBelowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("work v2", legacyBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<HarmonicFitResult> extremaAtBoundary = _regressor.Fit(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: ExtremaWork));
        NumericResult<HarmonicFitResult> extremaBelowBoundary = _regressor.Fit(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: ExtremaWork - 1));

        Assert.True(extremaAtBoundary.IsSuccess, "extrema retention charges exactly eight additional work units");
        AssertFailure(extremaBelowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("work v3", extremaBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        NumericResult<HarmonicFitResult> fullArrayAtBoundary = _regressor.Fit(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: FullArrayWork));
        NumericResult<HarmonicFitResult> fullArrayBelowBoundary = _regressor.Fit(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: FullArrayWork - 1));

        Assert.True(fullArrayAtBoundary.IsSuccess, "full-array retention charges p + 10 additional work units");
        AssertFailure(fullArrayBelowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("work v3", fullArrayBelowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        HarmonicFitAttempt attemptAtBoundary = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: AttemptWork));
        HarmonicFitAttempt attemptBelowBoundary = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }),
            Context(maxIterations: AttemptWork - 1));

        Assert.Equal(HarmonicFitOutcome.Succeeded, attemptAtBoundary.Outcome);
        Assert.True(attemptAtBoundary.Fit.IsSuccess, "the wrapper must succeed at exact budget equality");
        Assert.Equal(HarmonicFitOutcome.Rejected, attemptBelowBoundary.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, attemptBelowBoundary.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.ResourceBudget, attemptBelowBoundary.FailureStage);
        Assert.Contains("work v3", attemptBelowBoundary.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attemptBelowBoundary.Diagnostics is null,
            "a resource-budget rejection must not publish partial diagnostics");
    }

    [Fact]
    public void Attempt_MemoryEstimateChargesRetentionAndWrapperAtMiBBoundary()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(WideSampleCount, 1d / WideSampleCount, 1d, 0d, 0d));

        NumericResult<HarmonicFitResult> legacy = _regressor.Fit(
            input,
            new HarmonicFitOptions([]),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));
        NumericResult<HarmonicFitResult> extrema = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));
        NumericResult<HarmonicFitResult> fullArray = _regressor.Fit(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));
        HarmonicFitAttempt wrapped = _regressor.Attempt(
            input,
            Options(retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 3_000_000, maxMemoryMegabytes: WideMiB));

        Assert.True(legacy.IsSuccess, "the version-2 reservation is 96 bytes below the 8 MiB boundary");
        Assert.True(extrema.IsSuccess, "exact equality against the memory budget is accepted");
        AssertFailure(fullArray, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("memory v3", fullArray.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HarmonicFitOutcome.Rejected, wrapped.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, wrapped.FailureCode);
        Assert.Contains("memory v3", wrapped.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(wrapped.Diagnostics is null,
            "the wrapper reservation must be checked before any numerical processing");
    }

    [Fact]
    public void Attempt_BudgetAdmitsLegacyFitButRejectsAttempt()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        NumericContext context = Context(maxIterations: LegacyWork);

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(input, Options(frequencies: new double[] { 7d / SampleCount }), context);
        HarmonicFitAttempt attempt = _regressor.Attempt(input, Options(frequencies: new double[] { 7d / SampleCount }), context);

        Assert.True(fit.IsSuccess, "the version-2 estimate fits within a budget that the wrapper cannot");
        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.False(attempt.Fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.ResourceBudget, attempt.FailureStage);
        Assert.True(attempt.Diagnostics is null,
            "the wrapper charge must not manufacture diagnostics for an execution-control rejection");
    }

    [Theory]
    [InlineData(HarmonicSingularValueRetention.None)]
    [InlineData(HarmonicSingularValueRetention.Extrema)]
    [InlineData(HarmonicSingularValueRetention.FullArray)]
    public void Attempt_InitialCancellationPublishesNoDiagnostics(HarmonicSingularValueRetention retention)
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(retention: retention),
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.False(attempt.Fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.CancellationRequested, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.Cancellation, attempt.FailureStage);
        Assert.Contains("fit preflight", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "cancellation before any factorization must not publish diagnostics");
    }

    [Theory]
    [InlineData("design-column normalization")]
    [InlineData("SVD singular-value validation")]
    [InlineData("numerical-rank classification")]
    public void Attempt_CancellationDuringNumericalProcessingPublishesNoDiagnostics(string cancellationPhase)
    {
        using CancellationTokenSource cancellation = new();
        HarmonicRegressor regressor = new(phase =>
        {
            if (phase == cancellationPhase)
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
        Assert.Contains(cancellationPhase, attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "cancellation during numerical processing must not publish partial diagnostics");
    }

    [Theory]
    [InlineData("QR factorization completion")]
    [InlineData("solver diagnostics publication")]
    public void Attempt_DeadlineDuringNumericalProcessingPublishesNoDiagnostics(string expiredPhase)
    {
        HarmonicRegressor regressor = new(phase => phase == expiredPhase ? TimeSpan.FromTicks(2) : TimeSpan.Zero);
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt attempt = regressor.Attempt(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromTicks(1))));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.TimeBudget, attempt.FailureStage);
        Assert.Contains(expiredPhase, attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(attempt.Diagnostics is null,
            "a deadline failure must not publish partial diagnostics");
    }

    [Fact]
    public void Attempt_DeadlineAtFinalPublicationSuppressesSuccessfulAttempt()
    {
        HarmonicRegressor regressor = new(phase => phase == "attempt publication" ? TimeSpan.FromTicks(2) : TimeSpan.Zero);
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitAttempt attempt = regressor.Attempt(
            input,
            Options(retention: HarmonicSingularValueRetention.FullArray),
            new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromTicks(1))));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.TimeBudgetExceeded, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.TimeBudget, attempt.FailureStage);
        Assert.Contains("attempt publication", attempt.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(attempt.Fit.IsSuccess,
            "the completed fit must not be published once the final checkpoint fails");
        Assert.True(attempt.Diagnostics is null,
            "the final-publication deadline must not publish the completed diagnostics");
    }

    [Fact]
    public void Attempt_RejectedAttemptNeverManufacturesFitResult()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { 7d / SampleCount, Math.BitIncrement(7d / SampleCount) },
                retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.False(attempt.Fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.RankRejection, attempt.FailureStage);
        Assert.Throws<InvalidOperationException>(() => attempt.Fit.Value);
        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.NumericalRank < 5,
            "a rank-deficient rejection must report a rank below the parameter count");
        Assert.True(diagnostics.ConditionNumberAvailable is false,
            "rank rejection happens before the condition number is computed");
        Assert.Equal(0d, diagnostics.ConditionNumber);
    }

    [Theory]
    [InlineData(IllConditioningPolicy.Reject)]
    [InlineData(IllConditioningPolicy.AllowWithWarning)]
    public void Attempt_ConditionRejectionPublishesFiniteConditionNumber(IllConditioningPolicy policy)
    {
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(
                frequencies: new double[] { firstFrequency, secondFrequency },
                illConditioningPolicy: policy,
                retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 1_000_000, maxMemoryMegabytes: 16));

        if (policy == IllConditioningPolicy.Reject)
        {
            HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
            Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
            Assert.Equal(HarmonicFitFailureStage.ConditionRejection, attempt.FailureStage);
            Assert.True(diagnostics.ConditionNumberAvailable,
                "condition rejection must mark the condition number available");
            Assert.True(double.IsFinite(diagnostics.ConditionNumber),
                "an available condition number must always be finite");
            Assert.True(diagnostics.ConditionNumber > 67_108_864d,
                "the published condition number must exceed the ill-conditioning threshold");
            Assert.Equal(diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue, diagnostics.ConditionNumber);
            return;
        }

        HarmonicFitResult fit = Assert.IsType<HarmonicFitResult>(attempt.Fit.Value);
        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.Null(attempt.Diagnostics);
        Assert.Null(attempt.FailureStage);
        Assert.True(double.IsFinite(fit.Diagnostics.ConditionNumber),
            "an allowed ill-conditioned fit still publishes a finite condition number");
        Assert.True(fit.Diagnostics.ConditionNumber > 67_108_864d,
            "the published condition number must exceed the ill-conditioning threshold");
        HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(fit.SolverDiagnostics);
        Assert.Equal(HarmonicSingularValueRetention.Extrema, carrier.Retention);
        Assert.True(double.IsFinite(carrier.MaximumSingularValue) && double.IsFinite(carrier.MinimumSingularValue),
            "the extrema carrier still publishes finite extrema for an allowed ill-conditioned fit");
        Assert.Contains(attempt.Warnings, warning => warning.Code == HarmonicFitErrorCodes.IllConditioned);
    }

    [Theory]
    [InlineData(HarmonicSingularValueRetention.None)]
    [InlineData(HarmonicSingularValueRetention.Extrema)]
    [InlineData(HarmonicSingularValueRetention.FullArray)]
    public void Attempt_SucceededAttemptCarriesNoFailureStageOrDiagnostics(HarmonicSingularValueRetention retention)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        HarmonicFitAttempt attempt = _regressor.Attempt(
            input,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: retention),
            Context(maxIterations: 100_000));

        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.True(attempt.Fit.IsSuccess);
        Assert.True(attempt.FailureStage is null, "a succeeded attempt carries no failure stage");
        Assert.True(attempt.FailureCode is null, "a succeeded attempt carries no failure code");
        Assert.True(attempt.FailureMessage is null, "a succeeded attempt carries no failure message");
        Assert.True(attempt.Diagnostics is null, "a succeeded attempt carries no failure diagnostics");
        Assert.Empty(attempt.Warnings);

        HarmonicFitResult fit = attempt.Fit.Value;
        if (retention == HarmonicSingularValueRetention.None)
        {
            Assert.True(fit.SolverDiagnostics is null,
                "retention None must not construct the extended diagnostics carrier");
        }
        else
        {
            HarmonicSolverDiagnostics carrier = Assert.IsType<HarmonicSolverDiagnostics>(fit.SolverDiagnostics);
            Assert.Equal(retention, carrier.Retention);
            Assert.Equal(HarmonicDesignConvention.ColumnNormalized, carrier.DesignConvention);
            Assert.Equal(SampleCount, carrier.SampleCount);
            Assert.Equal(3, carrier.ParameterCount);
            Assert.Equal(3, fit.Diagnostics.NumericalRank);
            Assert.True(double.IsFinite(carrier.MaximumSingularValue) && double.IsFinite(carrier.MinimumSingularValue),
                "extrema must be finite for a successful fit");
            if (retention == HarmonicSingularValueRetention.FullArray)
            {
                Assert.Equal(3, carrier.SingularValues.Length);
            }
            else
            {
                Assert.Empty(carrier.SingularValues);
            }
        }
    }

    [Fact]
    public void Attempt_ConcurrentOperationsKeepIndependentTraces()
    {
        SampledSeries first = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));
        SampledSeries second = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 3d / SampleCount, 2.5, 0.4, 1.25));

        HarmonicFitAttempt firstAttempt = _regressor.Attempt(
            first,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));
        HarmonicFitAttempt secondAttempt = _regressor.Attempt(
            second,
            Options(frequencies: new double[] { 3d / SampleCount }, retention: HarmonicSingularValueRetention.Extrema),
            Context(maxIterations: 100_000));
        HarmonicFitAttempt repeatedAttempt = _regressor.Attempt(
            first,
            Options(frequencies: new double[] { 7d / SampleCount }, retention: HarmonicSingularValueRetention.FullArray),
            Context(maxIterations: 100_000));

        HarmonicSolverDiagnostics firstCarrier = Assert.IsType<HarmonicSolverDiagnostics>(firstAttempt.Fit.Value.SolverDiagnostics);
        HarmonicSolverDiagnostics secondCarrier = Assert.IsType<HarmonicSolverDiagnostics>(secondAttempt.Fit.Value.SolverDiagnostics);
        HarmonicSolverDiagnostics repeatedCarrier = Assert.IsType<HarmonicSolverDiagnostics>(repeatedAttempt.Fit.Value.SolverDiagnostics);

        Assert.Equal(3, firstCarrier.SingularValues.Length);
        Assert.Empty(secondCarrier.SingularValues);
        Assert.Equal(3, repeatedCarrier.SingularValues.Length);
        Assert.True(firstCarrier != secondCarrier,
            "each operation must own a distinct carrier");
        Assert.True(firstCarrier.SingularValues != repeatedCarrier.SingularValues,
            "each operation must own a distinct retained array");
        for (var index = 0; index < firstCarrier.SingularValues.Length; index++)
        {
            Assert.Equal(firstCarrier.SingularValues[index], repeatedCarrier.SingularValues[index]);
        }

        Assert.Equal(firstCarrier.MaximumSingularValue, repeatedCarrier.MaximumSingularValue);
        Assert.Equal(firstCarrier.MinimumSingularValue, repeatedCarrier.MinimumSingularValue);
    }

    [Fact]
    public void Attempt_LegacyConstructorAndDefaultBehaviourRemainAvailable()
    {
        HarmonicRegressor regressor = new();
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 1d, 0d, 0d));

        HarmonicFitOptions threeParameter = new HarmonicFitOptions(
            new double[] { 7d / SampleCount },
            includeLinearTrend: true,
            illConditioningPolicy: IllConditioningPolicy.AllowWithWarning);
        Assert.Equal(HarmonicSingularValueRetention.None, threeParameter.SingularValueRetention);

        NumericResult<HarmonicFitResult> fit = regressor.Fit(input, threeParameter, Context(maxIterations: 100_000));
        Assert.True(fit.IsSuccess);
        Assert.True(fit.Value.SolverDiagnostics is null,
            "the three-parameter constructor keeps retention None and the version-2 estimates");

        HarmonicFitAttempt attempt = regressor.Attempt(input, threeParameter, Context(maxIterations: 100_000));
        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(fit.Value.Diagnostics.NumericalRank, attempt.Fit.Value.Diagnostics.NumericalRank);
        Assert.Equal(fit.Value.Diagnostics.RankTolerance, attempt.Fit.Value.Diagnostics.RankTolerance);
        Assert.Equal(fit.Value.Diagnostics.ConditionNumber, attempt.Fit.Value.Diagnostics.ConditionNumber);
        Assert.Equal(fit.Warnings.Length, attempt.Warnings.Length);
    }

    [Fact]
    public void Attempt_FitAndAttemptPublishTheSamePortableSnapshot()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(SampleCount, 7d / SampleCount, 2.5, 0.4, 1.25));
        HarmonicFitOptions options = Options(frequencies: new double[] { 7d / SampleCount });

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(input, options, Context(maxIterations: 100_000));
        HarmonicFitAttempt attempt = _regressor.Attempt(input, options, Context(maxIterations: 100_000));

        Assert.True(fit.IsSuccess);
        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        HarmonicModelSnapshot fitSnapshot = fit.Value.ToModelSnapshot();
        HarmonicModelSnapshot attemptSnapshot = attempt.Fit.Value.ToModelSnapshot();

        Assert.Equal(fitSnapshot.Descriptor.ModelTypeId, attemptSnapshot.Descriptor.ModelTypeId);
        Assert.Equal(fitSnapshot.Parameters.TrainingSampleCount, attemptSnapshot.Parameters.TrainingSampleCount);
        Assert.Equal(fitSnapshot.Parameters.CenterSampleIndex, attemptSnapshot.Parameters.CenterSampleIndex);
        Assert.Equal(fitSnapshot.Parameters.InterceptAtCenter, attemptSnapshot.Parameters.InterceptAtCenter);
        Assert.Equal(fitSnapshot.Parameters.Harmonics.Length, attemptSnapshot.Parameters.Harmonics.Length);
        for (var index = 0; index < fitSnapshot.Parameters.Harmonics.Length; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(fitSnapshot.Parameters.Harmonics[index].CosineCoefficient),
                BitConverter.DoubleToInt64Bits(attemptSnapshot.Parameters.Harmonics[index].CosineCoefficient));
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(fitSnapshot.Parameters.Harmonics[index].SineCoefficient),
                BitConverter.DoubleToInt64Bits(attemptSnapshot.Parameters.Harmonics[index].SineCoefficient));
        }

        HarmonicFitProvenance fitProvenance = Assert.IsType<HarmonicFitProvenance>(fitSnapshot.FitProvenance);
        HarmonicFitProvenance attemptProvenance = Assert.IsType<HarmonicFitProvenance>(attemptSnapshot.FitProvenance);
        Assert.Equal(fitProvenance.NumericalRank, attemptProvenance.NumericalRank);
        Assert.Equal(fitProvenance.RankTolerance, attemptProvenance.RankTolerance);
        Assert.Equal(fitProvenance.ConditionNumber, attemptProvenance.ConditionNumber);
        Assert.Equal(fitProvenance.SolverVersion, attemptProvenance.SolverVersion);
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

    private static void AssertFailure(NumericResult<HarmonicFitResult> result, string expectedCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.ErrorCode);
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
