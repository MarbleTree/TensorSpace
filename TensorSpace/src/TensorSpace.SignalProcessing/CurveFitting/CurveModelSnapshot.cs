namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveModelSnapshot
{
    public CurveModelSnapshot(
        CurveModelDescriptor descriptor,
        CurveModelParameters parameters,
        CurveFitProvenance? fitProvenance = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(parameters);

        if (parameters.TrainingSampleCount < 2)
        {
            throw new ArgumentException("A degree-one curve model requires at least two training observations.", nameof(parameters));
        }

        if (fitProvenance is not null)
        {
            ValidateProvenance(parameters, fitProvenance);
        }

        Descriptor = descriptor;
        Parameters = parameters;
        FitProvenance = fitProvenance;
    }

    public CurveModelDescriptor Descriptor { get; }

    public CurveModelParameters Parameters { get; }

    public CurveFitProvenance? FitProvenance { get; }

    private static void ValidateProvenance(CurveModelParameters parameters, CurveFitProvenance provenance)
    {
        if (provenance.SampleCount != parameters.TrainingSampleCount)
        {
            throw new ArgumentException("Fit provenance sample count must match the model parameters.", nameof(provenance));
        }

        if (provenance.ParameterCount != parameters.Coefficients.Length || provenance.NumericalRank != parameters.Coefficients.Length)
        {
            throw new ArgumentException("Fit provenance rank and parameter count must match the model parameters.", nameof(provenance));
        }
    }
}
