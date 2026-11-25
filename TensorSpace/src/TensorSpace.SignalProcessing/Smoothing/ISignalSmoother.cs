using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Smoothing;

public interface ISignalSmoother
{
    AlgorithmDescriptor AlgorithmDescriptor { get; }

    NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context);
}
