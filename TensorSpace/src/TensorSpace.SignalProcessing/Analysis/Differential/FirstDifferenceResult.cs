using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

public sealed class FirstDifferenceResult
{
    internal FirstDifferenceResult(SampledSeries series, DifferentialDiagnostics diagnostics)
    {
        DifferentialResultValidation.ValidateSeries(
            series,
            diagnostics,
            "tensorspace.signal.analysis.differential.backward-first-difference");
        Series = series;
        Diagnostics = diagnostics;
    }

    public SampledSeries Series { get; }

    public DifferentialDiagnostics Diagnostics { get; }
}
