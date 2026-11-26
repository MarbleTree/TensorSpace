using TensorSpace.SignalProcessing.Analysis.Statistics;

namespace TensorSpace.SignalProcessing.Analysis.Residual;

public sealed class ResidualDescription
{
    internal ResidualDescription(
        ResidualDescriptionOptions options,
        DescriptiveStatisticsResult statistics,
        AnalysisMetric energy,
        ResidualDescriptionDiagnostics diagnostics)
    {
        Options = options;
        Statistics = statistics;
        Energy = energy;
        Diagnostics = diagnostics;
    }

    public ResidualDescriptionOptions Options { get; }

    public DescriptiveStatisticsResult Statistics { get; }

    public AnalysisMetric Energy { get; }

    public ResidualDescriptionDiagnostics Diagnostics { get; }
}
