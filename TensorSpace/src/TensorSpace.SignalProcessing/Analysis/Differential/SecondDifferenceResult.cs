using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

public sealed class SecondDifferenceResult
{
    internal SecondDifferenceResult(SampledSeries series, DifferentialDiagnostics diagnostics)
    {
        DifferentialResultValidation.ValidateSeries(
            series,
            diagnostics,
            "tensorspace.signal.analysis.differential.backward-second-difference");
        Series = series;
        Diagnostics = diagnostics;
    }

    public SampledSeries Series { get; }

    public DifferentialDiagnostics Diagnostics { get; }
}
