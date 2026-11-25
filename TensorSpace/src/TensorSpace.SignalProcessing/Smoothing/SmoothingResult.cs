using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Smoothing;

public sealed class SmoothingResult
{
    internal SmoothingResult(
        SampledSeries smoothedSeries,
        SampledSeries residualSeries,
        SmoothingDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(smoothedSeries);
        ArgumentNullException.ThrowIfNull(residualSeries);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (smoothedSeries.Count != diagnostics.OutputSampleCount
            || residualSeries.Count != diagnostics.OutputSampleCount)
        {
            throw new ArgumentException("Output series counts must match the diagnostics output sample count.");
        }

        if (!smoothedSeries.Axis.TryGetUniformSampleInterval(out double smoothInterval, out string? smoothIntervalUnit)
            || !residualSeries.Axis.TryGetUniformSampleInterval(out double residualInterval, out string? residualIntervalUnit)
            || smoothInterval != diagnostics.SampleInterval
            || residualInterval != diagnostics.SampleInterval
            || !string.Equals(smoothIntervalUnit, diagnostics.SampleIntervalUnit, StringComparison.Ordinal)
            || !string.Equals(residualIntervalUnit, diagnostics.SampleIntervalUnit, StringComparison.Ordinal)
            || !string.Equals(smoothedSeries.ValueUnit, diagnostics.ValueUnit, StringComparison.Ordinal)
            || !string.Equals(residualSeries.ValueUnit, diagnostics.ValueUnit, StringComparison.Ordinal))
        {
            throw new ArgumentException("Output series axis or unit metadata does not match the smoothing diagnostics.");
        }

        SmoothedSeries = smoothedSeries;
        ResidualSeries = residualSeries;
        Diagnostics = diagnostics;
    }

    public SampledSeries SmoothedSeries { get; }

    public SampledSeries ResidualSeries { get; }

    public SmoothingDiagnostics Diagnostics { get; }
}
