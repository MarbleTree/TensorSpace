using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;

namespace TensorSpace.SignalProcessing.Analysis.Statistics;

public sealed class DescriptiveStatisticsResult
{
    internal DescriptiveStatisticsResult(
        int observationCount,
        TimeAxisKind inputAxisKind,
        string valueUnit,
        DescriptiveStatisticsOptions options,
        AlgorithmDescriptor algorithmDescriptor,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes,
        AnalysisMetric minimum,
        AnalysisMetric maximum,
        AnalysisMetric range,
        AnalysisMetric mean,
        AnalysisMetric populationVariance,
        AnalysisMetric sampleVariance,
        AnalysisMetric populationStandardDeviation,
        AnalysisMetric sampleStandardDeviation,
        AnalysisMetric rootMeanSquare,
        AnalysisMetric meanAbsoluteDeviation,
        AnalysisMetric netChange)
    {
        ObservationCount = observationCount;
        InputAxisKind = inputAxisKind;
        ValueUnit = valueUnit;
        Options = options;
        AlgorithmDescriptor = algorithmDescriptor;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
        Minimum = minimum;
        Maximum = maximum;
        Range = range;
        Mean = mean;
        PopulationVariance = populationVariance;
        SampleVariance = sampleVariance;
        PopulationStandardDeviation = populationStandardDeviation;
        SampleStandardDeviation = sampleStandardDeviation;
        RootMeanSquare = rootMeanSquare;
        MeanAbsoluteDeviation = meanAbsoluteDeviation;
        NetChange = netChange;
    }

    public int ObservationCount { get; }

    public TimeAxisKind InputAxisKind { get; }

    public string ValueUnit { get; }

    public DescriptiveStatisticsOptions Options { get; }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }

    public AnalysisMetric Minimum { get; }

    public AnalysisMetric Maximum { get; }

    public AnalysisMetric Range { get; }

    public AnalysisMetric Mean { get; }

    public AnalysisMetric PopulationVariance { get; }

    public AnalysisMetric SampleVariance { get; }

    public AnalysisMetric PopulationStandardDeviation { get; }

    public AnalysisMetric SampleStandardDeviation { get; }

    public AnalysisMetric RootMeanSquare { get; }

    public AnalysisMetric MeanAbsoluteDeviation { get; }

    public AnalysisMetric NetChange { get; }
}
