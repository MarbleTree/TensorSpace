using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

public sealed class LinearTrendResult
{
    internal LinearTrendResult(
        int observationCount,
        string valueUnit,
        string sampleIntervalUnit,
        double sampleInterval,
        double fitCenterSampleIndex,
        double endpointNetChange,
        double endpointSlopePerSample,
        double endpointSlopePerInterval,
        double centeredIntercept,
        double regressionSlopePerSample,
        double regressionSlopePerInterval,
        double residualRootMeanSquare,
        AnalysisMetric coefficientOfDetermination,
        TrendFitDiagnostics fitDiagnostics,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        ObservationCount = observationCount;
        ValueUnit = valueUnit;
        SampleIntervalUnit = sampleIntervalUnit;
        SampleInterval = sampleInterval;
        FitCenterSampleIndex = fitCenterSampleIndex;
        EarliestAvailabilityIndex = observationCount - 1;
        EndpointNetChange = endpointNetChange;
        EndpointSlopePerSample = endpointSlopePerSample;
        EndpointSlopePerInterval = endpointSlopePerInterval;
        CenteredIntercept = centeredIntercept;
        RegressionSlopePerSample = regressionSlopePerSample;
        RegressionSlopePerInterval = regressionSlopePerInterval;
        ResidualRootMeanSquare = residualRootMeanSquare;
        CoefficientOfDetermination = coefficientOfDetermination;
        FitDiagnostics = fitDiagnostics;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
        SlopePerSampleUnit = $"{valueUnit}/sample";
        SlopePerIntervalUnit = $"{valueUnit}/{sampleIntervalUnit}";
    }

    public AlgorithmDescriptor AlgorithmDescriptor => TrendAnalyzer.GlobalAlgorithmDescriptor;

    public AlgorithmDescriptor FitAlgorithmDescriptor => HarmonicRegressor.AlgorithmDescriptor;

    public int ObservationCount { get; }

    public int OutputCount => 1;

    public TimeAxisKind InputAxisKind => TimeAxisKind.Uniform;

    public string ValueUnit { get; }

    public string SampleIntervalUnit { get; }

    public double SampleInterval { get; }

    public string SlopePerSampleUnit { get; }

    public string SlopePerIntervalUnit { get; }

    public double FitCenterSampleIndex { get; }

    public int EarliestAvailabilityIndex { get; }

    public bool RequiresWholeRecord => true;

    public double EndpointNetChange { get; }

    public double EndpointSlopePerSample { get; }

    public double EndpointSlopePerInterval { get; }

    public double CenteredIntercept { get; }

    public double RegressionSlopePerSample { get; }

    public double RegressionSlopePerInterval { get; }

    public double ResidualRootMeanSquare { get; }

    public AnalysisMetric CoefficientOfDetermination { get; }

    public TrendFitDiagnostics FitDiagnostics { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
