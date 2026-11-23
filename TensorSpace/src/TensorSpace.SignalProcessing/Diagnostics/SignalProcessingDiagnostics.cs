using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Pipeline;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Diagnostics;

public sealed class SignalProcessingDiagnostics
{
    internal SignalProcessingDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        SignalProcessingPipelineOptions options,
        SpectrumResult spectrum,
        PeakDetectionResult peakDetection,
        double? removedMean,
        double? trendIntercept,
        double? trendSlope,
        double? preprocessingResidualRootMeanSquare,
        ImmutableArray<NumericWarning> warnings)
    {
        AlgorithmDescriptor = algorithmDescriptor;
        Options = options;
        SampleCount = spectrum.SampleCount;
        SampleInterval = spectrum.SampleInterval;
        SampleIntervalUnit = spectrum.SampleIntervalUnit;
        FrequencyUnit = spectrum.FrequencyUnit;
        PreprocessingMethod = options.PreprocessingMethod;
        RemovedMean = removedMean;
        TrendIntercept = trendIntercept;
        TrendSlope = trendSlope;
        PreprocessingResidualRootMeanSquare = preprocessingResidualRootMeanSquare;
        WindowType = spectrum.Window.Type;
        WindowConvention = spectrum.Window.Convention;
        WindowCoherentGain = spectrum.Window.CoherentGain;
        WindowEnergy = spectrum.Window.Energy;
        FftScalingConvention = spectrum.ScalingConvention;
        FrequencyResolution = spectrum.FrequencyResolution;
        PeakDetectionOptions = options.PeakDetectionOptions;
        SelectedPeaks = peakDetection.Peaks;
        Warnings = warnings;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public SignalProcessingPipelineOptions Options { get; }

    public int SampleCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string FrequencyUnit { get; }

    public SignalPreprocessingMethod PreprocessingMethod { get; }

    public double? RemovedMean { get; }

    public double? TrendIntercept { get; }

    public double? TrendSlope { get; }

    public double? PreprocessingResidualRootMeanSquare { get; }

    public WindowType WindowType { get; }

    public WindowConvention WindowConvention { get; }

    public double WindowCoherentGain { get; }

    public double WindowEnergy { get; }

    public DftScalingConvention FftScalingConvention { get; }

    public double FrequencyResolution { get; }

    public PeakDetectionOptions PeakDetectionOptions { get; }

    public ImmutableArray<SpectralPeak> SelectedPeaks { get; }

    public ImmutableArray<NumericWarning> Warnings { get; }
}
