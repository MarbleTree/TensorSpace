using System.Collections.Immutable;

namespace TensorSpace.Core.Data;

public sealed class SampledSeries
{
    private readonly ImmutableArray<double> _values;

    public SampledSeries(
        IReadOnlyList<double> values,
        TimeAxis axis,
        string valueUnit,
        MissingValuePolicy missingValuePolicy = MissingValuePolicy.RejectMissing,
        InfiniteValuePolicy infiniteValuePolicy = InfiniteValuePolicy.RejectInfinity)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(axis);

        ValidateEnum(missingValuePolicy, nameof(missingValuePolicy));
        ValidateEnum(infiniteValuePolicy, nameof(infiniteValuePolicy));

        if (string.IsNullOrWhiteSpace(valueUnit))
        {
            throw new ArgumentException("Value unit is required.", nameof(valueUnit));
        }

        if (values.Count == 0)
        {
            throw new ArgumentException("At least one value is required.", nameof(values));
        }

        if (axis.Count != values.Count)
        {
            throw new ArgumentException("Value count must equal axis count.", nameof(values));
        }

        _values = values.ToImmutableArray();

        for (int i = 0; i < _values.Length; i++)
        {
            if (double.IsNaN(_values[i]) && missingValuePolicy == MissingValuePolicy.RejectMissing)
            {
                throw new ArgumentException("Values must not contain NaN when missing-value policy is RejectMissing.", nameof(values));
            }

            if (double.IsInfinity(_values[i]) && infiniteValuePolicy == InfiniteValuePolicy.RejectInfinity)
            {
                throw new ArgumentException("Values must not contain Infinity when infinite-value policy is RejectInfinity.", nameof(values));
            }
        }

        Axis = axis;
        ValueUnit = valueUnit.Trim();
        MissingValuePolicy = missingValuePolicy;
        InfiniteValuePolicy = infiniteValuePolicy;
    }

    public TimeAxis Axis { get; }

    public string ValueUnit { get; }

    public MissingValuePolicy MissingValuePolicy { get; }

    public InfiniteValuePolicy InfiniteValuePolicy { get; }

    public int Count => _values.Length;

    public IReadOnlyList<double> Values => _values;

    public double this[int index] => _values[index];

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
