using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveEvaluationResult
{
    internal CurveEvaluationResult(
        ImmutableArray<double> coordinates,
        ImmutableArray<double> values,
        string dependentUnit,
        string modelTypeId,
        Version modelSchemaVersion,
        int extrapolatedCoordinateCount)
    {
        if (coordinates.IsDefault || values.IsDefault)
        {
            throw new ArgumentException("A curve evaluation result requires materialized coordinate and value arrays.");
        }

        if (coordinates.Length != values.Length)
        {
            throw new ArgumentException("Every evaluated coordinate must carry exactly one value.");
        }

        if (extrapolatedCoordinateCount < 0 || extrapolatedCoordinateCount > coordinates.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(extrapolatedCoordinateCount),
                extrapolatedCoordinateCount,
                "The extrapolated coordinate count must lie within the evaluated coordinate count.");
        }

        if (string.IsNullOrWhiteSpace(dependentUnit) || string.IsNullOrWhiteSpace(modelTypeId))
        {
            throw new ArgumentException("A curve evaluation result requires non-blank unit and model-type identifiers.");
        }

        ArgumentNullException.ThrowIfNull(modelSchemaVersion);

        for (int index = 0; index < values.Length; index++)
        {
            if (!double.IsFinite(values[index]))
            {
                throw new ArgumentException("Evaluated values must be finite.");
            }
        }

        Coordinates = coordinates;
        Values = values;
        DependentUnit = dependentUnit.Trim();
        ModelTypeId = modelTypeId;
        ModelSchemaVersion = modelSchemaVersion;
        ExtrapolatedCoordinateCount = extrapolatedCoordinateCount;
    }

    public ImmutableArray<double> Coordinates { get; }

    public ImmutableArray<double> Values { get; }

    public string DependentUnit { get; }

    public string ModelTypeId { get; }

    public Version ModelSchemaVersion { get; }

    public int ExtrapolatedCoordinateCount { get; }

    public int Count => Coordinates.Length;
}
