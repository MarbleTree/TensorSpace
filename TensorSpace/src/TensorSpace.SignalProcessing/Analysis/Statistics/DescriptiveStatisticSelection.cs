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
    All = (1 << 11) - 1
}
