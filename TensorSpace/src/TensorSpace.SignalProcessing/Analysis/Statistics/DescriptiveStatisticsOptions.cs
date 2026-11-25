namespace TensorSpace.SignalProcessing.Analysis.Statistics;

public sealed class DescriptiveStatisticsOptions
{
    private const DescriptiveStatisticSelection SupportedMetrics = DescriptiveStatisticSelection.All;

    public DescriptiveStatisticsOptions(DescriptiveStatisticSelection metrics = DescriptiveStatisticSelection.All)
    {
        if ((metrics & ~SupportedMetrics) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), metrics, "Unknown descriptive statistic selection bits are not supported.");
        }

        Metrics = metrics;
    }

    public static DescriptiveStatisticsOptions All { get; } = new();

    public DescriptiveStatisticSelection Metrics { get; }
}
