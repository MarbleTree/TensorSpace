using TensorSpace.SignalProcessing.Analysis.Statistics;

namespace TensorSpace.SignalProcessing.Analysis.Residual;

public sealed class ResidualDescriptionOptions
{
    public ResidualDescriptionOptions(
        DescriptiveStatisticsOptions statistics,
        bool includeEnergy = false)
    {
        Statistics = statistics ?? throw new ArgumentNullException(nameof(statistics));
        IncludeEnergy = includeEnergy;
    }

    public DescriptiveStatisticsOptions Statistics { get; }

    public bool IncludeEnergy { get; }
}
