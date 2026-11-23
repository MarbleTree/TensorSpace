using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Windows;

public sealed record WindowApplicationResult(
    SampledSeries WindowedSeries,
    WindowDefinition Definition);
