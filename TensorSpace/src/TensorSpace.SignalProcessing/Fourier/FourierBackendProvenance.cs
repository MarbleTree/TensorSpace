namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierBackendProvenance
{
    internal FourierBackendProvenance(FourierBackendPath backendPath, int internalTransformLength)
    {
        if (!Enum.IsDefined(backendPath))
        {
            throw new ArgumentOutOfRangeException(nameof(backendPath), backendPath, "Unsupported backend path.");
        }

        if (internalTransformLength < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(internalTransformLength), internalTransformLength, "Internal transform length must be greater than or equal to one.");
        }

        BackendPath = backendPath;
        InternalTransformLength = internalTransformLength;
    }

    public const string ProviderName = "ManagedFourierTransformProvider";

    public const string ProviderSource = "private-instance";

    public const string DependencyVersion = "MathNet.Numerics 5.0.0";

    public const string ScalingRequested = "NoScaling";

    public FourierBackendPath BackendPath { get; }

    public int InternalTransformLength { get; }
}
