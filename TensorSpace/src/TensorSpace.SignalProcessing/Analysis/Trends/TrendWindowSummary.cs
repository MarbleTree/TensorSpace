using TensorSpace.SignalProcessing.Analysis;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

public readonly record struct TrendWindowSummary(
    int OutputIndex,
    int InputStartIndex,
    int InputEndpointIndex,
    double EvaluationCenterSampleIndex,
    int EarliestAvailabilityIndex,
    double CenteredIntercept,
    double RegressionSlopePerSample,
    double RegressionSlopePerInterval,
    double ResidualRootMeanSquare,
    AnalysisMetric CoefficientOfDetermination,
    TrendFitDiagnostics FitDiagnostics);
