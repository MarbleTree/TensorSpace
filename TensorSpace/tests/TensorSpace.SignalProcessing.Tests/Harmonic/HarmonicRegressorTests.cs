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
        Assert.Equal("Math.NET Numerics Householder QR", result.Diagnostics.SolverName);
        Assert.Equal("5.0.0", result.Diagnostics.SolverVersion);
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
        const int estimatedWork = (sampleCount * parameterCount)
            + (2 * sampleCount * parameterCount * parameterCount)
            + (4 * parameterCount * parameterCount * parameterCount)
            + (12 * sampleCount);
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, 7d / sampleCount, 1, 0, 0));
        HarmonicFitOptions options = new([7d / sampleCount]);

        NumericResult<HarmonicFitResult> atBoundary = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(estimatedWork, 1, TimeSpan.FromSeconds(10))));
        NumericResult<HarmonicFitResult> belowBoundary = _regressor.Fit(
            input,
            options,
            new NumericContext(budget: new NumericBudget(estimatedWork - 1, 1, TimeSpan.FromSeconds(10))));

        Assert.True(atBoundary.IsSuccess);
        AssertFailure(belowBoundary, HarmonicFitErrorCodes.ResourceBudgetExceeded);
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

    private static void AssertFailure(NumericResult<HarmonicFitResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }
}
