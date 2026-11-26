using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public sealed class SpectrumDescriptionDiagnostics
{
    internal SpectrumDescriptionDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        int sampleCount,
        int binCount,
        int bandCount,
        double sampleInterval,
        string sampleIntervalUnit,
        double frequencyResolution,
        SpectrumMetricSelection metrics,
        bool isZeroSpectrum,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        AlgorithmDescriptor = algorithmDescriptor;
        SampleCount = sampleCount;
        BinCount = binCount;
        BandCount = bandCount;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit;
        FrequencyResolution = frequencyResolution;
        Metrics = metrics;
        IsZeroSpectrum = isZeroSpectrum;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int SampleCount { get; }

    public int BinCount { get; }

    public int BandCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public double FrequencyResolution { get; }

    public SpectrumMetricSelection Metrics { get; }

    public bool IsZeroSpectrum { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
