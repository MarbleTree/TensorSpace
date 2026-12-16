using System.Collections.Immutable;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierRealReconstructionResult
{
    internal FourierRealReconstructionResult(
        int length,
        FourierDirection direction,
        FourierNormalization normalization,
        double scaleFactor,
        ImmutableArray<double> value,
        double maxSymmetryResidual,
        double maxOutputImaginaryResidual,
        FourierBackendProvenance backend,
        AlgorithmDescriptor algorithm)
    {
        // F39 pattern: the supported length, the backend path and the internal transform length are validated
        // with the same allocation-free planning helper the operation uses, so a constructed record cannot
        // disagree with the plan that produced it.
        FourierTransformPlan plan = FourierTransformPlan.Create(length);
        if (plan.Status != FourierPlanStatus.Eligible)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Transform length must be a supported transform length.");
        }

        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unsupported transform direction.");
        }

        // Real reconstruction is always an inverse operation; the direction is result metadata, not a choice.
        if (direction != FourierDirection.Inverse)
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Real reconstruction publishes an inverse direction.");
        }

        if (!Enum.IsDefined(normalization))
        {
            throw new ArgumentOutOfRangeException(nameof(normalization), normalization, "Unsupported normalization.");
        }

        if (!double.IsFinite(scaleFactor) || scaleFactor <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleFactor), scaleFactor, "Scale factor must be finite and greater than zero.");
        }

        if (scaleFactor != FourierNormalizationScale.ScaleFactor(normalization, FourierDirection.Inverse, length))
        {
            throw new ArgumentOutOfRangeException(
                nameof(scaleFactor),
                scaleFactor,
                "Scale factor must be the factor implied by the normalization, direction and length.");
        }

        if (value.Length != length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value.Length, "Published value count must equal the transform length.");
        }

        // Both diagnostics are published residual magnitudes in their own units; a non-finite diagnostic is a
        // construction error because the acceptance rules reject a nonrepresentable residual instead.
        if (!double.IsFinite(maxSymmetryResidual) || maxSymmetryResidual < 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSymmetryResidual), maxSymmetryResidual, "Maximum symmetry residual must be finite and zero or greater.");
        }

        if (!double.IsFinite(maxOutputImaginaryResidual) || maxOutputImaginaryResidual < 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(maxOutputImaginaryResidual), maxOutputImaginaryResidual, "Maximum output imaginary residual must be finite and zero or greater.");
        }

        ArgumentNullException.ThrowIfNull(backend);
        if (backend.BackendPath != plan.BackendPath || backend.InternalTransformLength != plan.InternalTransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(backend), backend, "Backend provenance must agree with the planned backend path and internal transform length.");
        }

        ArgumentNullException.ThrowIfNull(algorithm);
        if (!AlgorithmDescriptorMatches(algorithm, FourierAlgorithmDescriptors.RealReconstruct))
        {
            throw new ArgumentOutOfRangeException(
                nameof(algorithm),
                algorithm,
                "The algorithm descriptor must match the complete descriptor registered for real reconstruction.");
        }

        Length = length;
        Direction = direction;
        Normalization = normalization;
        ScaleFactor = scaleFactor;
        Value = value;
        MaxSymmetryResidual = maxSymmetryResidual;
        MaxOutputImaginaryResidual = maxOutputImaginaryResidual;
        Backend = backend;
        Algorithm = algorithm;
    }

    public int Length { get; }

    public FourierDirection Direction { get; }

    public FourierNormalization Normalization { get; }

    public double ScaleFactor { get; }

    public ImmutableArray<double> Value { get; }

    public double MaxSymmetryResidual { get; }

    public double MaxOutputImaginaryResidual { get; }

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
