using TensorSpace.Core.Data;
using TensorSpace.SignalProcessing.Diagnostics;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Pipeline;

public sealed class SignalProcessingPipelineResult
{
    internal SignalProcessingPipelineResult(
        SampledSeries preprocessedSeries,
        MeanRemovalResult? meanRemoval,
        LinearDetrendResult? linearDetrend,
        WindowApplicationResult windowApplication,
        SpectrumResult spectrum,
        PeakDetectionResult peakDetection,
        SignalProcessingDiagnostics diagnostics)
    {
        PreprocessedSeries = preprocessedSeries;
        MeanRemoval = meanRemoval;
        LinearDetrend = linearDetrend;
        WindowApplication = windowApplication;
        Spectrum = spectrum;
        PeakDetection = peakDetection;
        Diagnostics = diagnostics;
    }

    public SampledSeries PreprocessedSeries { get; }

    public MeanRemovalResult? MeanRemoval { get; }

    public LinearDetrendResult? LinearDetrend { get; }

    public WindowApplicationResult WindowApplication { get; }

    public SpectrumResult Spectrum { get; }

    public PeakDetectionResult PeakDetection { get; }

    public SignalProcessingDiagnostics Diagnostics { get; }
}
