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

        // T7.2 F145: the carrier validates its own payload, not only its shape. Extrema retains no
        // array (the count check above already forces that), so the per-value rules apply to the
        // FullArray publication, whose declared extrema must be exactly its first and last values
        // (T7.2-CP0-DESIGN.md P-9).
        if (retention == CurveSingularValueRetention.FullArray)
        {
            for (int index = 0; index < singularValues.Length; index++)
            {
                double value = singularValues[index];
                if (!double.IsFinite(value) || value < 0)
                {
                    throw new ArgumentException("Every retained singular value must be finite and non-negative.");
                }

                if (index > 0 && !(singularValues[index - 1] >= value))
                {
                    throw new ArgumentException("Retained singular values must be published in non-increasing order.");
                }
            }

            if (singularValues[0] != maximumSingularValue
                || singularValues[singularValues.Length - 1] != minimumSingularValue)
            {
                throw new ArgumentException("The declared extrema must be the first and last values of the retained array.");
            }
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
