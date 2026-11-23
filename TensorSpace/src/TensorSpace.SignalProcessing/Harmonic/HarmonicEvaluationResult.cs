using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicEvaluationResult
{
    internal HarmonicEvaluationResult(
        ImmutableArray<double> sampleIndices,
        ImmutableArray<double> values,
        string valueUnit,
        string modelTypeId,
        Version modelSchemaVersion,
        int extrapolatedCoordinateCount)
    {
        if (sampleIndices.IsDefault || values.IsDefault || sampleIndices.Length != values.Length)
        {
            throw new ArgumentException("Evaluation coordinates and values must be initialized arrays of equal length.");
        }

        if (string.IsNullOrWhiteSpace(valueUnit))
        {
            throw new ArgumentException("Value unit is required.", nameof(valueUnit));
        }

        if (string.IsNullOrWhiteSpace(modelTypeId))
        {
            throw new ArgumentException("Model type identifier is required.", nameof(modelTypeId));
        }

        ArgumentNullException.ThrowIfNull(modelSchemaVersion);
        if (extrapolatedCoordinateCount < 0 || extrapolatedCoordinateCount > sampleIndices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(extrapolatedCoordinateCount), extrapolatedCoordinateCount, "Extrapolated coordinate count must be between zero and the result length.");
        }

        SampleIndices = sampleIndices;
        Values = values;
        ValueUnit = valueUnit;
        ModelTypeId = modelTypeId;
        ModelSchemaVersion = new Version(modelSchemaVersion.ToString());
        ExtrapolatedCoordinateCount = extrapolatedCoordinateCount;
    }

    public ImmutableArray<double> SampleIndices { get; }

    public ImmutableArray<double> Values { get; }

    public string ValueUnit { get; }

    public string ModelTypeId { get; }

    public Version ModelSchemaVersion { get; }

    public int ExtrapolatedCoordinateCount { get; }
}
