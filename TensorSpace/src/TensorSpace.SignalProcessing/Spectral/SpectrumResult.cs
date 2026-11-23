using System.Collections.Immutable;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Spectral;

public enum DftScalingConvention
{
    UnnormalizedForward = 0,
}

public sealed class SpectrumResult
{
    internal SpectrumResult(
        int sampleCount,
        double sampleInterval,
        string sampleIntervalUnit,
        double frequencyResolution,
        WindowDefinition window,
        ImmutableArray<SpectrumBin> bins)
    {
        SampleCount = sampleCount;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit;
        FrequencyResolution = frequencyResolution;
        ScalingConvention = DftScalingConvention.UnnormalizedForward;
        Window = window;
        Bins = bins;
    }

    public int SampleCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string FrequencyUnit => $"cycles per {SampleIntervalUnit}";

    public double FrequencyResolution { get; }

    public DftScalingConvention ScalingConvention { get; }

    public WindowDefinition Window { get; }

    public ImmutableArray<SpectrumBin> Bins { get; }
}
