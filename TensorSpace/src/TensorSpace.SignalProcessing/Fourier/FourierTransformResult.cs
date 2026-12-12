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
        if (length < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Transform length must be greater than or equal to one.");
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

        if (internalTransformLength < length)
        {
            throw new ArgumentOutOfRangeException(nameof(internalTransformLength), internalTransformLength, "Internal transform length must not be smaller than the transform length.");
        }

        if (backendPath == FourierBackendPath.Radix2 && internalTransformLength != length)
        {
            throw new ArgumentOutOfRangeException(nameof(internalTransformLength), internalTransformLength, "The radix-2 path transforms in place at the requested length.");
        }

        if (backendPath == FourierBackendPath.Bluestein && !IsPowerOfTwo(internalTransformLength))
        {
            throw new ArgumentOutOfRangeException(nameof(internalTransformLength), internalTransformLength, "The Bluestein path pads to a power-of-two internal length.");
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
        if (algorithm.Id != expectedAlgorithm.Id || algorithm.Capability != expectedAlgorithm.Capability)
        {
            throw new ArgumentOutOfRangeException(
                nameof(algorithm),
                algorithm,
                "The algorithm descriptor must be the one registered for the transform direction.");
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

    private static bool IsPowerOfTwo(int value)
    {
        return value > 0 && (value & (value - 1)) == 0;
    }
}
