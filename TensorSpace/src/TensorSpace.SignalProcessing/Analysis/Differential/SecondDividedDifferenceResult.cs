using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

public sealed class SecondDividedDifferenceResult
{
    internal SecondDividedDifferenceResult(SampledSeries series, DifferentialDiagnostics diagnostics)
    {
        DifferentialResultValidation.ValidateSeries(
            series,
            diagnostics,
            "tensorspace.signal.analysis.differential.backward-second-divided-difference");
        Series = series;
        Diagnostics = diagnostics;
    }

    public SampledSeries Series { get; }

    public DifferentialDiagnostics Diagnostics { get; }
}
