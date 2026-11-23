using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Integration;

public sealed class HarmonicCandidateIntegrationTests
{
    private readonly SpectralEstimator _spectralEstimator = new();
    private readonly SpectralPeakDetector _peakDetector = new();
    private readonly HarmonicRegressor _harmonicRegressor = new();

    [Fact]
    public void Handoff_FitsSingleToneFromT1CandidateInCyclesPerSample()
    {
        const int sampleCount = 128;
        const int binIndex = 13;
        const double amplitude = 1.75;
        const double phase = -0.31;
        const double intercept = 0.4;
        double frequencyCyclesPerSample = (double)binIndex / sampleCount;
        SampledSeries original = CreateCenteredTone(
            sampleCount,
            frequencyCyclesPerSample,
            amplitude,
            phase,
            intercept);
        NumericContext context = new();

        SpectrumResult spectrum = _spectralEstimator.Estimate(
            original,
            WindowFunction.Create(sampleCount, WindowType.Rectangular, WindowConvention.Periodic),
            context).Value;
        PeakDetectionResult candidates = _peakDetector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1),
            context).Value;
        HarmonicFitOptions fitOptions = new(candidates.Peaks.Select(static peak => peak.FrequencyCyclesPerSample));

        HarmonicFitResult first = _harmonicRegressor.Fit(original, fitOptions, context).Value;
        HarmonicFitResult second = _harmonicRegressor.Fit(original, fitOptions, context).Value;

        SpectralPeak candidate = Assert.Single(candidates.Peaks);
        FittedHarmonicComponent component = Assert.Single(first.Components);
        Assert.Equal(binIndex, candidate.BinIndex);
        Assert.Equal(frequencyCyclesPerSample, component.FrequencyCyclesPerSample);
        Assert.Equal(amplitude, component.Amplitude, precision: 11);
        Assert.Equal(phase, component.PhaseRadians!.Value, precision: 11);
        Assert.Equal(intercept, first.InterceptAtCenter, precision: 11);
        Assert.Equal(first.ReconstructedSeries.Values, second.ReconstructedSeries.Values);
        Assert.Equal(first.ResidualSeries.Values, second.ResidualSeries.Values);
        Assert.Equal(first.ResidualRootMeanSquare, second.ResidualRootMeanSquare);
        Assert.Equal(original.Values, first.ReconstructedSeries.Values.Zip(first.ResidualSeries.Values, static (fitted, residual) => fitted + residual));
    }

    [Fact]
    public void Handoff_UsesWindowedDiscoveryButFitsOriginalTwoToneObservations()
    {
        const int sampleCount = 128;
        const double firstFrequency = 5d / sampleCount;
        const double secondFrequency = 23d / sampleCount;
        double[] originalValues = CreateCenteredTone(sampleCount, firstFrequency, 2, 0.23, 0.5).Values
            .Zip(CreateCenteredTone(sampleCount, secondFrequency, 0.75, -0.41, 0).Values, static (first, second) => first + second)
            .ToArray();
        SampledSeries original = SeriesFactory.CreateUniformSeries(originalValues, sampleInterval: 0.5, sampleIntervalUnit: "seconds");
        NumericContext context = new();
        WindowDefinition window = WindowFunction.Create(sampleCount, WindowType.Hann, WindowConvention.Periodic);
        WindowApplicationResult windowed = WindowFunction.Apply(original, window, context).Value;
        SpectrumResult spectrum = _spectralEstimator.Estimate(windowed, context).Value;
        PeakDetectionResult candidates = _peakDetector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(
                maximumCandidateCount: 2,
                minimumSeparation: 3,
                minimumSeparationUnit: PeakSeparationUnit.FftBins),
            context).Value;
        double[] candidateFrequencies = candidates.Peaks
            .Select(static peak => peak.FrequencyCyclesPerSample)
            .ToArray();
        HarmonicFitOptions fitOptions = new(candidateFrequencies);

        HarmonicFitResult firstFit = _harmonicRegressor.Fit(original, fitOptions, context).Value;
        HarmonicFitResult repeatedFit = _harmonicRegressor.Fit(original, fitOptions, context).Value;
        HarmonicFitResult incorrectlyWindowedFit = _harmonicRegressor.Fit(windowed.WindowedSeries, fitOptions, context).Value;

        Assert.Equal(new[] { 5, 23 }, candidates.Peaks.Select(static peak => peak.BinIndex).Order().ToArray());
        Assert.Equal(new[] { firstFrequency, secondFrequency }.Order().ToArray(), candidateFrequencies.Order().ToArray());
        Assert.Equal(2, firstFit.Components.Length);
        Assert.Equal(2, firstFit.Components.Single(component => component.FrequencyCyclesPerSample == firstFrequency).Amplitude, precision: 10);
        Assert.Equal(0.75, firstFit.Components.Single(component => component.FrequencyCyclesPerSample == secondFrequency).Amplitude, precision: 10);
        Assert.True(incorrectlyWindowedFit.Components.Single(component => component.FrequencyCyclesPerSample == firstFrequency).Amplitude < 1.2);
        Assert.True(incorrectlyWindowedFit.Components.Single(component => component.FrequencyCyclesPerSample == secondFrequency).Amplitude < 0.5);
        Assert.Equal(firstFit.ReconstructedSeries.Values, repeatedFit.ReconstructedSeries.Values);
        Assert.Equal(firstFit.ResidualSeries.Values, repeatedFit.ResidualSeries.Values);
        Assert.Equal(firstFit.ResidualRootMeanSquare, repeatedFit.ResidualRootMeanSquare);
        Assert.Equal(originalValues, original.Values);
        Assert.NotEqual(original.Values, windowed.WindowedSeries.Values);
    }

    [Fact]
    public void Handoff_KeepsOffBinCandidateFixedWithoutFrequencyRefinement()
    {
        const int sampleCount = 128;
        const int lowerBin = 13;
        const double fractionalBinOffset = 0.25;
        const double amplitude = 1.75;
        const double phase = -0.31;
        double trueFrequency = (lowerBin + fractionalBinOffset) / sampleCount;
        SampledSeries original = CreateCenteredTone(sampleCount, trueFrequency, amplitude, phase, 0.4);
        NumericContext context = new();
        SpectrumResult spectrum = _spectralEstimator.Estimate(
            original,
            WindowFunction.Create(sampleCount, WindowType.Rectangular, WindowConvention.Periodic),
            context).Value;
        PeakDetectionResult candidates = _peakDetector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1),
            context).Value;
        SpectralPeak candidate = Assert.Single(candidates.Peaks);

        HarmonicFitResult candidateFit = _harmonicRegressor.Fit(
            original,
            new HarmonicFitOptions([candidate.FrequencyCyclesPerSample]),
            context).Value;
        HarmonicFitResult trueFrequencyFit = _harmonicRegressor.Fit(
            original,
            new HarmonicFitOptions([trueFrequency]),
            context).Value;

        Assert.Equal(lowerBin, candidate.BinIndex);
        Assert.Equal((double)candidate.BinIndex / sampleCount, candidateFit.Components[0].FrequencyCyclesPerSample);
        Assert.NotEqual(trueFrequency, candidateFit.Components[0].FrequencyCyclesPerSample);
        Assert.Equal(amplitude, trueFrequencyFit.Components[0].Amplitude, precision: 11);
        Assert.Equal(phase, trueFrequencyFit.Components[0].PhaseRadians!.Value, precision: 11);
        Assert.True(candidateFit.ResidualRootMeanSquare > trueFrequencyFit.ResidualRootMeanSquare + 0.01);
    }

    [Fact]
    public void Handoff_RejectsDcAndNyquistCandidatesAsHarmonicFrequencies()
    {
        const int sampleCount = 32;
        NumericContext context = new();
        SampledSeries dcSignal = SeriesFactory.CreateUniformSeries(Enumerable.Repeat(2d, sampleCount).ToArray());
        SpectrumResult dcSpectrum = _spectralEstimator.Estimate(
            dcSignal,
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            context).Value;
        PeakDetectionResult dcCandidates = _peakDetector.DetectPeaks(
            dcSpectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1, includeDc: true),
            context).Value;
        Assert.Equal(0, Assert.Single(dcCandidates.Peaks).FrequencyCyclesPerSample);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicFitOptions(
            dcCandidates.Peaks.Select(static peak => peak.FrequencyCyclesPerSample)));

        double[] nyquistSamples = Enumerable.Range(0, sampleCount)
            .Select(static index => index % 2 == 0 ? 1d : -1d)
            .ToArray();
        SampledSeries nyquistSignal = SeriesFactory.CreateUniformSeries(nyquistSamples);
        SpectrumResult nyquistSpectrum = _spectralEstimator.Estimate(
            nyquistSignal,
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            context).Value;
        PeakDetectionResult nyquistCandidates = _peakDetector.DetectPeaks(
            nyquistSpectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1, includeNyquist: true),
            context).Value;
        Assert.Equal(0.5, Assert.Single(nyquistCandidates.Peaks).FrequencyCyclesPerSample);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicFitOptions(
            nyquistCandidates.Peaks.Select(static peak => peak.FrequencyCyclesPerSample)));
    }

    [Fact]
    public void Handoff_ReportsInsufficientSamplesForDiscoveredCandidatesAndTrend()
    {
        const int discoverySampleCount = 64;
        double[] firstTone = CreateCenteredTone(discoverySampleCount, 7d / discoverySampleCount, 1.2, 0.19, 0).Values.ToArray();
        double[] secondTone = CreateCenteredTone(discoverySampleCount, 19d / discoverySampleCount, 0.7, -0.37, 0).Values.ToArray();
        double[] discoveryValues = firstTone.Zip(secondTone, static (first, second) => first + second).ToArray();
        SampledSeries discoveryInput = SeriesFactory.CreateUniformSeries(discoveryValues);
        SampledSeries shortInput = SeriesFactory.CreateUniformSeries([0.1, -0.3, 0.7]);
        NumericContext context = new();
        SpectrumResult spectrum = _spectralEstimator.Estimate(
            discoveryInput,
            WindowFunction.Create(discoverySampleCount, WindowType.Rectangular),
            context).Value;
        PeakDetectionResult candidates = _peakDetector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 2),
            context).Value;
        HarmonicFitOptions options = new(
            candidates.Peaks.Select(static peak => peak.FrequencyCyclesPerSample),
            includeLinearTrend: true);

        NumericResult<HarmonicFitResult> fit = _harmonicRegressor.Fit(shortInput, options, context);

        Assert.Equal(2, candidates.Peaks.Length);
        Assert.False(fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.InsufficientSamples, fit.ErrorCode);
        Assert.Contains("at least 6 observations", fit.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static SampledSeries CreateCenteredTone(
        int sampleCount,
        double frequencyCyclesPerSample,
        double amplitude,
        double phase,
        double intercept)
    {
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => intercept + (amplitude * Math.Cos((2 * Math.PI * frequencyCyclesPerSample * (index - center)) + phase)))
            .ToArray();
        return SeriesFactory.CreateUniformSeries(values);
    }
}
