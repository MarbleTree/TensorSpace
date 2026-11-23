using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicFitDiagnostics
{
    internal HarmonicFitDiagnostics(
        int sampleCount,
        double sampleInterval,
        string sampleIntervalUnit,
        double centerSampleIndex,
        int parameterCount,
        ImmutableArray<NumericWarning> warnings)
    {
        SampleCount = sampleCount;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit;
        CenterSampleIndex = centerSampleIndex;
        ParameterCount = parameterCount;
        Warnings = warnings;
    }

    public AlgorithmDescriptor AlgorithmDescriptor => HarmonicRegressor.AlgorithmDescriptor;

    public int SampleCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string FrequencyUnit => "cycles per sample";

    public double CenterSampleIndex { get; }

    public int ParameterCount { get; }

    public string SolverName => "Math.NET Numerics Householder QR";

    public string SolverVersion => "5.0.0";

    public ImmutableArray<NumericWarning> Warnings { get; }
}
