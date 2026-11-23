using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Preprocessing;

public sealed record MeanRemovalResult(
    SampledSeries ResidualSeries,
    double Mean,
    double ResidualRootMeanSquare,
    int SampleCount,
    double SampleInterval,
    string SampleIntervalUnit);
