using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.2 P-7: the separate solver-diagnostics carrier, mirroring the accepted HarmonicSolverDiagnostics.
// It is never part of CurveModelSnapshot, never carried into CurveModelEvaluator and never serialized
// (P-10); the vendor singular-value vector is copied, never adopted.
public sealed class CurveSolverDiagnostics
{
    internal CurveSolverDiagnostics(
        CurveDesignConvention designConvention,
        CurveSingularValueRetention retention,
        int sampleCount,
        int parameterCount,
        double maximumSingularValue,
        double minimumSingularValue,
        ImmutableArray<double> singularValues)
    {
        if (!Enum.IsDefined(designConvention))
        {
            throw new ArgumentOutOfRangeException(nameof(designConvention), designConvention, "Unsupported curve design convention.");
        }

        if (!Enum.IsDefined(retention) || retention == CurveSingularValueRetention.None)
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

        int expectedCount = retention == CurveSingularValueRetention.FullArray ? parameterCount : 0;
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

    public CurveDesignConvention DesignConvention { get; }

    public CurveSingularValueRetention Retention { get; }

    public int SampleCount { get; }

    public int ParameterCount { get; }

    public double MaximumSingularValue { get; }

    public double MinimumSingularValue { get; }

    public ImmutableArray<double> SingularValues { get; }
}
