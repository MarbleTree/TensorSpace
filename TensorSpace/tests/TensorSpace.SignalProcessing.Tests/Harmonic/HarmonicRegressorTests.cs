using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicRegressorTests
{
    private readonly HarmonicRegressor _regressor = new();

    [Fact]
    public void Fit_RecoversSingleCosineWithCenterReferencedPhase()
    {
        const int sampleCount = 128;
        const int bin = 8;
        const double amplitude = 3;
        const double phase = 0.37;
        const double intercept = 1.25;
        double[] values = CreateTone(sampleCount, bin / (double)sampleCount, amplitude, phase, intercept);

        HarmonicFitResult result = Fit(values, [bin / (double)sampleCount]).Value;
        FittedHarmonicComponent component = Assert.Single(result.Components);

        Assert.Equal(intercept, result.InterceptAtCenter, precision: 12);
        Assert.Equal(0, component.CosineCoefficient - (amplitude * Math.Cos(phase)), precision: 11);
        Assert.Equal(0, component.SineCoefficient + (amplitude * Math.Sin(phase)), precision: 11);
        Assert.Equal(amplitude, component.Amplitude, precision: 12);
        Assert.Equal(phase, component.PhaseRadians!.Value, precision: 12);
        Assert.Null(result.LinearTrendSlopePerSample);
        Assert.Equal(sampleCount, result.Diagnostics.SampleCount);
        Assert.Equal((sampleCount - 1) / 2d, result.Diagnostics.CenterSampleIndex);
        Assert.Equal(3, result.Diagnostics.ParameterCount);
        Assert.Equal(3, result.Diagnostics.NumericalRank);
        Assert.True(result.Diagnostics.RankTolerance > 0);
        Assert.True(result.Diagnostics.ConditionNumber < 1 / Math.Sqrt(2.2204460492503131e-16));
        Assert.Equal(IllConditioningPolicy.Reject, result.Diagnostics.IllConditioningPolicy);
        Assert.Equal("Math.NET Numerics Householder QR and singular-value-only SVD", result.Diagnostics.SolverName);
        Assert.Equal("5.0.0", result.Diagnostics.SolverVersion);
        Assert.Equal(sampleCount, result.ReconstructedSeries.Count);
        Assert.Equal(sampleCount, result.ResidualSeries.Count);
        Assert.Equal(sampleCount - result.Diagnostics.ParameterCount, result.ResidualDegreesOfFreedom);
        Assert.True(result.ResidualRootMeanSquare < 1e-13);
        for (int i = 0; i < sampleCount; i++)
        {
            Assert.Equal(values[i], result.ReconstructedSeries[i], precision: 11);
            Assert.Equal(values[i] - result.ReconstructedSeries[i], result.ResidualSeries[i]);
        }
    }

    [Fact]
    public void Fit_SupportsInterceptOnlyIncludingSingleObservation()
    {
        HarmonicFitResult result = Fit([4.75], []).Value;

        Assert.Equal(4.75, result.InterceptAtCenter, precision: 14);
        Assert.Empty(result.Components);
        Assert.Null(result.LinearTrendSlopePerSample);
        Assert.Equal(1, result.Diagnostics.ParameterCount);
    }

    [Fact]
    public void Fit_CompensatedInterceptMeanMatchesOrdinaryLeastSquaresExpectation()
    {
        double[] values = [0.25, 1.5, 2.75, -0.5, 4.125, 3.25];
        double expectedMean = values.Average();

        HarmonicFitResult result = Fit(values, []).Value;

        Assert.Equal(expectedMean, result.InterceptAtCenter, precision: 14);
        Assert.All(result.ReconstructedSeries.Values, reconstructed => Assert.Equal(expectedMean, reconstructed, precision: 14));
    }

    [Fact]
    public void Fit_RecoversInterceptAndCenteredLinearTrend()
    {
        const int sampleCount = 65;
        const double intercept = -2.5;
        const double slope = 0.125;
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => intercept + (slope * (index - center)))
            .ToArray();

        HarmonicFitResult result = Fit(values, [], includeLinearTrend: true).Value;

        Assert.Equal(intercept, result.InterceptAtCenter, precision: 13);
        Assert.Equal(slope, result.LinearTrendSlopePerSample!.Value, precision: 13);
    }

    [Fact]
    public void Fit_PreservesCallerFrequencyOrderForMultipleComponents()
    {
        const int sampleCount = 128;
        double[] values = CreateTone(sampleCount, 5d / sampleCount, 0.75, -0.21, 0.4)
            .Zip(CreateTone(sampleCount, 31d / sampleCount, 2.25, 0.62, 0), static (first, second) => first + second)
            .ToArray();
        double[] frequencies = [31d / sampleCount, 5d / sampleCount];

        HarmonicFitResult result = Fit(values, frequencies).Value;

        Assert.Equal(frequencies, result.Components.Select(static component => component.FrequencyCyclesPerSample));
        Assert.Equal(2.25, result.Components[0].Amplitude, precision: 11);
        Assert.Equal(0.75, result.Components[1].Amplitude, precision: 11);
        Assert.Equal(0.62, result.Components[0].PhaseRadians!.Value, precision: 11);
        Assert.Equal(-0.21, result.Components[1].PhaseRadians!.Value, precision: 11);
    }

    [Theory]
    [InlineData(127)]
    [InlineData(128)]
    public void Fit_UsesCenteredPhaseForOddAndEvenSampleCounts(int sampleCount)
    {
        const int bin = 7;
        const double phase = -0.43;
        HarmonicFitResult result = Fit(
            CreateTone(sampleCount, bin / (double)sampleCount, 1.7, phase, -0.25),
            [bin / (double)sampleCount]).Value;

        Assert.Equal((sampleCount - 1) / 2d, result.Diagnostics.CenterSampleIndex);
        Assert.Equal(phase, Assert.Single(result.Components).PhaseRadians!.Value, precision: 11);
    }

    [Fact]
    public void Fit_ReportsIntervalAndUnitWithoutChangingFrequencyUnits()
    {
        const int sampleCount = 64;
        double frequency = 9d / sampleCount;
        SampledSeries input = SeriesFactory.CreateUniformSeries(
            CreateTone(sampleCount, frequency, 2, 0.18, 0),
            sampleInterval: 0.125,
            sampleIntervalUnit: "seconds");

        HarmonicFitResult result = _regressor.Fit(input, new HarmonicFitOptions([frequency]), new NumericContext()).Value;

        Assert.Equal(0.125, result.Diagnostics.SampleInterval);
        Assert.Equal("seconds", result.Diagnostics.SampleIntervalUnit);
        Assert.Equal("cycles per sample", result.Diagnostics.FrequencyUnit);
        Assert.Equal(frequency, Assert.Single(result.Components).FrequencyCyclesPerSample);
        Assert.Same(input.Axis, result.ReconstructedSeries.Axis);
        Assert.Same(input.Axis, result.ResidualSeries.Axis);
        Assert.Equal(input.ValueUnit, result.ReconstructedSeries.ValueUnit);
        Assert.Equal(input.ValueUnit, result.ResidualSeries.ValueUnit);
    }

    [Fact]
    public void Fit_HandlesFrequenciesNearDcAndNyquist()
    {
        const int sampleCount = 512;
        double nearDc = 1d / sampleCount;
        double nearNyquist = 255d / sampleCount;
        double[] first = CreateTone(sampleCount, nearDc, 1.5, 0.2, 0.3);
        double[] second = CreateTone(sampleCount, nearNyquist, 0.6, -0.4, 0);
        double[] values = first.Zip(second, static (a, b) => a + b).ToArray();

        HarmonicFitResult result = Fit(values, [nearDc, nearNyquist]).Value;

        Assert.Equal(1.5, result.Components[0].Amplitude, precision: 9);
        Assert.Equal(0.2, result.Components[0].PhaseRadians!.Value, precision: 9);
        Assert.Equal(0.6, result.Components[1].Amplitude, precision: 9);
        Assert.Equal(-0.4, result.Components[1].PhaseRadians!.Value, precision: 9);
        Assert.All(result.Components, component =>
        {
            Assert.True(double.IsFinite(component.Amplitude));
            Assert.True(double.IsFinite(component.PhaseRadians!.Value));
        });
    }

    [Fact]
    public void Fit_EvaluatesPhaseAtLargeSampleIndicesDeterministically()
    {
        const int sampleCount = 131_072;
        const int bin = 32_649;
        const double expectedPhase = 0.71;
        double frequency = bin / (double)sampleCount;
        double[] values = CreateTone(sampleCount, frequency, 1.3, expectedPhase, 0.2);
        NumericContext context = new(
            budget: new NumericBudget(maxIterations: 5_000_000, maxMemoryMegabytes: 64, maxWallClockTime: TimeSpan.FromMinutes(2)));

        NumericResult<HarmonicFitResult> first = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values), new HarmonicFitOptions([frequency]), context);
        NumericResult<HarmonicFitResult> second = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values), new HarmonicFitOptions([frequency]), context);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(expectedPhase, first.Value.Components[0].PhaseRadians!.Value, precision: 8);
        Assert.Equal(first.Value.Components[0], second.Value.Components[0]);
    }

    [Fact]
    public void Fit_ReturnsUndefinedPhaseWarningForAbsentComponent()
    {
        const int sampleCount = 64;
        double[] values = Enumerable.Repeat(2.5, sampleCount).ToArray();

        NumericResult<HarmonicFitResult> result = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values),
            new HarmonicFitOptions([7d / sampleCount]),
            new NumericContext());

        Assert.True(result.IsSuccess);
        FittedHarmonicComponent component = Assert.Single(result.Value.Components);
        Assert.True(component.Amplitude <= 1e-10);
        Assert.Null(component.PhaseRadians);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.PhaseUndefinedWarning);
        Assert.True(result.Value.ResidualRootMeanSquare < 1e-14);
        Assert.Equal(sampleCount - result.Value.Diagnostics.ParameterCount, result.Value.ResidualDegreesOfFreedom);
        Assert.All(result.Value.ReconstructedSeries.Values, value => Assert.Equal(2.5, value, precision: 14));
        Assert.All(result.Value.ResidualSeries.Values, value => Assert.Equal(0, value, precision: 14));
    }

    [Fact]
    public void Fit_RejectsInvalidAndDuplicateFrequencies()
    {
        double[] invalidFrequencies = [double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.1, 0, 0.5, 0.6];
        foreach (double frequency in invalidFrequencies)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicFitOptions([frequency]));
        }

        Assert.Throws<ArgumentException>(() => new HarmonicFitOptions([0.1, 0.1]));
        Assert.Throws<ArgumentNullException>(() => new HarmonicFitOptions(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicFitOptions([0.1], illConditioningPolicy: (IllConditioningPolicy)999));
    }

    [Fact]
    public void Fit_RejectsInsufficientObservationsBeforeSolving()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3, 4]);
        HarmonicFitOptions options = new([0.1, 0.2]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, options, new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.InsufficientSamples);
    }

    [Fact]
    public void Fit_DistinguishesMissingFromInfiniteObservations()
    {
        foreach ((double value, string errorCode) in new[]
        {
            (double.NaN, HarmonicFitErrorCodes.MissingObservation),
            (double.PositiveInfinity, HarmonicFitErrorCodes.NonFiniteInput),
            (double.NegativeInfinity, HarmonicFitErrorCodes.NonFiniteInput),
        })
        {
            SampledSeries input = SeriesFactory.CreateUniformSeries([1, value, 3]);
            NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());
            AssertFailure(result, errorCode);
        }
    }

    [Fact]
    public void Fit_RejectsTimestampedAxis()
    {
        SampledSeries input = SeriesFactory.CreateTimestampedSeries([1, 2, 3]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.InvalidAxisKind);
    }

    [Fact]
    public void Fit_PreservesInputAndOptionImmutability()
    {
        double[] sourceValues = CreateTone(64, 7d / 64, 1.5, 0.2, 0.1);
        double[] originalValues = (double[])sourceValues.Clone();
        SampledSeries input = SeriesFactory.CreateUniformSeries(sourceValues);
        double[] sourceFrequencies = [7d / 64];
        HarmonicFitOptions options = new(sourceFrequencies);
        sourceValues[0] = 100;
        sourceFrequencies[0] = 0.2;

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, options, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(originalValues, input.Values);
        Assert.Equal(7d / 64, options.FrequenciesCyclesPerSample[0]);
        Assert.Equal(7d / 64, result.Value.Options.FrequenciesCyclesPerSample[0]);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)options.FrequenciesCyclesPerSample)[0] = 0.2);
        Assert.Throws<NotSupportedException>(() => ((IList<FittedHarmonicComponent>)result.Value.Components)[0] = default);
    }

    [Fact]
    public void Fit_EnforcesIterationBudgetAtExactBoundary()
    {
        const int sampleCount = 64;
        const int parameterCount = 3;
        const long estimatedWork = (2L * sampleCount * parameterCount)
            + (2L * sampleCount * parameterCount * parameterCount)
            + (4L * parameterCount * parameterCount * parameterCount)
            + (14L * sampleCount);
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, 7d / sampleCount, 1, 0, 0));
        HarmonicFitOptions options = new([7d / sampleCount]);

        NumericResult<HarmonicFitResult> atBoundary = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(checked((int)estimatedWork), 1, TimeSpan.FromSeconds(10))));
        NumericResult<HarmonicFitResult> belowBoundary = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(checked((int)(estimatedWork - 1)), 1, TimeSpan.FromSeconds(10))));

        Assert.True(atBoundary.IsSuccess);
        AssertFailure(belowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("work v2", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_EnforcesMemoryBudgetAtExactMiBBoundary()
    {
        const int sampleCount = 50_000;
        const int parameterCount = 3;
        const long bytesPerMiB = 1024L * 1024;
        long estimatedDoubles = (3L * sampleCount * parameterCount)
            + (8L * parameterCount * parameterCount)
            + (6L * sampleCount)
            + (18L * parameterCount)
            + 128;
        long estimatedBytes = estimatedDoubles * sizeof(double);
        int requiredMiB = (int)((estimatedBytes + bytesPerMiB - 1) / bytesPerMiB);
        const long estimatedWork = (2L * sampleCount * parameterCount)
            + (2L * sampleCount * parameterCount * parameterCount)
            + (4L * parameterCount * parameterCount * parameterCount)
            + (14L * sampleCount);
        double[] values = CreateTone(sampleCount, 7d / sampleCount, 1.2, 0.13, 0.2);
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        NumericContext exactBudgetContext = new(
            budget: new NumericBudget((int)estimatedWork, requiredMiB, TimeSpan.FromMinutes(2)));

        NumericResult<HarmonicFitResult> atBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / sampleCount]),
            exactBudgetContext);
        NumericResult<HarmonicFitResult> belowBoundary = _regressor.Fit(
            input,
            new HarmonicFitOptions([7d / sampleCount]),
            new NumericContext(budget: new NumericBudget((int)estimatedWork, requiredMiB - 1, null)));

        Assert.True(atBoundary.IsSuccess, atBoundary.IsSuccess ? string.Empty : $"{atBoundary.ErrorCode}: {atBoundary.ErrorMessage}");
        Assert.Equal(1.2, Assert.Single(atBoundary.Value.Components).Amplitude, precision: 10);
        AssertFailure(belowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("memory v2", belowBoundary.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_RejectsMemoryBudgetBeforeAllocatingFitWorkspace()
    {
        const int sampleCount = 50_000;
        SampledSeries input = SeriesFactory.CreateUniformSeries(Enumerable.Repeat(1d, sampleCount).ToArray());
        HarmonicFitOptions options = new([]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(1_000_000, 1, TimeSpan.FromSeconds(10))));

        AssertFailure(result, HarmonicFitErrorCodes.ResourceBudgetExceeded);
        Assert.Contains("memory", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_ReportsPreCancellationAndTimeBudgetFailures()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(64, 7d / 64, 1, 0, 0));
        HarmonicFitOptions options = new([7d / 64]);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<HarmonicFitResult> canceled = _regressor.Fit(
            input,
            options,
            new NumericContext(cancellationToken: cancellation.Token));
        NumericResult<HarmonicFitResult> timedOut = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(100_000, 1, TimeSpan.FromTicks(1))));

        AssertFailure(canceled, HarmonicFitErrorCodes.CancellationRequested);
        AssertFailure(timedOut, HarmonicFitErrorCodes.TimeBudgetExceeded);
    }

    [Theory]
    [InlineData("fit preflight")]
    [InlineData("SVD dispatch")]
    [InlineData("SVD completion")]
    [InlineData("QR factorization dispatch")]
    [InlineData("QR factorization completion")]
    [InlineData("fit result construction")]
    public void Fit_EnforcesElapsedTimeAtExecutionBoundaries(string expiredPhase)
    {
        HarmonicRegressor regressor = new(phase => phase == expiredPhase ? TimeSpan.FromTicks(2) : TimeSpan.Zero);
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(64, 7d / 64, 1, 0, 0));
        NumericContext context = new(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromTicks(1)));

        NumericResult<HarmonicFitResult> result = regressor.Fit(input, new HarmonicFitOptions([7d / 64]), context);

        AssertFailure(result, HarmonicFitErrorCodes.TimeBudgetExceeded);
        Assert.Contains(expiredPhase, result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_ObservesCancellationDuringSampleProcessingDeterministically()
    {
        const int sampleCount = 64;
        SampledSeries input = SeriesFactory.CreateUniformSeries(new double[sampleCount]);
        using CancellationTokenSource cancellation = new();
        int designMatrixChecks = 0;
        HarmonicRegressor regressor = new(phase =>
        {
            if (phase == "design-matrix construction" && ++designMatrixChecks == 5)
            {
                cancellation.Cancel();
            }

            return TimeSpan.Zero;
        });
        NumericContext context = new(
            budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(10)),
            cancellationToken: cancellation.Token);
        NumericResult<HarmonicFitResult> result = regressor.Fit(input, new HarmonicFitOptions([]), context);

        AssertFailure(result, HarmonicFitErrorCodes.CancellationRequested);
        Assert.Contains("design-matrix construction", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(5, designMatrixChecks);
    }

    [Theory]
    [InlineData("reconstruction and residual evaluation", "reconstruction and residual evaluation")]
    [InlineData("residual series construction", "fit result construction")]
    public void Fit_ObservesCancellationDuringReconstructionAndResultConstruction(
        string cancellationPhase,
        string detectedPhase)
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
        SampledSeries input = SeriesFactory.CreateUniformSeries([0.5, 1.25, -0.75, 2.0]);
        NumericContext context = new(
            budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(10)),
            cancellationToken: cancellation.Token);

        NumericResult<HarmonicFitResult> result = regressor.Fit(input, new HarmonicFitOptions([]), context);

        AssertFailure(result, HarmonicFitErrorCodes.CancellationRequested);
        Assert.Contains(detectedPhase, result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_RejectsFullRankIllConditionedSystemByDefaultWithDiagnosticsWarning()
    {
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(
            separation: 1e-11,
            observationScale: 1);
        HarmonicFitOptions options = new([firstFrequency, secondFrequency]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, options, new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.IllConditioned);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.IllConditioned);
        Assert.Contains("condition number", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_AllowsFullRankIllConditionedSystemOnlyWithWarningPolicy()
    {
        (SampledSeries input, double firstFrequency, double secondFrequency) = CreateCloseFrequencySeries(
            separation: 1e-11,
            observationScale: 1);
        HarmonicFitOptions options = new(
            [firstFrequency, secondFrequency],
            illConditioningPolicy: IllConditioningPolicy.AllowWithWarning);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, options, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"{result.ErrorCode}: {result.ErrorMessage}");
        Assert.Equal(result.Value.Diagnostics.ParameterCount, result.Value.Diagnostics.NumericalRank);
        Assert.True(
            result.Value.Diagnostics.ConditionNumber > 1 / Math.Sqrt(2.2204460492503131e-16),
            $"Observed condition number {result.Value.Diagnostics.ConditionNumber:G17} with rank threshold {result.Value.Diagnostics.RankTolerance:G17}.");
        Assert.Equal(IllConditioningPolicy.AllowWithWarning, result.Value.Diagnostics.IllConditioningPolicy);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.IllConditioned);
        Assert.All(result.Value.Components, component =>
        {
            Assert.True(double.IsFinite(component.CosineCoefficient));
            Assert.True(double.IsFinite(component.SineCoefficient));
            Assert.True(double.IsFinite(component.Amplitude));
        });
    }

    [Theory]
    [InlineData(IllConditioningPolicy.Reject)]
    [InlineData(IllConditioningPolicy.AllowWithWarning)]
    public void Fit_RejectsNumericallyRankDeficientSystemUnderEitherPolicy(IllConditioningPolicy policy)
    {
        const int sampleCount = 2048;
        double firstFrequency = 0.1;
        double secondFrequency = Math.BitIncrement(firstFrequency);
        double[] values = CreateTone(sampleCount, firstFrequency, 1, 0.2, 0.3);
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        HarmonicFitOptions options = new([firstFrequency, secondFrequency], illConditioningPolicy: policy);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30))));

        string classificationMessage = result.IsSuccess
            ? $"Expected numerical rank deficiency, got rank {result.Value.Diagnostics.NumericalRank}/{result.Value.Diagnostics.ParameterCount}, condition {result.Value.Diagnostics.ConditionNumber:G17}, tolerance {result.Value.Diagnostics.RankTolerance:G17}."
            : $"Expected numerical rank deficiency; received {result.ErrorCode}: {result.ErrorMessage}";
        Assert.True(!result.IsSuccess, classificationMessage);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, result.ErrorCode);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.RankDeficient);
        Assert.Contains("rank", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(1e-300, 3.0)]
    [InlineData(1e300, 3.0)]
    public void Fit_ScalesVerySmallAndLargeFiniteObservations(double scale, double expectedAmplitudeRatio)
    {
        const int sampleCount = 128;
        double frequency = 9d / sampleCount;
        double intercept = 0.4 * scale;
        double amplitude = expectedAmplitudeRatio * scale;
        double[] values = CreateTone(sampleCount, frequency, amplitude, 0.31, intercept);

        NumericResult<HarmonicFitResult> result = Fit(values, [frequency]);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedAmplitudeRatio, Assert.Single(result.Value.Components).Amplitude / scale, precision: 11);
        Assert.Equal(0.4, result.Value.InterceptAtCenter / scale, precision: 11);
        Assert.Equal(result.Value.Diagnostics.ParameterCount, result.Value.Diagnostics.NumericalRank);
    }

    [Fact]
    public void Fit_NormalizesLargeTrendColumnWithoutChangingCenteredSlope()
    {
        const int sampleCount = 4096;
        const double intercept = -0.75;
        const double slope = 0.03125;
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => intercept + (slope * (index - center)))
            .ToArray();

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values),
            new HarmonicFitOptions([], includeLinearTrend: true),
            new NumericContext(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30))));
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        HarmonicFitResult result = fit.Value;

        Assert.Equal(intercept, result.InterceptAtCenter, precision: 10);
        Assert.Equal(slope, result.LinearTrendSlopePerSample!.Value, precision: 12);
        Assert.Equal(2, result.Diagnostics.NumericalRank);
    }

    [Fact]
    public void Fit_ZeroObservationsReturnFiniteZeroAmplitudesAndUndefinedPhase()
    {
        const int sampleCount = 64;
        NumericResult<HarmonicFitResult> result = Fit(
            new double[sampleCount],
            [7d / sampleCount]);

        Assert.True(result.IsSuccess);
        FittedHarmonicComponent component = Assert.Single(result.Value.Components);
        Assert.Equal(0, result.Value.InterceptAtCenter);
        Assert.Equal(0, component.CosineCoefficient);
        Assert.Equal(0, component.SineCoefficient);
        Assert.Equal(0, component.Amplitude);
        Assert.Null(component.PhaseRadians);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.PhaseUndefinedWarning);
    }

    [Fact]
    public void Fit_FailsWhenFiniteObservationsRequireAnUnrepresentableCoefficient()
    {
        const int sampleCount = 128;
        const double firstFrequency = 0.1;
        const double secondFrequency = 0.1000000001;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => index % 2 == 0 ? double.MaxValue : -double.MaxValue)
            .ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        HarmonicFitOptions options = new(
            [firstFrequency, secondFrequency],
            illConditioningPolicy: IllConditioningPolicy.AllowWithWarning);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, options, new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.NumericalFailure);
        Assert.Contains("coefficient", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_ReconstructsTwoTonesAndCenteredTrend()
    {
        const int sampleCount = 256;
        const double intercept = 0.8;
        const double slope = -0.003;
        const double firstPhase = 0.27;
        const double secondPhase = -0.46;
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index =>
            {
                double coordinate = index - center;
                return intercept
                    + (slope * coordinate)
                    + (1.75 * Math.Cos((2 * Math.PI * 7 / sampleCount * coordinate) + firstPhase))
                    + (0.65 * Math.Cos((2 * Math.PI * 29 / sampleCount * coordinate) + secondPhase));
            })
            .ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(values, sampleInterval: 0.25, sampleIntervalUnit: "seconds");
        double[] frequencies = [29d / sampleCount, 7d / sampleCount];

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(
            input,
            new HarmonicFitOptions(frequencies, includeLinearTrend: true),
            new NumericContext());

        Assert.True(fit.IsSuccess);
        HarmonicFitResult result = fit.Value;
        Assert.Equal(intercept, result.InterceptAtCenter, precision: 11);
        Assert.Equal(slope, result.LinearTrendSlopePerSample!.Value, precision: 12);
        Assert.Equal(0.65, result.Components[0].Amplitude, precision: 10);
        Assert.Equal(secondPhase, result.Components[0].PhaseRadians!.Value, precision: 10);
        Assert.Equal(1.75, result.Components[1].Amplitude, precision: 10);
        Assert.Equal(firstPhase, result.Components[1].PhaseRadians!.Value, precision: 10);
        Assert.Equal(sampleCount - result.Diagnostics.ParameterCount, result.ResidualDegreesOfFreedom);
        Assert.True(result.ResidualRootMeanSquare < 1e-12);
        Assert.Same(input.Axis, result.ReconstructedSeries.Axis);
        Assert.Same(input.Axis, result.ResidualSeries.Axis);
        Assert.Equal(input.ValueUnit, result.ReconstructedSeries.ValueUnit);
        Assert.Equal(input.ValueUnit, result.ResidualSeries.ValueUnit);
        for (int i = 0; i < sampleCount; i++)
        {
            Assert.Equal(values[i], result.ReconstructedSeries[i], precision: 10);
            Assert.Equal(values[i] - result.ReconstructedSeries[i], result.ResidualSeries[i]);
        }
    }

    [Theory]
    [InlineData(127)]
    [InlineData(128)]
    public void Fit_ReconstructsOddAndEvenRecordsAtOriginalCoordinates(int sampleCount)
    {
        double frequency = 7d / sampleCount;
        double[] values = CreateTone(sampleCount, frequency, 1.2, -0.39, 0.45);
        HarmonicFitResult result = Fit(values, [frequency]).Value;

        for (int i = 0; i < sampleCount; i++)
        {
            Assert.Equal(values[i], result.ReconstructedSeries[i], precision: 11);
        }

        Assert.True(result.ResidualRootMeanSquare < 1e-12);
    }

    [Fact]
    public void Fit_ComputesIndependentResidualRmsForDeterministicNyquistNoise()
    {
        const int sampleCount = 16;
        const double noiseAmplitude = 0.125;
        double frequency = 3d / sampleCount;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index =>
            {
                double coordinate = index - ((sampleCount - 1) / 2d);
                return 1.5 + (2.25 * Math.Cos((2 * Math.PI * frequency * coordinate) + 0.23))
                    + (noiseAmplitude * (index % 2 == 0 ? 1 : -1));
            })
            .ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        HarmonicFitOptions options = new([frequency]);

        NumericResult<HarmonicFitResult> first = _regressor.Fit(input, options, new NumericContext());
        NumericResult<HarmonicFitResult> second = _regressor.Fit(input, options, new NumericContext());

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(noiseAmplitude, first.Value.ResidualRootMeanSquare, precision: 12);
        Assert.Equal(first.Value.ResidualRootMeanSquare, second.Value.ResidualRootMeanSquare);
        Assert.Equal(first.Value.ReconstructedSeries.Values, second.Value.ReconstructedSeries.Values);
        Assert.Equal(first.Value.ResidualSeries.Values, second.Value.ResidualSeries.Values);
    }

    [Fact]
    public void Fit_RecoversWeakComponentAndIndependentResidualRmsInDeterministicNoise()
    {
        const int sampleCount = 512;
        const double strongAmplitude = 2.75;
        const double strongPhase = 0.33;
        const double weakAmplitude = 0.015;
        const double weakPhase = -0.71;
        const double firstNoiseAmplitude = 0.003;
        const double secondNoiseAmplitude = 0.002;
        double strongFrequency = 17d / sampleCount;
        double weakFrequency = 61d / sampleCount;
        double firstNoiseFrequency = 103d / sampleCount;
        double secondNoiseFrequency = 127d / sampleCount;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index =>
            {
                double coordinate = index - ((sampleCount - 1) / 2d);
                return 0.4
                    + (strongAmplitude * Math.Cos((2 * Math.PI * strongFrequency * coordinate) + strongPhase))
                    + (weakAmplitude * Math.Cos((2 * Math.PI * weakFrequency * coordinate) + weakPhase))
                    + (firstNoiseAmplitude * Math.Cos(2 * Math.PI * firstNoiseFrequency * coordinate))
                    + (secondNoiseAmplitude * Math.Sin(2 * Math.PI * secondNoiseFrequency * coordinate));
            })
            .ToArray();
        HarmonicFitOptions options = new([weakFrequency, strongFrequency]);

        NumericResult<HarmonicFitResult> fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values), options, new NumericContext());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : $"{fit.ErrorCode}: {fit.ErrorMessage}");
        Assert.Equal(weakFrequency, fit.Value.Components[0].FrequencyCyclesPerSample);
        Assert.Equal(weakAmplitude, fit.Value.Components[0].Amplitude, precision: 10);
        Assert.Equal(weakPhase, fit.Value.Components[0].PhaseRadians!.Value, precision: 10);
        Assert.Equal(strongAmplitude, fit.Value.Components[1].Amplitude, precision: 12);
        Assert.Equal(strongPhase, fit.Value.Components[1].PhaseRadians!.Value, precision: 12);
        Assert.Equal(0.4, fit.Value.InterceptAtCenter, precision: 12);
        Assert.Equal(
            Math.Sqrt((firstNoiseAmplitude * firstNoiseAmplitude + secondNoiseAmplitude * secondNoiseAmplitude) / 2),
            fit.Value.ResidualRootMeanSquare,
            precision: 12);
        Assert.All(fit.Value.ReconstructedSeries.Values.Concat(fit.Value.ResidualSeries.Values), static value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void Fit_ReportsNoResidualDegreesOfFreedomWhenSystemIsExactlyDetermined()
    {
        const int sampleCount = 5;
        double[] values = CreateTone(sampleCount, 1d / sampleCount, 1.25, 0.2, 0.5)
            .Zip(CreateTone(sampleCount, 2d / sampleCount, 0.75, -0.4, 0), static (a, b) => a + b)
            .ToArray();
        HarmonicFitOptions options = new([1d / sampleCount, 2d / sampleCount]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values), options, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.ResidualDegreesOfFreedom);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicFitErrorCodes.NoResidualDegreesOfFreedomWarning);
        Assert.Contains(result.Value.Diagnostics.Warnings, warning => warning.Code == HarmonicFitErrorCodes.NoResidualDegreesOfFreedomWarning);
    }

    [Fact]
    public void Fit_UsesScaledRmsForLargestRepresentableResiduals()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.MaxValue, -double.MaxValue]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.Equal(double.MaxValue, result.Value.ResidualRootMeanSquare);
        Assert.Equal(double.MaxValue, result.Value.ResidualSeries[0]);
        Assert.Equal(-double.MaxValue, result.Value.ResidualSeries[1]);
        Assert.All(result.Value.ReconstructedSeries.Values, value => Assert.Equal(0, value));
    }

    [Fact]
    public void Fit_FailsExplicitlyWhenReconstructionOverflows()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(
            [double.MaxValue, double.MaxValue, -double.MaxValue, double.MaxValue]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(
            input,
            new HarmonicFitOptions([0.25]),
            new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.NumericalFailure);
        Assert.Contains("reconstructed value", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_FailsExplicitlyWhenResidualOverflows()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(
            [double.MaxValue, -double.MaxValue, -double.MaxValue]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());

        AssertFailure(result, HarmonicFitErrorCodes.NumericalFailure);
        Assert.Contains("residual at sample", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_RecoversSubnormalCoefficientWithoutLosingIt()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.Epsilon, double.Epsilon]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(double.Epsilon, result.Value.InterceptAtCenter);
        Assert.Equal(double.Epsilon, result.Value.ReconstructedSeries[0]);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare);
    }

    [Fact]
    public void Fit_FailsWhenNonzeroCoefficientUnderflowsDuringRecovery()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.Epsilon, 0, 0, 0]);

        NumericResult<HarmonicFitResult> result = _regressor.Fit(input, new HarmonicFitOptions([]), new NumericContext());

        Assert.False(result.IsSuccess, result.IsSuccess ? $"Recovered coefficient: {result.Value.InterceptAtCenter:R}" : result.ErrorMessage);
        Assert.Equal(HarmonicFitErrorCodes.NumericalFailure, result.ErrorCode);
        Assert.Contains("coefficient", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fit_ReturnsImmutableReconstructionAndResidualSeries()
    {
        double[] source = CreateTone(64, 7d / 64, 1.5, 0.2, 0.1);
        double[] original = (double[])source.Clone();
        SampledSeries input = SeriesFactory.CreateUniformSeries(source);
        HarmonicFitResult result = _regressor.Fit(input, new HarmonicFitOptions([7d / 64]), new NumericContext()).Value;

        Assert.Equal(original, input.Values);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)result.ReconstructedSeries.Values)[0] = 100);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)result.ResidualSeries.Values)[0] = 100);
        Assert.Equal(original, input.Values);
    }

    private NumericResult<HarmonicFitResult> Fit(
        double[] values,
        double[] frequencies,
        bool includeLinearTrend = false)
    {
        return _regressor.Fit(
            SeriesFactory.CreateUniformSeries(values),
            new HarmonicFitOptions(frequencies, includeLinearTrend),
            new NumericContext());
    }

    private static double[] CreateTone(int sampleCount, double frequency, double amplitude, double phase, double intercept)
    {
        double center = (sampleCount - 1) / 2d;
        return Enumerable.Range(0, sampleCount)
            .Select(index => intercept + (amplitude * Math.Cos((2 * Math.PI * frequency * (index - center)) + phase)))
            .ToArray();
    }

    private static (SampledSeries Input, double FirstFrequency, double SecondFrequency) CreateCloseFrequencySeries(
        double separation,
        double observationScale)
    {
        const int sampleCount = 128;
        double firstFrequency = 8d / sampleCount;
        double secondFrequency = firstFrequency + separation;
        double[] first = CreateTone(sampleCount, firstFrequency, observationScale, 0.23, 0);
        double[] second = CreateTone(sampleCount, secondFrequency, 0.8 * observationScale, -0.41, 0);
        double[] values = first.Zip(second, static (a, b) => a + b).ToArray();
        return (SeriesFactory.CreateUniformSeries(values), firstFrequency, secondFrequency);
    }

    private static void AssertFailure(NumericResult<HarmonicFitResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }
}
