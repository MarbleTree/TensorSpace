using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicSolverDiagnostics
{
    internal HarmonicSolverDiagnostics(
        HarmonicDesignConvention designConvention,
        HarmonicSingularValueRetention retention,
        int sampleCount,
        int parameterCount,
        double maximumSingularValue,
        double minimumSingularValue,
        ImmutableArray<double> singularValues)
    {
        if (!Enum.IsDefined(designConvention))
        {
            throw new ArgumentOutOfRangeException(nameof(designConvention), designConvention, "Unsupported harmonic design convention.");
        }

        if (!Enum.IsDefined(retention) || retention == HarmonicSingularValueRetention.None)
        {
            throw new ArgumentOutOfRangeException(nameof(retention), retention, "Solver diagnostics are only constructed when singular values are retained.");
        }

        if (sampleCount <= 0 || parameterCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(parameterCount), parameterCount, "Solver diagnostics require a positive sample and parameter count.");
        }

        if (singularValues.IsDefault)
        {
            throw new ArgumentNullException(nameof(singularValues), "Solver diagnostics require a materialized singular-value array.");
        }

        int expectedCount = retention == HarmonicSingularValueRetention.FullArray ? parameterCount : 0;
        if (singularValues.Length != expectedCount)
        {
            throw new ArgumentException($"Retention {retention} retains {expectedCount} singular values, not {singularValues.Length}.");
        }

        if (!double.IsFinite(maximumSingularValue)
            || !double.IsFinite(minimumSingularValue)
            || minimumSingularValue < 0
            || minimumSingularValue > maximumSingularValue)
        {
            throw new ArgumentException("Solver diagnostics require finite, non-negative, correctly ordered singular-value extrema.");
        }

        DesignConvention = designConvention;
        Retention = retention;
        SampleCount = sampleCount;
        ParameterCount = parameterCount;
        MaximumSingularValue = maximumSingularValue;
        MinimumSingularValue = minimumSingularValue;
        SingularValues = singularValues;
    }

    public HarmonicDesignConvention DesignConvention { get; }

    public HarmonicSingularValueRetention Retention { get; }

    public int SampleCount { get; }

    public int ParameterCount { get; }

    public double MaximumSingularValue { get; }

    public double MinimumSingularValue { get; }

    public ImmutableArray<double> SingularValues { get; }
}
