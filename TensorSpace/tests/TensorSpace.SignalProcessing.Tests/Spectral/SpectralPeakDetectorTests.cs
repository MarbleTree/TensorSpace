using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Spectral;

public class SpectralPeakDetectorTests
{
    private readonly SpectralPeakDetector _detector = new();

    [Fact]
    public void DetectPeaks_FindsSingleBinCenteredCosine()
    {
        const int sampleCount = 64;
        const int expectedBin = 7;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = 2.5 * Math.Cos(2 * Math.PI * expectedBin * n / sampleCount);
        }

        SpectrumResult spectrum = CreateSpectrum(samples, sampleInterval: 0.5, sampleIntervalUnit: "seconds");
        NumericResult<PeakDetectionResult> result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1),
            new NumericContext());

        Assert.True(result.IsSuccess);
        SpectralPeak peak = Assert.Single(result.Value.Peaks);
        Assert.Equal(expectedBin, peak.BinIndex);
        Assert.Equal(2.5, peak.OneSidedAmplitude, precision: 12);
        Assert.Equal(expectedBin / (sampleCount * 0.5), peak.Frequency, precision: 14);
        Assert.Equal("cycles per seconds", result.Value.FrequencyUnit);
        Assert.Equal(sampleCount, result.Value.SampleCount);
    }

    [Fact]
    public void DetectPeaks_RanksTwoSeparatedFrequenciesByAmplitude()
    {
        const int sampleCount = 128;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = 2 * Math.Cos(2 * Math.PI * 5 * n / sampleCount)
                + 0.75 * Math.Cos(2 * Math.PI * 31 * n / sampleCount);
        }

        SpectrumResult spectrum = CreateSpectrum(samples);
        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 2),
            new NumericContext()).Value;

        Assert.Collection(result.Peaks,
            peak =>
            {
                Assert.Equal(5, peak.BinIndex);
                Assert.Equal(2, peak.OneSidedAmplitude, precision: 12);
                Assert.True(peak.OneSidedPowerSpectralDensity > 0);
            },
            peak =>
            {
                Assert.Equal(31, peak.BinIndex);
                Assert.Equal(0.75, peak.OneSidedAmplitude, precision: 12);
            });
    }

    [Fact]
    public void DetectPeaks_EqualRankedPeaksPreferLowerBinDeterministically()
    {
        SpectrumResult spectrum = CreateSyntheticSpectrum(16, [0, 0, 3, 0, 0, 3, 0, 0, 0]);

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 2),
            new NumericContext()).Value;

        Assert.Equal(new[] { 2, 5 }, result.Peaks.Select(static peak => peak.BinIndex));
        Assert.Equal(result.Peaks[0].RankingValue, result.Peaks[1].RankingValue);
    }

    [Fact]
    public void DetectPeaks_CollapsesAdjacentEqualPlateauAndRejectsLowerAdjacentCompetingBin()
    {
        SpectrumResult plateauSpectrum = CreateSyntheticSpectrum(16, [0, 0, 3, 3, 0, 0, 0, 0, 0]);
        PeakDetectionResult plateau = _detector.DetectPeaks(
            plateauSpectrum,
            new PeakDetectionOptions(maximumCandidateCount: 4),
            new NumericContext()).Value;
        Assert.Equal(new[] { 2 }, plateau.Peaks.Select(static peak => peak.BinIndex));

        SpectrumResult competingSpectrum = CreateSyntheticSpectrum(16, [0, 0, 4, 2, 0, 0, 0, 0, 0]);
        PeakDetectionResult competing = _detector.DetectPeaks(
            competingSpectrum,
            new PeakDetectionOptions(maximumCandidateCount: 4),
            new NumericContext()).Value;
        Assert.Equal(new[] { 2 }, competing.Peaks.Select(static peak => peak.BinIndex));
    }

    [Fact]
    public void DetectPeaks_AppliesInclusiveFrequencyRange()
    {
        const int sampleCount = 32;
        double resolution = 1d / sampleCount;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount,
            [0, 0, 2, 0, 0, 3, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0]);

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(minimumFrequency: 2 * resolution, maximumFrequency: 5 * resolution),
            new NumericContext()).Value;

        Assert.Equal(new[] { 5, 2 }, result.Peaks.Select(static peak => peak.BinIndex));
    }

    [Fact]
    public void DetectPeaks_AppliesMinimumSeparationInBinsAndPhysicalFrequency()
    {
        const int sampleCount = 32;
        double resolution = 1d / sampleCount;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount,
            [0, 0, 4, 0, 2, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0]);

        PeakDetectionResult byBins = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(minimumSeparation: 3, maximumCandidateCount: 4),
            new NumericContext()).Value;
        PeakDetectionResult byFrequency = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(
                minimumSeparation: 3 * resolution,
                minimumSeparationUnit: PeakSeparationUnit.Frequency,
                maximumCandidateCount: 4),
            new NumericContext()).Value;

        Assert.Equal(new[] { 2, 8 }, byBins.Peaks.Select(static peak => peak.BinIndex));
        Assert.Equal(new[] { 2, 8 }, byFrequency.Peaks.Select(static peak => peak.BinIndex));
    }

    [Fact]
    public void DetectPeaks_AcceptsPhysicalFrequencySeparationExactlyAtBoundary()
    {
        const int sampleCount = 32;
        double resolution = 1d / sampleCount;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount,
            [0, 0, 4, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(
                minimumSeparation: 2 * resolution,
                minimumSeparationUnit: PeakSeparationUnit.Frequency,
                maximumCandidateCount: 2),
            new NumericContext()).Value;

        Assert.Equal(new[] { 2, 4 }, result.Peaks.Select(static peak => peak.BinIndex));
    }

    [Fact]
    public void DetectPeaks_FiltersPlateauUsingLowestIndexRepresentative()
    {
        const int sampleCount = 16;
        double resolution = 1d / sampleCount;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount, [0, 0, 0, 5, 5, 0, 0, 0, 0]);

        NumericResult<PeakDetectionResult> result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(minimumFrequency: 4 * resolution, maximumFrequency: 4 * resolution),
            new NumericContext());

        Assert.Empty(result.Value.Peaks);
        Assert.Equal(PeakDetectionErrorCodes.NoCandidatesWarning, Assert.Single(result.Warnings).Code);
    }

    [Fact]
    public void DetectPeaks_IncludesDcAndNyquistOnlyWhenConfigured()
    {
        SpectrumResult dcSpectrum = CreateSyntheticSpectrum(8, [5, 0, 0, 0, 0]);
        SpectrumResult nyquistSpectrum = CreateSyntheticSpectrum(8, [0, 0, 0, 0, 5]);

        PeakDetectionResult dcExcluded = _detector.DetectPeaks(dcSpectrum, new PeakDetectionOptions(), new NumericContext()).Value;
        PeakDetectionResult dcIncluded = _detector.DetectPeaks(dcSpectrum, new PeakDetectionOptions(includeDc: true), new NumericContext()).Value;
        PeakDetectionResult nyquistExcluded = _detector.DetectPeaks(nyquistSpectrum, new PeakDetectionOptions(includeNyquist: false), new NumericContext()).Value;
        PeakDetectionResult nyquistIncluded = _detector.DetectPeaks(nyquistSpectrum, new PeakDetectionOptions(includeNyquist: true), new NumericContext()).Value;

        Assert.Empty(dcExcluded.Peaks);
        Assert.Equal(PeakDetectionErrorCodes.NoCandidatesWarning, Assert.Single(_detector.DetectPeaks(dcSpectrum, new PeakDetectionOptions(), new NumericContext()).Warnings).Code);
        Assert.Equal(new[] { 0 }, dcIncluded.Peaks.Select(static peak => peak.BinIndex));
        Assert.Empty(nyquistExcluded.Peaks);
        Assert.Equal(new[] { 4 }, nyquistIncluded.Peaks.Select(static peak => peak.BinIndex));
    }

    [Fact]
    public void DetectPeaks_HandlesFlatZeroAndShortSpectraExplicitly()
    {
        NumericResult<PeakDetectionResult> flat = _detector.DetectPeaks(
            CreateSyntheticSpectrum(8, [2, 2, 2, 2, 2]),
            new PeakDetectionOptions(includeDc: true, includeNyquist: true),
            new NumericContext());
        NumericResult<PeakDetectionResult> zero = _detector.DetectPeaks(
            CreateSyntheticSpectrum(8, [0, 0, 0, 0, 0]),
            new PeakDetectionOptions(includeDc: true, includeNyquist: true),
            new NumericContext());
        NumericResult<PeakDetectionResult> singleBin = _detector.DetectPeaks(
            CreateSyntheticSpectrum(1, [2]),
            new PeakDetectionOptions(includeDc: true),
            new NumericContext());
        NumericResult<PeakDetectionResult> singletonExcluded = _detector.DetectPeaks(
            CreateSyntheticSpectrum(1, [2]),
            new PeakDetectionOptions(),
            new NumericContext());

        Assert.Empty(flat.Value.Peaks);
        Assert.Equal(PeakDetectionErrorCodes.FlatSpectrumWarning, Assert.Single(flat.Warnings).Code);
        Assert.Empty(zero.Value.Peaks);
        Assert.Equal(PeakDetectionErrorCodes.ZeroSpectrumWarning, Assert.Single(zero.Warnings).Code);
        Assert.Equal(new[] { 0 }, singleBin.Value.Peaks.Select(static peak => peak.BinIndex));
        Assert.Empty(singletonExcluded.Value.Peaks);
        Assert.Equal(PeakDetectionErrorCodes.NoCandidatesWarning, Assert.Single(singletonExcluded.Warnings).Code);
    }

    [Theory]
    [InlineData(7, 2)]
    [InlineData(8, 3)]
    public void DetectPeaks_HandlesOddAndEvenSpectrumLengths(int sampleCount, int bin)
    {
        double[] amplitudes = new double[(sampleCount / 2) + 1];
        amplitudes[bin] = 1.5;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount, amplitudes);

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1),
            new NumericContext()).Value;

        Assert.Equal(bin, Assert.Single(result.Peaks).BinIndex);
        Assert.Equal((double)bin / sampleCount, result.Peaks[0].FrequencyCyclesPerSample, precision: 14);
    }

    [Fact]
    public void DetectPeaks_CanRankByPowerSpectralDensityExplicitly()
    {
        SpectrumResult spectrum = CreateSyntheticSpectrum(
            16,
            [0, 0, 2, 0, 0, 3, 0, 0, 0],
            [0, 0, 100, 0, 0, 1, 0, 0, 0]);

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 1, rankingMetric: PeakRankingMetric.OneSidedPowerSpectralDensity),
            new NumericContext()).Value;

        Assert.Equal(2, Assert.Single(result.Peaks).BinIndex);
        Assert.Equal(PeakRankingMetric.OneSidedPowerSpectralDensity, result.Peaks[0].RankingMetric);
        Assert.Equal(100, result.Peaks[0].RankingValue);
    }

    [Fact]
    public void DetectPeaks_EnforcesCandidateLimitAndPreservesSpectrum()
    {
        double[] amplitudes = [0, 1, 0, 4, 0, 2, 0, 3, 0];
        SpectrumResult spectrum = CreateSyntheticSpectrum(16, amplitudes);
        SpectrumBin[] originalBins = spectrum.Bins.ToArray();

        PeakDetectionResult result = _detector.DetectPeaks(
            spectrum,
            new PeakDetectionOptions(maximumCandidateCount: 2),
            new NumericContext()).Value;

        Assert.Equal(new[] { 3, 7 }, result.Peaks.Select(static peak => peak.BinIndex));
        Assert.True(spectrum.Bins.SequenceEqual(originalBins));
        Assert.Equal(spectrum.SampleCount, result.SampleCount);
        Assert.Equal(spectrum.FrequencyResolution, result.FrequencyResolution);
        Assert.Equal(spectrum.Window.Type, result.WindowType);
        Assert.Equal(spectrum.Window.Convention, result.WindowConvention);
        Assert.Equal(PeakRankingMetric.OneSidedAmplitude, result.Options.RankingMetric);
    }

    [Fact]
    public void PeakDetectionOptions_RejectInvalidConfigurations()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumFrequency: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumFrequency: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(maximumFrequency: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumFrequency: 3, maximumFrequency: 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(maximumCandidateCount: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumSeparation: -0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumSeparation: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(minimumSeparationUnit: (PeakSeparationUnit)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeakDetectionOptions(rankingMetric: (PeakRankingMetric)99));
    }

    [Fact]
    public void DetectPeaks_RejectsMalformedSpectrum()
    {
        SpectrumResult malformed = new(
            sampleCount: 8,
            sampleInterval: 1,
            sampleIntervalUnit: "seconds",
            frequencyResolution: 1d / 8,
            window: WindowFunction.Create(8, WindowType.Rectangular),
            bins: ImmutableArray.Create(new SpectrumBin(1, 0.25, 0.25, 0, 0, 0, 1, 1)));

        NumericResult<PeakDetectionResult> result = _detector.DetectPeaks(
            malformed,
            PeakDetectionOptions.Default,
            new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PeakDetectionErrorCodes.InvalidSpectrum, result.ErrorCode);
    }

    [Fact]
    public void DetectPeaks_RejectsFrequencyResolutionInconsistentWithSampleInterval()
    {
        SpectrumResult malformed = CreateSyntheticSpectrum(
            8,
            [0, 0, 2, 0, 0],
            frequencyResolutionOverride: 0.25);

        NumericResult<PeakDetectionResult> result = _detector.DetectPeaks(
            malformed,
            PeakDetectionOptions.Default,
            new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PeakDetectionErrorCodes.InvalidSpectrum, result.ErrorCode);
    }

    [Fact]
    public void DetectPeaks_RespectsIterationCancellationAndTimeBudgets()
    {
        SpectrumResult spectrum = CreateSyntheticSpectrum(8, [0, 0, 2, 0, 0]);
        PeakDetectionOptions options = new();
        NumericContext exactBudget = new(budget: new NumericBudget(35, 32, null));
        NumericContext insufficientBudget = new(budget: new NumericBudget(34, 32, null));
        NumericContext timeBudget = new(budget: new NumericBudget(100, 32, TimeSpan.FromTicks(1)));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.True(_detector.DetectPeaks(spectrum, options, exactBudget).IsSuccess);
        NumericResult<PeakDetectionResult> tooFewIterations = _detector.DetectPeaks(spectrum, options, insufficientBudget);
        Assert.False(tooFewIterations.IsSuccess);
        Assert.Equal(PeakDetectionErrorCodes.ResourceBudgetExceeded, tooFewIterations.ErrorCode);
        Assert.Equal(PeakDetectionErrorCodes.CancellationRequested,
            _detector.DetectPeaks(spectrum, options, new NumericContext(cancellationToken: cancellation.Token)).ErrorCode);
        Assert.Equal(PeakDetectionErrorCodes.TimeBudgetExceeded,
            _detector.DetectPeaks(spectrum, options, timeBudget).ErrorCode);
    }

    [Fact]
    public void DetectPeaks_EnforcesMemoryBudget()
    {
        const int sampleCount = 12_000;
        SpectrumResult spectrum = CreateSyntheticSpectrum(sampleCount, new double[(sampleCount / 2) + 1]);
        NumericContext context = new(budget: new NumericBudget(200_000, 1, null));

        NumericResult<PeakDetectionResult> result = _detector.DetectPeaks(spectrum, new PeakDetectionOptions(), context);

        Assert.False(result.IsSuccess);
        Assert.Equal(PeakDetectionErrorCodes.ResourceBudgetExceeded, result.ErrorCode);
    }

    private static SpectrumResult CreateSpectrum(double[] samples, double sampleInterval = 1, string sampleIntervalUnit = "sample")
    {
        int sampleCount = samples.Length;
        WindowDefinition window = WindowFunction.Create(sampleCount, WindowType.Rectangular);
        return new SpectralEstimator().Estimate(
            new TensorSpace.Core.Data.SampledSeries(
                samples,
                TensorSpace.Core.Data.TimeAxis.CreateUniform(sampleCount, sampleInterval, sampleIntervalUnit),
                "unit"),
            window,
            new NumericContext()).Value;
    }

    private static SpectrumResult CreateSyntheticSpectrum(
        int sampleCount,
        double[] amplitudes,
        double[]? psd = null,
        double sampleInterval = 1,
        string sampleIntervalUnit = "seconds",
        double? frequencyResolutionOverride = null)
    {
        if (amplitudes.Length != (sampleCount / 2) + 1)
        {
            throw new ArgumentException("Amplitude count must match one-sided spectrum size.", nameof(amplitudes));
        }

        double frequencyResolution = frequencyResolutionOverride ?? 1 / (sampleCount * sampleInterval);
        ImmutableArray<SpectrumBin>.Builder bins = ImmutableArray.CreateBuilder<SpectrumBin>(amplitudes.Length);
        for (int i = 0; i < amplitudes.Length; i++)
        {
            double power = psd is null ? amplitudes[i] * amplitudes[i] : psd[i];
            bins.Add(new SpectrumBin(
                i,
                (double)i / sampleCount,
                i * frequencyResolution,
                0,
                0,
                0,
                amplitudes[i],
                power));
        }

        return new SpectrumResult(
            sampleCount,
            sampleInterval,
            sampleIntervalUnit,
            frequencyResolution,
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            bins.MoveToImmutable());
    }
}
