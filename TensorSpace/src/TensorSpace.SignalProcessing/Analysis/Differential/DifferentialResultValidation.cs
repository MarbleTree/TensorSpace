using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

internal static class DifferentialResultValidation
{
    internal static void ValidateSeries(
        SampledSeries series,
        DifferentialDiagnostics diagnostics,
        string expectedAlgorithmId)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (!string.Equals(diagnostics.AlgorithmDescriptor.Id, expectedAlgorithmId, StringComparison.Ordinal)
            || series.Count != diagnostics.OutputSampleCount
            || !series.Axis.TryGetUniformSampleInterval(out double interval, out string? intervalUnit)
            || interval != diagnostics.SampleInterval
            || !string.Equals(intervalUnit, diagnostics.SampleIntervalUnit, StringComparison.Ordinal)
            || !string.Equals(series.ValueUnit, diagnostics.OutputValueUnit, StringComparison.Ordinal))
        {
            throw new ArgumentException("Output series metadata does not match the differential diagnostics.");
        }
    }
}
