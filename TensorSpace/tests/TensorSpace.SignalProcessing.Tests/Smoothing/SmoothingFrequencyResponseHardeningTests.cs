using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;
using Xunit.Abstractions;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

public sealed class SmoothingFrequencyResponseHardeningTests
{
    private const int OutputCount = 300;
    private const double AmplitudeTolerance = 2e-12;
    private const double PhaseToleranceRadians = 2e-12;

    private readonly ITestOutputHelper _output;

    public SmoothingFrequencyResponseHardeningTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(2, 7)]
    [InlineData(3, 7)]
    [InlineData(3, 130)]
    [InlineData(5, 70)]
    public void Fft_SmaAttenuationMatchesResponseAgainstAlignedOriginal(int windowSize, int bin)
    {
        const double amplitude = 1.7;
        const double inputPhase = 0.23;
        double frequency = (double)bin / OutputCount;
        double[] inputValues = CreateTone(OutputCount + windowSize - 1, frequency, amplitude, inputPhase);
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues, 0.25, "seconds", "V");
        NumericResult<SmoothingResult> smoothing = CreateSmoother(windowSize).Smooth(input, new NumericContext());

        Assert.True(smoothing.IsSuccess, smoothing.IsSuccess ? string.Empty : smoothing.ErrorMessage);
        SampledSeries alignedOriginal = SeriesFactory.CreateUniformSeries(
            inputValues[(windowSize - 1)..],
            0.25,
            "seconds",
            "V");
        WindowDefinition window = WindowFunction.Create(OutputCount, WindowType.Rectangular);
        SpectralEstimator estimator = new();
        NumericResult<SpectrumResult> transformedSpectrum = estimator.Estimate(
            smoothing.Value.SmoothedSeries,
            window,
            new NumericContext());
        NumericResult<SpectrumResult> originalSpectrum = estimator.Estimate(
            alignedOriginal,
            window,
            new NumericContext());

        Assert.True(transformedSpectrum.IsSuccess, transformedSpectrum.IsSuccess ? string.Empty : transformedSpectrum.ErrorMessage);
        Assert.True(originalSpectrum.IsSuccess, originalSpectrum.IsSuccess ? string.Empty : originalSpectrum.ErrorMessage);
        Assert.Equal(OutputCount, transformedSpectrum.Value.SampleCount);
        Assert.Equal(OutputCount, originalSpectrum.Value.SampleCount);
        Assert.Equal(transformedSpectrum.Value.FrequencyResolution, originalSpectrum.Value.FrequencyResolution);
        Assert.Equal(inputValues, input.Values);

        (double responseReal, double responseImaginary) = ComplexSmaResponse(frequency, windowSize);
        double expectedAttenuation = Hypot(responseReal, responseImaginary);
        double measuredAttenuation = transformedSpectrum.Value.Bins[bin].OneSidedAmplitude
            / originalSpectrum.Value.Bins[bin].OneSidedAmplitude;
        double absoluteError = Math.Abs(measuredAttenuation - expectedAttenuation);
        double relativeError = absoluteError / expectedAttenuation;
        double responseFactor = Math.Sin(Math.PI * windowSize * frequency)
            / (windowSize * Math.Sin(Math.PI * frequency));

        if ((windowSize == 3 && bin == 130)
            || (windowSize == 5 && bin == 70))
        {
            Assert.True(responseFactor < 0, "The selected coherent fixture must be in a negative response lobe.");
        }

        Assert.True(absoluteError <= AmplitudeTolerance,
            $"w={windowSize}, N={OutputCount}, bin={bin}, f={frequency:R}: expected {expectedAttenuation:R}, measured {measuredAttenuation:R}, absolute error {absoluteError:R}, relative error {relativeError:R}.");
        _output.WriteLine(
            $"FFT w={windowSize}, N={OutputCount}, bin={bin}, f={frequency:R}: expected |H|={expectedAttenuation:R}, measured={measuredAttenuation:R}, absolute error={absoluteError:R}, relative error={relativeError:R}, tolerance={AmplitudeTolerance:R}.");
    }

    [Fact]
    public void Fft_SpectralNullMatchesAlignedOriginalWithoutPhaseAssertion()
    {
        const int windowSize = 3;
        const int bin = OutputCount / windowSize;
        const double amplitude = 1.7;
        double frequency = (double)bin / OutputCount;
        double[] inputValues = CreateTone(OutputCount + windowSize - 1, frequency, amplitude, 0.31);
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues);
        SmoothingResult smoothing = CreateSmoother(windowSize).Smooth(input, new NumericContext()).Value;
        SampledSeries alignedOriginal = SeriesFactory.CreateUniformSeries(inputValues[(windowSize - 1)..]);
        WindowDefinition window = WindowFunction.Create(OutputCount, WindowType.Rectangular);
        SpectralEstimator estimator = new();
        SpectrumResult transformedSpectrum = estimator.Estimate(smoothing.SmoothedSeries, window, new NumericContext()).Value;
        SpectrumResult originalSpectrum = estimator.Estimate(alignedOriginal, window, new NumericContext()).Value;
        double measuredAttenuation = transformedSpectrum.Bins[bin].OneSidedAmplitude
            / originalSpectrum.Bins[bin].OneSidedAmplitude;
        double expectedAttenuation = Hypot(ComplexSmaResponse(frequency, windowSize).Real,
            ComplexSmaResponse(frequency, windowSize).Imaginary);

        Assert.True(expectedAttenuation < 1e-14, $"The analytical fixture is not a null: {expectedAttenuation:R}.");
        Assert.True(measuredAttenuation <= AmplitudeTolerance,
            $"Expected null attenuation {expectedAttenuation:R}, measured {measuredAttenuation:R}.");
        _output.WriteLine(
            $"FFT null w={windowSize}, N={OutputCount}, bin={bin}, f={frequency:R}: expected |H|={expectedAttenuation:R}, measured={measuredAttenuation:R}, absolute error={Math.Abs(measuredAttenuation - expectedAttenuation):R}, relative error=undefined at null, tolerance={AmplitudeTolerance:R}; phase intentionally not asserted.");
    }

    [Theory]
    [InlineData(2, 7)]
    [InlineData(3, 7)]
    [InlineData(3, 100)]
    [InlineData(3, 130)]
    [InlineData(5, 5)]
    [InlineData(5, 70)]
    public void HarmonicFits_CompareOriginalAndSmoothedAtCommonOriginalCoordinate(
        int windowSize,
        int bin)
    {
        const double amplitude = 1.6;
        const double inputPhase = -0.31;
        double frequency = (double)bin / OutputCount;
        int offset = windowSize - 1;
        double[] inputValues = CreateTone(OutputCount + offset, frequency, amplitude, inputPhase);
        SampledSeries original = SeriesFactory.CreateUniformSeries(inputValues);
        SmoothingResult smoothing = CreateSmoother(windowSize).Smooth(original, new NumericContext()).Value;
        HarmonicFitResult originalFit = FitSingleTone(original, frequency);
        HarmonicFitResult smoothedFit = FitSingleTone(smoothing.SmoothedSeries, frequency);
        FittedHarmonicComponent originalComponent = Assert.Single(originalFit.Components);
        FittedHarmonicComponent smoothedComponent = Assert.Single(smoothedFit.Components);
        (double responseReal, double responseImaginary) = ComplexSmaResponse(frequency, windowSize);
        double expectedAmplitude = amplitude * Hypot(responseReal, responseImaginary);
        double amplitudeError = Math.Abs(smoothedComponent.Amplitude - expectedAmplitude);

        Assert.Equal(OutputCount + offset, originalFit.Diagnostics.SampleCount);
        Assert.Equal(OutputCount, smoothedFit.Diagnostics.SampleCount);
        Assert.Equal((OutputCount + offset - 1) / 2d, originalFit.Diagnostics.CenterSampleIndex);
        Assert.Equal((OutputCount - 1) / 2d, smoothedFit.Diagnostics.CenterSampleIndex);
        Assert.Equal(OutputCount + offset, originalFit.ReconstructedSeries.Count);
        Assert.Equal(OutputCount, smoothedFit.ReconstructedSeries.Count);
        Assert.True(originalFit.ResidualRootMeanSquare <= AmplitudeTolerance);
        Assert.True(smoothedFit.ResidualRootMeanSquare <= AmplitudeTolerance);
        Assert.True(Math.Abs(originalComponent.Amplitude - amplitude) <= AmplitudeTolerance,
            $"Original fit expected amplitude {amplitude:R}, measured {originalComponent.Amplitude:R}.");
        Assert.True(amplitudeError <= AmplitudeTolerance,
            $"w={windowSize}, f={frequency:R}: expected filtered amplitude {expectedAmplitude:R}, measured {smoothedComponent.Amplitude:R}, absolute error {amplitudeError:R}.");

        if (expectedAmplitude > AmplitudeTolerance)
        {
            double originalPhaseAtInputZero = originalComponent.PhaseRadians!.Value
                - (2 * Math.PI * frequency * originalFit.Diagnostics.CenterSampleIndex);
            double smoothedPhaseAtInputZero = smoothedComponent.PhaseRadians!.Value
                - (2 * Math.PI * frequency * (smoothedFit.Diagnostics.CenterSampleIndex + offset));
            double expectedPhaseChange = Math.Atan2(responseImaginary, responseReal);
            double measuredPhaseChange = WrapPhase(smoothedPhaseAtInputZero - originalPhaseAtInputZero);
            double phaseError = Math.Abs(WrapPhase(measuredPhaseChange - expectedPhaseChange));

            Assert.True(phaseError <= PhaseToleranceRadians,
                $"w={windowSize}, f={frequency:R}: expected common-coordinate phase change {expectedPhaseChange:R}, measured {measuredPhaseChange:R}, error {phaseError:R}.");
            _output.WriteLine(
                $"Harmonic w={windowSize}, N={OutputCount + offset}, f={frequency:R}: original center={originalFit.Diagnostics.CenterSampleIndex:R}, smoothed center={smoothedFit.Diagnostics.CenterSampleIndex:R}, offset={offset}; expected amplitude={expectedAmplitude:R}, measured={smoothedComponent.Amplitude:R}, absolute error={amplitudeError:R}, relative error={amplitudeError / expectedAmplitude:R}, expected common-coordinate phase change={expectedPhaseChange:R}, measured={measuredPhaseChange:R}, wrapped error={phaseError:R}, amplitude/phase tolerance={AmplitudeTolerance:R}/{PhaseToleranceRadians:R}.");
        }
        else
        {
            Assert.True(smoothedComponent.Amplitude <= AmplitudeTolerance,
                $"Expected harmonic null, measured amplitude {smoothedComponent.Amplitude:R}.");
            _output.WriteLine(
                $"Harmonic null w={windowSize}, N={OutputCount + offset}, f={frequency:R}: expected amplitude={expectedAmplitude:R}, measured={smoothedComponent.Amplitude:R}, absolute error={amplitudeError:R}, relative and phase errors undefined at null; amplitude tolerance={AmplitudeTolerance:R}.");
        }
    }

    [Theory]
    [InlineData(2, 7)]
    [InlineData(3, 7)]
    [InlineData(3, 100)]
    [InlineData(3, 130)]
    [InlineData(5, 5)]
    [InlineData(5, 70)]
    public void ResidualFits_MatchTheComplexResponseOneMinusH(
        int windowSize,
        int bin)
    {
        const double amplitude = 1.6;
        const double inputPhase = 0.27;
        double frequency = (double)bin / OutputCount;
        int offset = windowSize - 1;
        SampledSeries original = SeriesFactory.CreateUniformSeries(
            CreateTone(OutputCount + offset, frequency, amplitude, inputPhase));
        SmoothingResult smoothing = CreateSmoother(windowSize).Smooth(original, new NumericContext()).Value;
        HarmonicFitResult residualFit = FitSingleTone(smoothing.ResidualSeries, frequency);
        FittedHarmonicComponent residualComponent = Assert.Single(residualFit.Components);
        (double responseReal, double responseImaginary) = ComplexSmaResponse(frequency, windowSize);
        double residualResponseReal = 1 - responseReal;
        double residualResponseImaginary = -responseImaginary;
        double residualResponseMagnitude = Hypot(residualResponseReal, residualResponseImaginary);
        double expectedAmplitude = amplitude * residualResponseMagnitude;
        double amplitudeError = Math.Abs(residualComponent.Amplitude - expectedAmplitude);
        double expectedPhase = WrapPhase(inputPhase + Math.Atan2(residualResponseImaginary, residualResponseReal));
        double measuredPhase = WrapPhase(residualComponent.PhaseRadians!.Value
            - (2 * Math.PI * frequency * (residualFit.Diagnostics.CenterSampleIndex + offset)));
        double phaseError = Math.Abs(WrapPhase(measuredPhase - expectedPhase));

        Assert.True(expectedAmplitude > 1e-10, "The selected residual fixture must have a meaningful nonzero harmonic.");
        Assert.True(amplitudeError <= AmplitudeTolerance,
            $"w={windowSize}, f={frequency:R}: expected residual amplitude {expectedAmplitude:R}, measured {residualComponent.Amplitude:R}, absolute error {amplitudeError:R}.");
        Assert.True(phaseError <= PhaseToleranceRadians,
            $"w={windowSize}, f={frequency:R}: expected original-coordinate residual phase {expectedPhase:R}, measured {measuredPhase:R}, error {phaseError:R}.");
        _output.WriteLine(
            $"Residual w={windowSize}, N={OutputCount + offset}, f={frequency:R}: H=({responseReal:R},{responseImaginary:R}), 1-H=({residualResponseReal:R},{residualResponseImaginary:R}), expected amplitude={expectedAmplitude:R}, measured={residualComponent.Amplitude:R}, absolute error={amplitudeError:R}, relative error={amplitudeError / expectedAmplitude:R}, expected original-coordinate phase={expectedPhase:R}, measured={measuredPhase:R}, wrapped error={phaseError:R}, tolerances={AmplitudeTolerance:R}/{PhaseToleranceRadians:R}.");
    }

    [Fact]
    public void IdentityResidual_IsPositiveZeroAndHasNoPhaseAssertion()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(CreateTone(OutputCount, 7d / OutputCount, 1.6, 0.27));
        NumericResult<SmoothingResult> identity = new IdentitySmoother().Smooth(input, new NumericContext());

        Assert.True(identity.IsSuccess, identity.IsSuccess ? string.Empty : identity.ErrorMessage);
        Assert.All(identity.Value.ResidualSeries.Values,
            value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
        _output.WriteLine("Identity residual: expected and measured amplitude are zero; relative and phase errors are undefined.");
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

    private static (double Real, double Imaginary) ComplexSmaResponse(double frequency, int windowSize)
    {
        double factor = Math.Sin(Math.PI * windowSize * frequency)
            / (windowSize * Math.Sin(Math.PI * frequency));
        double angle = -Math.PI * frequency * (windowSize - 1);
        return (factor * Math.Cos(angle), factor * Math.Sin(angle));
    }

    private static double Hypot(double real, double imaginary) => Math.Sqrt((real * real) + (imaginary * imaginary));

    private static double WrapPhase(double phase) => Math.Atan2(Math.Sin(phase), Math.Cos(phase));
}
