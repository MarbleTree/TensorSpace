using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicFitResult
{
    internal HarmonicFitResult(
        HarmonicFitOptions options,
        double interceptAtCenter,
        double? linearTrendSlopePerSample,
        ImmutableArray<FittedHarmonicComponent> components,
        HarmonicFitDiagnostics diagnostics)
    {
        Options = options;
        InterceptAtCenter = interceptAtCenter;
        LinearTrendSlopePerSample = linearTrendSlopePerSample;
        Components = components;
        Diagnostics = diagnostics;
    }

    public HarmonicFitOptions Options { get; }

    public double InterceptAtCenter { get; }

    public double? LinearTrendSlopePerSample { get; }

    public ImmutableArray<FittedHarmonicComponent> Components { get; }

    public HarmonicFitDiagnostics Diagnostics { get; }
}
