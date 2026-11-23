using System.Collections.Immutable;

namespace TensorSpace.Core.Data;

public sealed class TimeAxis
{
    private readonly ImmutableArray<DateTimeOffset> _timestamps;

    private TimeAxis(
        TimeAxisKind kind,
        int count,
        double sampleInterval,
        string? sampleIntervalUnit,
        ImmutableArray<DateTimeOffset> timestamps)
    {
        Kind = kind;
        Count = count;
        _sampleInterval = sampleInterval;
        _sampleIntervalUnit = sampleIntervalUnit;
        _timestamps = timestamps;
    }

    public TimeAxisKind Kind { get; }

    public int Count { get; }

    public double SampleInterval
    {
        get
        {
            EnsureKind(TimeAxisKind.Uniform);
            return _sampleInterval;
        }
    }

    public string SampleIntervalUnit
    {
        get
        {
            EnsureKind(TimeAxisKind.Uniform);
            return _sampleIntervalUnit ?? throw new InvalidOperationException("Uniform axis sample interval unit is unavailable.");
        }
    }

    public IReadOnlyList<DateTimeOffset> Timestamps
    {
        get
        {
            EnsureKind(TimeAxisKind.Timestamped);
            return _timestamps;
        }
    }

    private readonly double _sampleInterval;

    private readonly string? _sampleIntervalUnit;

    public static TimeAxis CreateUniform(int count, double sampleInterval, string sampleIntervalUnit)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count must be greater than zero.");
        }

        if (sampleInterval <= 0 || double.IsNaN(sampleInterval) || double.IsInfinity(sampleInterval))
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(sampleIntervalUnit))
        {
            throw new ArgumentException("Sample interval unit is required.", nameof(sampleIntervalUnit));
        }

        return new TimeAxis(
            TimeAxisKind.Uniform,
            count,
            sampleInterval,
            sampleIntervalUnit.Trim(),
            ImmutableArray<DateTimeOffset>.Empty);
    }

    public static TimeAxis FromTimestamps(IReadOnlyList<DateTimeOffset> timestamps)
    {
        ArgumentNullException.ThrowIfNull(timestamps);

        if (timestamps.Count == 0)
        {
            throw new ArgumentException("At least one timestamp is required.", nameof(timestamps));
        }

        DateTimeOffset previous = timestamps[0];

        for (int i = 1; i < timestamps.Count; i++)
        {
            DateTimeOffset current = timestamps[i];
            if (current <= previous)
            {
                throw new ArgumentException("Timestamps must be strictly increasing.", nameof(timestamps));
            }

            previous = current;
        }

        return new TimeAxis(
            TimeAxisKind.Timestamped,
            timestamps.Count,
            sampleInterval: double.NaN,
            sampleIntervalUnit: null,
            timestamps: timestamps.ToImmutableArray());
    }

    public bool TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
    {
        if (Kind == TimeAxisKind.Uniform)
        {
            sampleInterval = _sampleInterval;
            sampleIntervalUnit = _sampleIntervalUnit;
            return true;
        }

        sampleInterval = default;
        sampleIntervalUnit = null;
        return false;
    }

    private void EnsureKind(TimeAxisKind requiredKind)
    {
        ValidateEnum(requiredKind, nameof(requiredKind));

        if (Kind != requiredKind)
        {
            throw new InvalidOperationException($"Axis kind is {Kind}; required {requiredKind}.");
        }
    }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
