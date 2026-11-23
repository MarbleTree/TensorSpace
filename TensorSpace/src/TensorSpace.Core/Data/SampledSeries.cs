using System.Collections.Immutable;

namespace TensorSpace.Core.Data;

public sealed class SampledSeries
{
    private readonly ImmutableArray<double> _values;

    public SampledSeries(
        IReadOnlyList<double> values,
        TimeAxis axis,
        string valueUnit,
        MissingValuePolicy missingValuePolicy = MissingValuePolicy.RejectNonFinite)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(axis);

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

        if (missingValuePolicy == MissingValuePolicy.RejectNonFinite)
        {
            for (int i = 0; i < _values.Length; i++)
            {
                if (double.IsNaN(_values[i]) || double.IsInfinity(_values[i]))
                {
                    throw new ArgumentException("Values must be finite when missing-value policy is RejectNonFinite.", nameof(values));
                }
            }
        }

        Axis = axis;
        ValueUnit = valueUnit.Trim();
        MissingValuePolicy = missingValuePolicy;
    }

    public TimeAxis Axis { get; }

    public string ValueUnit { get; }

    public MissingValuePolicy MissingValuePolicy { get; }

    public int Count => _values.Length;

    public IReadOnlyList<double> Values => _values;

    public double this[int index] => _values[index];
}
