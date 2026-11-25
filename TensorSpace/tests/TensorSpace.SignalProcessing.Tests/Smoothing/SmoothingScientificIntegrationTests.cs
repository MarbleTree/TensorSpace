using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public sealed class SmoothingScientificIntegrationTests
{
    private const double AnalyticAbsoluteTolerance = 2e-12;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(11)]
    [InlineData(16)]
    [InlineData(31)]
    public void Smooth_PreservesDcAndMatchesComplexFrequencyResponse(int windowSize)
    {
        const int outputCount = 256;
        const double amplitude = 1.7;
        const double inputPhase = 0.37;
        double frequency = FindFrequency(outputCount, windowSize, responseSign: 1);
        int inputCount = outputCount + windowSize - 1;
        double[] inputValues = CreateTone(inputCount, frequency, amplitude, inputPhase);
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues);
        NumericResult<SmoothingResult> smoothed = CreateSmoother(windowSize).Smooth(input, new NumericContext());

        Assert.True(smoothed.IsSuccess, smoothed.IsSuccess ? string.Empty : smoothed.ErrorMessage);
        Assert.InRange(Math.Abs(smoothed.Value.SmoothedSeries.Values.Average()), 0, 1e-14);
        Assert.Equal(outputCount, smoothed.Value.SmoothedSeries.Count);
        Assert.Equal(1d, smoothed.Value.SmoothedSeries.Axis.SampleInterval);
        Assert.Equal("sample", smoothed.Value.SmoothedSeries.Axis.SampleIntervalUnit);
        Assert.Equal(inputValues, input.Values);

        HarmonicFitResult fit = FitSingleTone(smoothed.Value.SmoothedSeries, frequency);
        double realResponse = Math.Sin(Math.PI * windowSize * frequency)
            / (windowSize * Math.Sin(Math.PI * frequency));
        double delayPhase = -Math.PI * frequency * (windowSize - 1);
        double expectedReal = realResponse * Math.Cos(delayPhase);
        double expectedImaginary = realResponse * Math.Sin(delayPhase);
        double expectedAmplitude = amplitude * Math.Sqrt((expectedReal * expectedReal) + (expectedImaginary * expectedImaginary));
        double centeredOutputEndpoint = ((windowSize - 1) + ((outputCount - 1) / 2d));
        double expectedPhase = WrapPhase((2 * Math.PI * frequency * centeredOutputEndpoint)
            + inputPhase
            + Math.Atan2(expectedImaginary, expectedReal));
        FittedHarmonicComponent component = Assert.Single(fit.Components);
        double amplitudeError = Math.Abs(component.Amplitude - expectedAmplitude);
        double phaseError = Math.Abs(WrapPhase(component.PhaseRadians!.Value - expectedPhase));

        Assert.True(amplitudeError <= AnalyticAbsoluteTolerance,
            $"w={windowSize}, f={frequency:R}: expected amplitude {expectedAmplitude:R}, measured {component.Amplitude:R}, absolute error {amplitudeError:R}.");
        Assert.True(phaseError <= AnalyticAbsoluteTolerance,
            $"w={windowSize}, f={frequency:R}: expected phase {expectedPhase:R}, measured {component.PhaseRadians.Value:R}, wrapped absolute error {phaseError:R}.");
        Assert.Equal((windowSize - 1) / 2d, smoothed.Value.Diagnostics.TheoreticalGroupDelaySamples);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(11)]
    [InlineData(16)]
    [InlineData(31)]
    public void Smooth_AccountsForNegativeResponseLobePhaseShift(int windowSize)
    {
        const int outputCount = 256;
        const double amplitude = 1.25;
        const double inputPhase = -0.42;
        double frequency = FindFrequency(outputCount, windowSize, responseSign: -1);
        double[] inputValues = CreateTone(outputCount + windowSize - 1, frequency, amplitude, inputPhase);
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues);
        SampledSeries output = CreateSmoother(windowSize).Smooth(input, new NumericContext()).Value.SmoothedSeries;

        FittedHarmonicComponent measured = Assert.Single(FitSingleTone(output, frequency).Components);
        (double real, double imaginary) = ComplexSmaResponse(frequency, windowSize);
        double expectedAmplitude = amplitude * Math.Sqrt((real * real) + (imaginary * imaginary));
        double endpointCenter = (windowSize - 1) + ((outputCount - 1) / 2d);
        double expectedPhase = WrapPhase((2 * Math.PI * frequency * endpointCenter)
            + inputPhase
            + Math.Atan2(imaginary, real));

        double responseFactor = Math.Sin(Math.PI * windowSize * frequency)
            / (windowSize * Math.Sin(Math.PI * frequency));
        Assert.True(responseFactor < 0, "Fixture must lie in a negative response lobe.");
        Assert.True(Math.Abs(measured.Amplitude - expectedAmplitude) <= AnalyticAbsoluteTolerance,
            $"Expected {expectedAmplitude:R}, measured {measured.Amplitude:R}.");
        Assert.True(Math.Abs(WrapPhase(measured.PhaseRadians!.Value - expectedPhase)) <= AnalyticAbsoluteTolerance,
            $"Expected negative-lobe phase {expectedPhase:R}, measured {measured.PhaseRadians.Value:R}.");
    }

    [Fact]
    public void Smooth_SpectralNullHasNoPhaseAssertionAndEvenWindowCancelsNyquist()
    {
        const int outputCount = 256;
        const int windowSize = 5;
        const double nullFrequency = 1d / windowSize;
        SampledSeries nullInput = SeriesFactory.CreateUniformSeries(
            CreateTone(outputCount + windowSize - 1, nullFrequency, amplitude: 2, phase: 0.31));
        SampledSeries nullOutput = CreateSmoother(windowSize).Smooth(nullInput, new NumericContext()).Value.SmoothedSeries;
        HarmonicFitResult nullFit = FitSingleTone(nullOutput, nullFrequency);
        FittedHarmonicComponent nullComponent = Assert.Single(nullFit.Components);

        Assert.True(nullComponent.Amplitude < 2e-12, $"Expected a null; measured amplitude {nullComponent.Amplitude:R}.");

        const int evenWindow = 8;
        double[] alternating = Enumerable.Range(0, outputCount + evenWindow - 1)
            .Select(index => (index & 1) == 0 ? 1d : -1d)
            .ToArray();
        SampledSeries nyquistOutput = CreateSmoother(evenWindow)
            .Smooth(SeriesFactory.CreateUniformSeries(alternating), new NumericContext()).Value.SmoothedSeries;

        Assert.All(nyquistOutput.Values, value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
    }

    [Fact]
    public void Smooth_ConstantRampImpulseAndStepHaveAnalyticalEndpointAlignment()
    {
        const int windowSize = 3;
        NumericContext context = new();
        SimpleMovingAverageSmoother smoother = CreateSmoother(windowSize);

        SmoothingResult constant = smoother.Smooth(SeriesFactory.CreateUniformSeries([4d, 4d, 4d, 4d, 4d]), context).Value;
        Assert.Equal([4d, 4d, 4d], constant.SmoothedSeries.Values);
        Assert.Equal([0d, 0d, 0d], constant.ResidualSeries.Values);

        SmoothingResult ramp = smoother.Smooth(SeriesFactory.CreateUniformSeries([0d, 2d, 4d, 6d, 8d]), context).Value;
        Assert.Equal([2d, 4d, 6d], ramp.SmoothedSeries.Values);
        Assert.Equal([2d, 2d, 2d], ramp.ResidualSeries.Values);

        SmoothingResult impulse = smoother.Smooth(SeriesFactory.CreateUniformSeries([0d, 0d, 12d, 0d, 0d]), context).Value;
        Assert.Equal([4d, 4d, 4d], impulse.SmoothedSeries.Values);
        Assert.Equal([8d, -4d, -4d], impulse.ResidualSeries.Values);

        SmoothingResult step = smoother.Smooth(SeriesFactory.CreateUniformSeries([0d, 0d, 9d, 9d, 9d]), context).Value;
        Assert.Equal([3d, 6d, 9d], step.SmoothedSeries.Values);
        Assert.Equal([6d, 3d, 0d], step.ResidualSeries.Values);
    }

    [Fact]
    public void Smooth_AndFftUseTransformedLengthAndIsolateFilterResponseWithAlignedRecord()
    {
        const int windowSize = 5;
        const int inputCount = 256;
        const int outputCount = inputCount - windowSize + 1;
        const int bin = 7;
        const double amplitude = 2.4;
        double frequency = (double)bin / outputCount;
        double[] inputValues = CreateTone(inputCount, frequency, amplitude, 0.23);
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues, 0.25, "seconds", "mV");
        SmoothingResult smoothed = CreateSmoother(windowSize).Smooth(input, new NumericContext()).Value;
        double[] alignedOriginalValues = inputValues[(windowSize - 1)..];
        SampledSeries alignedOriginal = SeriesFactory.CreateUniformSeries(alignedOriginalValues, 0.25, "seconds", "mV");
        SpectralEstimator estimator = new();
        NumericResult<SpectrumResult> transformedSpectrum = estimator.Estimate(
            smoothed.SmoothedSeries,
            WindowFunction.Create(outputCount, WindowType.Rectangular),
            new NumericContext());
        NumericResult<SpectrumResult> alignedSpectrum = estimator.Estimate(
            alignedOriginal,
            WindowFunction.Create(outputCount, WindowType.Rectangular),
            new NumericContext());

        Assert.True(transformedSpectrum.IsSuccess, transformedSpectrum.IsSuccess ? string.Empty : transformedSpectrum.ErrorMessage);
        Assert.True(alignedSpectrum.IsSuccess, alignedSpectrum.IsSuccess ? string.Empty : alignedSpectrum.ErrorMessage);
        Assert.Equal(outputCount, transformedSpectrum.Value.SampleCount);
        Assert.Equal(outputCount, smoothed.SmoothedSeries.Count);
        Assert.Equal(1d / (outputCount * 0.25), transformedSpectrum.Value.FrequencyResolution, 14);
        Assert.Equal(1d / (outputCount * 0.25), alignedSpectrum.Value.FrequencyResolution, 14);
        (double real, double imaginary) = ComplexSmaResponse(frequency, windowSize);
        double expectedMagnitude = Math.Sqrt((real * real) + (imaginary * imaginary));
        double measuredRatio = transformedSpectrum.Value.Bins[bin].OneSidedAmplitude
            / alignedSpectrum.Value.Bins[bin].OneSidedAmplitude;

        Assert.True(Math.Abs(measuredRatio - expectedMagnitude) < 2e-12,
            $"Same-length endpoint-aligned FFT comparison: expected attenuation {expectedMagnitude:R}, measured {measuredRatio:R}, error {Math.Abs(measuredRatio - expectedMagnitude):R}.");
        Assert.Equal(inputValues, input.Values);
        Assert.Equal("mV", smoothed.SmoothedSeries.ValueUnit);
        Assert.Equal("seconds", smoothed.SmoothedSeries.Axis.SampleIntervalUnit);
        Assert.Equal(windowSize - 1, smoothed.Diagnostics.OutputToInputIndexOffset);
    }

    [Fact]
    public void IdentityAndSmaWindowOneProduceEquivalentSpectra()
    {
        double[] values = CreateTone(64, 9d / 64, 1.3, -0.17);
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        SmoothingResult identity = new IdentitySmoother().Smooth(input, new NumericContext()).Value;
        SmoothingResult windowOne = CreateSmoother(1).Smooth(input, new NumericContext()).Value;
        SpectralEstimator estimator = new();
        SpectrumResult identitySpectrum = estimator.Estimate(identity.SmoothedSeries, WindowFunction.Create(64, WindowType.Rectangular), new NumericContext()).Value;
        SpectrumResult windowOneSpectrum = estimator.Estimate(windowOne.SmoothedSeries, WindowFunction.Create(64, WindowType.Rectangular), new NumericContext()).Value;

        Assert.Equal(identitySpectrum.SampleCount, windowOneSpectrum.SampleCount);
        Assert.Equal(identitySpectrum.FrequencyResolution, windowOneSpectrum.FrequencyResolution);
        for (int bin = 0; bin < identitySpectrum.Bins.Length; bin++)
        {
            Assert.Equal(identitySpectrum.Bins[bin].OneSidedAmplitude, windowOneSpectrum.Bins[bin].OneSidedAmplitude, 13);
            Assert.Equal(identitySpectrum.Bins[bin].OneSidedPowerSpectralDensity, windowOneSpectrum.Bins[bin].OneSidedPowerSpectralDensity, 12);
        }
    }

    [Fact]
    public void Smooth_HarmonicFitAndEvaluationUseLocalCoordinatesAndExplicitMapping()
    {
        const int inputCount = 100;
        const int windowSize = 5;
        const int offset = windowSize - 1;
        const double lowFrequency = 0.05;
        const double highFrequency = 0.18;
        double[] originalValues = Enumerable.Range(0, inputCount)
            .Select(index => 1.2
                + (0.015 * (index - ((inputCount - 1) / 2d)))
                + (1.4 * Math.Cos((2 * Math.PI * lowFrequency * index) + 0.3))
                + (0.65 * Math.Cos((2 * Math.PI * highFrequency * index) - 0.2)))
            .ToArray();
        SampledSeries original = SeriesFactory.CreateUniformSeries(originalValues, 0.5, "seconds", "unitless");
        SmoothingResult smoothed = CreateSmoother(windowSize).Smooth(original, new NumericContext()).Value;
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            smoothed.SmoothedSeries,
            new HarmonicFitOptions([lowFrequency, highFrequency], includeLinearTrend: true),
            new NumericContext()).Value;
        HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();
        HarmonicModelEvaluator evaluator = new();
        double[] localCoordinates = [0, 47, 95, 96];
        NumericResult<HarmonicEvaluationResult> denied = evaluator.EvaluateMany(snapshot, localCoordinates, new NumericContext());
        NumericResult<HarmonicEvaluationResult> evaluated = evaluator.EvaluateMany(
            snapshot,
            localCoordinates,
            new NumericContext(),
            new HarmonicEvaluationOptions(allowExtrapolation: true));

        Assert.False(denied.IsSuccess);
        Assert.Equal(HarmonicModelErrorCodes.ExtrapolationNotAllowed, denied.ErrorCode);
        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(96, fit.Diagnostics.SampleCount);
        Assert.Equal(47.5, fit.Diagnostics.CenterSampleIndex);
        Assert.Equal(96, snapshot.Parameters.TrainingSampleCount);
        Assert.Equal(47.5, snapshot.Parameters.CenterSampleIndex);
        Assert.Equal(51.5, snapshot.Parameters.CenterSampleIndex + offset);
        Assert.Equal(96, 100 - offset);
        Assert.Equal(4, smoothed.Diagnostics.FirstValidInputIndex);
        Assert.Equal(99, smoothed.Diagnostics.LastValidInputIndex);
        Assert.Equal(offset, smoothed.Diagnostics.OutputToInputIndexOffset);
        Assert.Equal(96, smoothed.SmoothedSeries.Count);
        Assert.Equal(96, fit.ReconstructedSeries.Count);
        Assert.Equal(96, fit.ResidualSeries.Count);
        Assert.True(fit.ResidualRootMeanSquare < 2e-12, $"Transformed-series reconstruction RMS {fit.ResidualRootMeanSquare:R}.");
        NumericResult<double> fractionalEvaluation = evaluator.Evaluate(
            snapshot,
            47.5,
            new NumericContext());
        Assert.True(fractionalEvaluation.IsSuccess, fractionalEvaluation.IsSuccess ? string.Empty : fractionalEvaluation.ErrorMessage);
        double[] originalCoordinates = [4, 51.5, 99];
        double[] mappedLocalCoordinates = originalCoordinates
            .Select(originalIndex => originalIndex - offset)
            .ToArray();
        HarmonicEvaluationResult mappedEvaluations = evaluator.EvaluateMany(
            snapshot,
            mappedLocalCoordinates,
            new NumericContext()).Value;
        Assert.Equal([0d, 47.5d, 95d], mappedLocalCoordinates);
        Assert.Equal(evaluator.Evaluate(snapshot, 0, new NumericContext()).Value, mappedEvaluations.Values[0]);
        Assert.Equal(fractionalEvaluation.Value, mappedEvaluations.Values[1]);
        Assert.Equal(evaluator.Evaluate(snapshot, 95, new NumericContext()).Value, mappedEvaluations.Values[2]);

        for (int index = 0; index < localCoordinates.Length; index++)
        {
            double local = localCoordinates[index];
            double mappedOriginal = local + offset;
            NumericResult<double> modelValue = evaluator.Evaluate(
                snapshot,
                local,
                new NumericContext(),
                new HarmonicEvaluationOptions(allowExtrapolation: true));
            Assert.True(modelValue.IsSuccess, modelValue.IsSuccess ? string.Empty : modelValue.ErrorMessage);
            Assert.Equal(evaluated.Value.Values[index], modelValue.Value);
            if (local <= 95)
            {
                int endpointIndex = checked((int)mappedOriginal);
                Assert.True(Math.Abs(original[endpointIndex] - smoothed.ResidualSeries[(int)local] - modelValue.Value)
                    <= 2e-12,
                    $"Aligned endpoint reconstruction at input {endpointIndex}, local {local:R}.");
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(11)]
    public void Smooth_IsPrefixInvariantForSuccessfulSeriesAndResiduals(int windowSize)
    {
        foreach (double[] prefix in PrefixFixtures())
        {
            double[] longer = prefix.Concat([17d, -31d, double.MaxValue, double.Epsilon, -0d]).ToArray();
            double[] alteredFuture = prefix.Concat([-double.MaxValue, double.Epsilon, 0d, 123d, -999d]).ToArray();
            SmoothingResult prefixResult = CreateSmoother(windowSize).Smooth(SeriesFactory.CreateUniformSeries(prefix), new NumericContext()).Value;
            SmoothingResult longerResult = CreateSmoother(windowSize).Smooth(SeriesFactory.CreateUniformSeries(longer), new NumericContext()).Value;
            SmoothingResult alteredResult = CreateSmoother(windowSize).Smooth(SeriesFactory.CreateUniformSeries(alteredFuture), new NumericContext()).Value;

            AssertBitwisePrefix(prefixResult.SmoothedSeries.Values, longerResult.SmoothedSeries.Values);
            AssertBitwisePrefix(prefixResult.ResidualSeries.Values, longerResult.ResidualSeries.Values);
            AssertBitwisePrefix(prefixResult.SmoothedSeries.Values, alteredResult.SmoothedSeries.Values);
            AssertBitwisePrefix(prefixResult.ResidualSeries.Values, alteredResult.ResidualSeries.Values);
        }
    }

    [Fact]
    public void IdentitySmoothing_IsPrefixInvariantAndReturnsPositiveZeroResiduals()
    {
        double[] prefix = [BitConverter.Int64BitsToDouble(long.MinValue), 0d, double.Epsilon, -double.Epsilon, 1d, -1d];
        double[] longer = prefix.Concat([double.MaxValue, -double.MaxValue]).ToArray();
        double[] alteredFuture = prefix.Concat([-double.MaxValue, double.MaxValue, 17d]).ToArray();
        SmoothingResult shortResult = new IdentitySmoother().Smooth(SeriesFactory.CreateUniformSeries(prefix), new NumericContext()).Value;
        SmoothingResult longResult = new IdentitySmoother().Smooth(SeriesFactory.CreateUniformSeries(longer), new NumericContext()).Value;
        SmoothingResult alteredResult = new IdentitySmoother().Smooth(SeriesFactory.CreateUniformSeries(alteredFuture), new NumericContext()).Value;

        AssertBitwisePrefix(shortResult.SmoothedSeries.Values, longResult.SmoothedSeries.Values);
        AssertBitwisePrefix(shortResult.ResidualSeries.Values, longResult.ResidualSeries.Values);
        AssertBitwisePrefix(shortResult.SmoothedSeries.Values, alteredResult.SmoothedSeries.Values);
        AssertBitwisePrefix(shortResult.ResidualSeries.Values, alteredResult.ResidualSeries.Values);
        Assert.All(shortResult.ResidualSeries.Values,
            value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
    }

    [Fact]
    public void Smooth_ResidualsUseEndpointSubtractionAndReconstructWithinRoundingTolerance()
    {
        double[] inputValues = [0.2, -0.1, 0.7, 1.1, -0.3, 0.4, 0.9];
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues, 0.125, "seconds", "V");
        SmoothingResult result = CreateSmoother(3).Smooth(input, new NumericContext()).Value;

        Assert.Equal(inputValues.Length - 2, result.ResidualSeries.Count);
        Assert.Equal(result.SmoothedSeries.Axis.SampleInterval, result.ResidualSeries.Axis.SampleInterval);
        Assert.Equal(result.SmoothedSeries.Axis.SampleIntervalUnit, result.ResidualSeries.Axis.SampleIntervalUnit);
        Assert.Equal("V", result.ResidualSeries.ValueUnit);
        for (int outputIndex = 0; outputIndex < result.SmoothedSeries.Count; outputIndex++)
        {
            int originalIndex = outputIndex + 2;
            double expectedResidual = input[originalIndex] - result.SmoothedSeries[outputIndex];
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedResidual),
                BitConverter.DoubleToInt64Bits(result.ResidualSeries[outputIndex]));
            double reconstructed = result.SmoothedSeries[outputIndex] + result.ResidualSeries[outputIndex];
            double tolerance = 1e-12 + (8 * Math.Abs(Math.BitIncrement(input[originalIndex]) - input[originalIndex]));
            Assert.True(Math.Abs(reconstructed - input[originalIndex]) <= tolerance,
                $"Endpoint {originalIndex}: input {input[originalIndex]:R}, reconstructed {reconstructed:R}, error {Math.Abs(reconstructed - input[originalIndex]):R}, tolerance {tolerance:R}.");
        }
    }

    private static SimpleMovingAverageSmoother CreateSmoother(int windowSize) =>
        new(new SimpleMovingAverageOptions(windowSize));

    private static HarmonicFitResult FitSingleTone(SampledSeries series, double frequency)
    {
        NumericResult<HarmonicFitResult> fit = new HarmonicRegressor().Fit(
            series,
            new HarmonicFitOptions([frequency]),
            new NumericContext());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        return fit.Value;
    }

    private static double[] CreateTone(int count, double frequency, double amplitude, double phase) =>
        Enumerable.Range(0, count)
            .Select(index => amplitude * Math.Cos((2 * Math.PI * frequency * index) + phase))
            .ToArray();

    private static double FindFrequency(int sampleCount, int windowSize, int responseSign)
    {
        for (int bin = 1; bin < sampleCount / 2; bin++)
        {
            double frequency = (double)bin / sampleCount;
            double responseFactor = Math.Sin(Math.PI * windowSize * frequency)
                / (windowSize * Math.Sin(Math.PI * frequency));
            if (Math.Sign(responseFactor) == responseSign && Math.Abs(responseFactor) > 0.05)
            {
                return frequency;
            }
        }

        throw new InvalidOperationException($"No coherent frequency was found for window size {windowSize} and response sign {responseSign}.");
    }

    private static (double Real, double Imaginary) ComplexSmaResponse(double frequency, int windowSize)
    {
        double factor = Math.Sin(Math.PI * windowSize * frequency)
            / (windowSize * Math.Sin(Math.PI * frequency));
        double phase = -Math.PI * frequency * (windowSize - 1);
        return (factor * Math.Cos(phase), factor * Math.Sin(phase));
    }

    private static double WrapPhase(double phase) => Math.Atan2(Math.Sin(phase), Math.Cos(phase));

    private static IEnumerable<double[]> PrefixFixtures()
    {
        yield return Enumerable.Range(0, 24).Select(index => Math.Sin(index * 0.23) * 3).ToArray();
        yield return [double.MaxValue, double.Epsilon, -double.MaxValue, -double.Epsilon, 1, -1, 0, -0d, double.Epsilon, -double.Epsilon, 3, 7, -4, 2, 8, 1, 0, 0, 5, -2, 6, 9, -1, 4];
        yield return [0d, -0d, double.Epsilon, -double.Epsilon, 0d, -0d, double.Epsilon, -double.Epsilon, 0d, -0d, double.Epsilon, -double.Epsilon, 0d, -0d, double.Epsilon, -double.Epsilon, 0d, -0d, double.Epsilon, -double.Epsilon, 0d, -0d, double.Epsilon, -double.Epsilon];
    }

    private static void AssertBitwisePrefix(IReadOnlyList<double> expected, IReadOnlyList<double> actual)
    {
        Assert.True(actual.Count >= expected.Count);
        for (int index = 0; index < expected.Count; index++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected[index]), BitConverter.DoubleToInt64Bits(actual[index]));
        }
    }
}
