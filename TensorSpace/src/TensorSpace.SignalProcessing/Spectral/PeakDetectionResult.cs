using System.Collections.Immutable;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Spectral;

public sealed class PeakDetectionResult
{
    internal PeakDetectionResult(SpectrumResult spectrum, PeakDetectionOptions options, ImmutableArray<SpectralPeak> peaks)
    {
        SampleCount = spectrum.SampleCount;
        SampleInterval = spectrum.SampleInterval;
        SampleIntervalUnit = spectrum.SampleIntervalUnit;
        FrequencyUnit = spectrum.FrequencyUnit;
        FrequencyResolution = spectrum.FrequencyResolution;
        ScalingConvention = spectrum.ScalingConvention;
        WindowType = spectrum.Window.Type;
        WindowConvention = spectrum.Window.Convention;
        Options = options;
        Peaks = peaks;
    }

    public int SampleCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string FrequencyUnit { get; }

    public double FrequencyResolution { get; }

    public DftScalingConvention ScalingConvention { get; }

    public WindowType WindowType { get; }

    public WindowConvention WindowConvention { get; }

    public PeakDetectionOptions Options { get; }

    public ImmutableArray<SpectralPeak> Peaks { get; }
}
