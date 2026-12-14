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
