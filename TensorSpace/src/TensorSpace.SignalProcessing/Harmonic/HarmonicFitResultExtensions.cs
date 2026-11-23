using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Harmonic;

public static class HarmonicFitResultExtensions
{
    public static HarmonicModelSnapshot ToModelSnapshot(this HarmonicFitResult fitResult)
    {
        ArgumentNullException.ThrowIfNull(fitResult);

        HarmonicFitDiagnostics diagnostics = fitResult.Diagnostics;
        SampledSeries reconstructedSeries = fitResult.ReconstructedSeries;
        if (reconstructedSeries.Axis.Kind != TimeAxisKind.Uniform
            || !reconstructedSeries.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null)
        {
            throw new InvalidOperationException("A harmonic fit snapshot requires the fit's uniform sampling metadata.");
        }

        if (reconstructedSeries.Count != diagnostics.SampleCount
            || sampleInterval != diagnostics.SampleInterval
            || !string.Equals(sampleIntervalUnit, diagnostics.SampleIntervalUnit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The fit result's reconstructed axis is inconsistent with its diagnostics.");
        }

        HarmonicModelComponent[] components = new HarmonicModelComponent[fitResult.Components.Length];
        for (int i = 0; i < components.Length; i++)
        {
            FittedHarmonicComponent component = fitResult.Components[i];
            components[i] = new HarmonicModelComponent(
                component.FrequencyCyclesPerSample,
                component.CosineCoefficient,
                component.SineCoefficient);
        }

        HarmonicModelParameters parameters = new(
            diagnostics.SampleCount,
            diagnostics.CenterSampleIndex,
            diagnostics.SampleInterval,
            diagnostics.SampleIntervalUnit,
            reconstructedSeries.ValueUnit,
            fitResult.InterceptAtCenter,
            fitResult.LinearTrendSlopePerSample,
            components);

        HarmonicFitProvenance provenance = new(
            diagnostics.AlgorithmDescriptor,
            diagnostics.SampleCount,
            diagnostics.SampleInterval,
            diagnostics.SampleIntervalUnit,
            diagnostics.CenterSampleIndex,
            diagnostics.ParameterCount,
            diagnostics.NumericalRank,
            diagnostics.RankTolerance,
            diagnostics.ConditionNumber,
            diagnostics.IllConditioningPolicy,
            diagnostics.SolverName,
            diagnostics.SolverVersion,
            diagnostics.Warnings);

        return new HarmonicModelSnapshot(HarmonicModelDescriptor.Current, parameters, provenance);
    }
}
