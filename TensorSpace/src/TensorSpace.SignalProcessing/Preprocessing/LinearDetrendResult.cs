using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Preprocessing;

public sealed record LinearDetrendResult(
    SampledSeries ResidualSeries,
    double Intercept,
    double Slope,
    double ResidualRootMeanSquare,
    int SampleCount,
    double SampleInterval,
    string SampleIntervalUnit,
    bool UsedCenteredCoordinates);
