using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

public sealed class RollingTrendResult
{
    internal RollingTrendResult(
        int inputObservationCount,
        int windowLength,
        string valueUnit,
        string sampleIntervalUnit,
        double sampleInterval,
        ImmutableArray<TrendWindowSummary> windows,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        InputObservationCount = inputObservationCount;
        WindowLength = windowLength;
        ValueUnit = valueUnit;
        SampleIntervalUnit = sampleIntervalUnit;
        SampleInterval = sampleInterval;
        Windows = windows;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
        SlopePerSampleUnit = $"{valueUnit}/sample";
        SlopePerIntervalUnit = $"{valueUnit}/{sampleIntervalUnit}";
    }

    public AlgorithmDescriptor AlgorithmDescriptor => TrendAnalyzer.TrailingAlgorithmDescriptor;

    public AlgorithmDescriptor FitAlgorithmDescriptor => HarmonicRegressor.AlgorithmDescriptor;

    public int InputObservationCount { get; }

    public int WindowLength { get; }

    public int OutputCount => Windows.Length;

    public int WarmupObservationCount => WindowLength - 1;

    public int FirstAvailabilityIndex => WindowLength - 1;

    public int LastAvailabilityIndex => InputObservationCount - 1;

    public int OutputToInputIndexOffset => WindowLength - 1;

    public double EvaluationCenterOffset => (WindowLength - 1) / 2d;

    public bool IsCausalAtRightEndpoint => true;

    public string ValueUnit { get; }

    public string SampleIntervalUnit { get; }

    public double SampleInterval { get; }

    public string SlopePerSampleUnit { get; }

    public string SlopePerIntervalUnit { get; }

    public ImmutableArray<TrendWindowSummary> Windows { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
