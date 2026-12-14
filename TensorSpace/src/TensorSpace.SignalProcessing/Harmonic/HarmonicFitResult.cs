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
        HarmonicSolverDiagnostics? solverDiagnostics = null)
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
}
