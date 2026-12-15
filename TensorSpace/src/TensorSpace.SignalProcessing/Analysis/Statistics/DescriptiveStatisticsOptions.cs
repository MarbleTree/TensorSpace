namespace TensorSpace.SignalProcessing.Analysis.Statistics;

public sealed class DescriptiveStatisticsOptions
{
    // Q3: All (= 2047) remains the documented legacy selection and default; the
    // complete valid mask adds the additive MeanAbsoluteValue bit separately.
    private const DescriptiveStatisticSelection SupportedMetrics =
        DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue;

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
