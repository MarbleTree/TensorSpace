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
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit;
        _timestamps = timestamps;
    }

    public TimeAxisKind Kind { get; }

    public int Count { get; }

    public double SampleInterval { get; }

    public string? SampleIntervalUnit { get; }

    public IReadOnlyList<DateTimeOffset> Timestamps
    {
        get
        {
            EnsureKind(TimeAxisKind.Timestamped);
            return _timestamps;
        }
    }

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

    private void EnsureKind(TimeAxisKind requiredKind)
    {
        if (Kind != requiredKind)
        {
            throw new InvalidOperationException($"Axis kind is {Kind}; required {requiredKind}.");
        }
    }
}
