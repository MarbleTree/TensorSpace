using System.Collections.Immutable;
using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class ObservationSet
{
    private readonly ImmutableArray<double> _independent;

    private readonly ImmutableArray<double> _dependent;

    public ObservationSet(
        IReadOnlyList<double> independent,
        IReadOnlyList<double> dependent,
        string independentUnit,
        string dependentUnit)
    {
        ArgumentNullException.ThrowIfNull(independent);
        ArgumentNullException.ThrowIfNull(dependent);

        if (string.IsNullOrWhiteSpace(independentUnit))
        {
            throw new ArgumentException("Independent-unit is required.", nameof(independentUnit));
        }

        if (string.IsNullOrWhiteSpace(dependentUnit))
        {
            throw new ArgumentException("Dependent-unit is required.", nameof(dependentUnit));
        }

        if (independent.Count == 0)
        {
            throw new ArgumentException("At least one observation is required.", nameof(independent));
        }

        if (independent.Count != dependent.Count)
        {
            throw new ArgumentException("Independent and dependent value counts must be equal.", nameof(dependent));
        }

        _independent = independent.ToImmutableArray();
        _dependent = dependent.ToImmutableArray();
        IndependentUnit = independentUnit.Trim();
        DependentUnit = dependentUnit.Trim();
    }

    public string IndependentUnit { get; }

    public string DependentUnit { get; }

    public int Count => _independent.Length;

    public ImmutableArray<double> IndependentValues => _independent;

    public ImmutableArray<double> DependentValues => _dependent;

    public double this[int index] => _dependent[index];

    public bool TryGetIndependentAt(int index, out double x)
    {
        if (index < 0 || index >= _independent.Length)
        {
            x = default;
            return false;
        }

        x = _independent[index];
        return true;
    }

    // T7.1 (F123): a uniform-axis conversion, not a reinterpretation. Coordinates are
    // origin-zero (x[i] = i * interval); no origin is inferred from the series. The
    // dependent values are the series' own immutable array, shared by reference.
    public static ObservationSet FromSampledSeries(SampledSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);

        if (!series.Axis.TryGetUniformSampleInterval(out double interval, out string? axisUnit))
        {
            throw new ArgumentOutOfRangeException(
                nameof(series.Axis),
                series.Axis.Kind,
                "Only a uniform axis can be adapted to an ObservationSet.");
        }

        if (axisUnit is null || axisUnit.Trim().Length == 0)
        {
            throw new ArgumentException("A uniform axis must carry a non-blank sample-interval unit.");
        }

        ImmutableArray<double>.Builder coordinates = ImmutableArray.CreateBuilder<double>(series.Count);
        for (int index = 0; index < series.Count; index++)
        {
            double x = index * interval;
            if (!double.IsFinite(x))
            {
                throw new ArithmeticException($"The coordinate {index} * {interval:G17} is not representable as a finite double.");
            }

            coordinates.Add(x);
        }

        ImmutableArray<double> dependent = series.Values is ImmutableArray<double> shared
            ? shared
            : series.Values.ToImmutableArray();

        return new(coordinates.MoveToImmutable(), dependent, axisUnit, series.ValueUnit);
    }
}
