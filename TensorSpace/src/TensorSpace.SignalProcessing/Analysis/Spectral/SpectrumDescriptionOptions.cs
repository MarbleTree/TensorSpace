using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public sealed class SpectrumDescriptionOptions
{
    private const SpectrumMetricSelection SupportedMetrics = SpectrumMetricSelection.All;

    public SpectrumDescriptionOptions(
        SpectrumMetricSelection metrics = SpectrumMetricSelection.All,
        IEnumerable<FrequencyBand>? bands = null)
    {
        if ((metrics & ~SupportedMetrics) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), metrics, "Unknown spectrum metric selection bits are not supported.");
        }

        ImmutableArray<FrequencyBand> immutableBands = bands is null
            ? ImmutableArray<FrequencyBand>.Empty
            : ImmutableArray.CreateRange(bands);
        bool selectsBands = (metrics & (SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower)) != 0;
        if (selectsBands != !immutableBands.IsEmpty)
        {
            throw new ArgumentException(
                selectsBands ? "At least one frequency band is required when a band metric is selected." : "Frequency bands are not allowed unless a band metric is selected.",
                nameof(bands));
        }

        Metrics = metrics;
        Bands = immutableBands;
    }

    public SpectrumMetricSelection Metrics { get; }

    public ImmutableArray<FrequencyBand> Bands { get; }
}
