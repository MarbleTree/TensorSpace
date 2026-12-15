using System.Collections.Immutable;
using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicFitResult
{
    internal HarmonicFitResult(
        HarmonicFitOptions options,
        double interceptAtCenter,
        double? linearTrendSlopePerSample,
        ImmutableArray<FittedHarmonicComponent> components,
        SampledSeries reconstructedSeries,
        SampledSeries residualSeries,
        double residualRootMeanSquare,
        int residualDegreesOfFreedom,
        HarmonicFitDiagnostics diagnostics,
        HarmonicSolverDiagnostics? solverDiagnostics = null,
        SampledSeries? sourceSeries = null)
    {
        Options = options;
        InterceptAtCenter = interceptAtCenter;
        LinearTrendSlopePerSample = linearTrendSlopePerSample;
        Components = components;
        ReconstructedSeries = reconstructedSeries;
        ResidualSeries = residualSeries;
        ResidualRootMeanSquare = residualRootMeanSquare;
        ResidualDegreesOfFreedom = residualDegreesOfFreedom;
        Diagnostics = diagnostics;
        SolverDiagnostics = solverDiagnostics;
        SourceSeries = sourceSeries;
    }

    public HarmonicFitOptions Options { get; }

    public double InterceptAtCenter { get; }

    public double? LinearTrendSlopePerSample { get; }

    public ImmutableArray<FittedHarmonicComponent> Components { get; }

    public SampledSeries ReconstructedSeries { get; }

    public SampledSeries ResidualSeries { get; }

    public double ResidualRootMeanSquare { get; }

    public int ResidualDegreesOfFreedom { get; }

    public HarmonicFitDiagnostics Diagnostics { get; }

    public HarmonicSolverDiagnostics? SolverDiagnostics { get; }

    // T2.6.2 (Q2): the immutable SampledSeries instance the fit actually consumed,
    // retained by reference only (no observation-array copy) when the opt-in
    // HarmonicFitOptions.RetainSourceSeries control is set; null otherwise. The
    // reference is in-memory only: it is never projected into HarmonicFitProvenance,
    // HarmonicModelSnapshot or any T3 JSON schema. Holding it extends the source
    // object's live lifetime for as long as this result is reachable, retaining at
    // least 8N bytes of observation payload plus the series object and its axis
    // metadata; that cost is a lifetime obligation, not operation allocation.
    public SampledSeries? SourceSeries { get; }
}
