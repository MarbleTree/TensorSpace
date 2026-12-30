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

        // T7.2 P-4: the training sample count must satisfy the same N >= max(2, p) contract the fit
        // enforces, so degree zero admits N >= 2 and degree d admits N >= d + 1.
        if (parameters.TrainingSampleCount < Math.Max(2, parameters.Degree + 1))
        {
            throw new ArgumentException(
                "A curve model requires at least max(2, degree + 1) training observations.",
                nameof(parameters));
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
