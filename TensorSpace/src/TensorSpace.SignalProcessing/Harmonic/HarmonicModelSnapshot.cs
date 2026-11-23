namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicModelSnapshot
{
    public HarmonicModelSnapshot(
        HarmonicModelDescriptor descriptor,
        HarmonicModelParameters parameters,
        HarmonicFitProvenance? fitProvenance = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(parameters);

        if (fitProvenance is not null)
        {
            ValidateProvenance(parameters, fitProvenance);
        }

        Descriptor = descriptor;
        Parameters = parameters;
        FitProvenance = fitProvenance;
    }

    public HarmonicModelDescriptor Descriptor { get; }

    public HarmonicModelParameters Parameters { get; }

    public HarmonicFitProvenance? FitProvenance { get; }

    private static void ValidateProvenance(HarmonicModelParameters parameters, HarmonicFitProvenance provenance)
    {
        if (provenance.SampleCount != parameters.TrainingSampleCount
            || provenance.CenterSampleIndex != parameters.CenterSampleIndex
            || provenance.SampleInterval != parameters.SampleInterval
            || !string.Equals(provenance.SampleIntervalUnit, parameters.SampleIntervalUnit, StringComparison.Ordinal))
        {
            throw new ArgumentException("Fit provenance sample metadata must match the model parameters.", nameof(provenance));
        }

        int parameterCount = checked(1 + (parameters.LinearTrendSlopePerSample.HasValue ? 1 : 0) + (2 * parameters.Harmonics.Length));
        if (provenance.ParameterCount != parameterCount || provenance.NumericalRank != parameterCount)
        {
            throw new ArgumentException("Fit provenance rank and parameter count must match the model parameters.", nameof(provenance));
        }
    }
}
