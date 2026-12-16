using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Metadata;
namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierTransformResult
{
    internal FourierTransformResult(
        int length,
        FourierDirection direction,
        FourierNormalization normalization,
        double scaleFactor,
        ImmutableArray<Complex> coefficient,
        FourierBackendPath backendPath,
        int internalTransformLength,
        FourierBackendProvenance backend,
        AlgorithmDescriptor algorithm)
    {
        // F39: the supported length, the backend path and the internal transform length are validated with the
        // same allocation-free planning helper the production transform uses, so an internally constructed
        // record cannot disagree with the plan that produced it.
        FourierTransformPlan plan = FourierTransformPlan.Create(length);
        if (plan.Status != FourierPlanStatus.Eligible)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Transform length must be a supported transform length.");
        }

        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unsupported transform direction.");
        }

        if (!Enum.IsDefined(normalization))
        {
            throw new ArgumentOutOfRangeException(nameof(normalization), normalization, "Unsupported normalization.");
        }

        if (!double.IsFinite(scaleFactor) || scaleFactor <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleFactor), scaleFactor, "Scale factor must be finite and greater than zero.");
        }

        if (scaleFactor != FourierNormalizationScale.ScaleFactor(normalization, direction, length))
        {
            throw new ArgumentOutOfRangeException(nameof(scaleFactor), scaleFactor, "Scale factor must be the factor implied by the normalization, direction and length.");
        }

        if (coefficient.Length != length)
        {
            throw new ArgumentOutOfRangeException(nameof(coefficient), coefficient.Length, "Coefficient count must equal the transform length.");
        }

        if (!Enum.IsDefined(backendPath))
        {
            throw new ArgumentOutOfRangeException(nameof(backendPath), backendPath, "Unsupported backend path.");
        }

        if (plan.BackendPath != backendPath)
        {
            throw new ArgumentOutOfRangeException(nameof(backendPath), backendPath, "Backend path must be the path the planning helper selects for the transform length.");
        }

        if (plan.InternalTransformLength != internalTransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(internalTransformLength), internalTransformLength, "Internal transform length must be the length the planning helper selects for the transform length.");
        }

        ArgumentNullException.ThrowIfNull(backend);
        if (backend.BackendPath != backendPath || backend.InternalTransformLength != internalTransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(backend), backend, "Backend provenance must agree with the reported backend path and internal transform length.");
        }

        ArgumentNullException.ThrowIfNull(algorithm);
        AlgorithmDescriptor expectedAlgorithm = direction == FourierDirection.Forward
            ? FourierAlgorithmDescriptors.Forward
            : FourierAlgorithmDescriptors.Inverse;
        // T6.3: ForwardReal publishes this same full complex result type with its own registered descriptor
        // (T6-FOURIER-CONTRACTS.md section 11), so the Forward direction accepts either registered forward
        // descriptor; the Inverse direction keeps its single registered descriptor.
        AlgorithmDescriptor alternateAlgorithm = direction == FourierDirection.Forward
            ? FourierAlgorithmDescriptors.RealForward
            : expectedAlgorithm;
        if (!AlgorithmDescriptorMatches(algorithm, expectedAlgorithm)
            && !AlgorithmDescriptorMatches(algorithm, alternateAlgorithm))
        {
            throw new ArgumentOutOfRangeException(
                nameof(algorithm),
                algorithm,
                "The algorithm descriptor must match the complete descriptor registered for the transform direction.");
        }

        Length = length;
        Direction = direction;
        Normalization = normalization;
        ScaleFactor = scaleFactor;
        Coefficient = coefficient;
        BackendPath = backendPath;
        InternalTransformLength = internalTransformLength;
        Backend = backend;
        Algorithm = algorithm;
    }

    public int Length { get; }

    public FourierDirection Direction { get; }

    public FourierNormalization Normalization { get; }

    public double ScaleFactor { get; }

    public ImmutableArray<Complex> Coefficient { get; }

    public FourierBackendPath BackendPath { get; }

    public int InternalTransformLength { get; }

    public FourierBackendProvenance Backend { get; }

    public AlgorithmDescriptor Algorithm { get; }

    private static bool AlgorithmDescriptorMatches(AlgorithmDescriptor algorithm, AlgorithmDescriptor registered)
    {
        return algorithm.Version.Equals(registered.Version)
            && algorithm.Id.Equals(registered.Id)
            && algorithm.Capability == registered.Capability
            && algorithm.RequiredSamplingAssumption.Equals(registered.RequiredSamplingAssumption)
            && algorithm.OptionsSchemaVersion.Equals(registered.OptionsSchemaVersion)
            && algorithm.OutputSchemaVersion.Equals(registered.OutputSchemaVersion);
    }
}
