namespace TensorSpace.SignalProcessing.Analysis;

public static class AnalysisMetricReasonCodes
{
    public const string NotRequested = "analysis.metric_not_requested";
    public const string InsufficientObservations = "analysis.insufficient_observations";
    public const string ConstantObservations = "analysis.constant_observations";
    public const string ZeroTotalPower = "analysis.zero_total_power";
    public const string ZeroFrequency = "analysis.zero_frequency";
}
