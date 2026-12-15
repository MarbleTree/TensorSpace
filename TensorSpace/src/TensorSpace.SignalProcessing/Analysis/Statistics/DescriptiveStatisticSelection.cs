namespace TensorSpace.SignalProcessing.Analysis.Statistics;

[Flags]
public enum DescriptiveStatisticSelection
{
    None = 0,
    Minimum = 1 << 0,
    Maximum = 1 << 1,
    Range = 1 << 2,
    Mean = 1 << 3,
    PopulationVariance = 1 << 4,
    SampleVariance = 1 << 5,
    PopulationStandardDeviation = 1 << 6,
    SampleStandardDeviation = 1 << 7,
    RootMeanSquare = 1 << 8,
    MeanAbsoluteDeviation = 1 << 9,
    NetChange = 1 << 10,
    All = (1 << 11) - 1,
    // T2.6.2 (Q3): additive opt-in flag. All stays (1 << 11) - 1 = 2047 so every
    // legacy selection and default is unchanged; the complete valid mask is
    // All | MeanAbsoluteValue and is declared by DescriptiveStatisticsOptions.
    MeanAbsoluteValue = 1 << 11
}
