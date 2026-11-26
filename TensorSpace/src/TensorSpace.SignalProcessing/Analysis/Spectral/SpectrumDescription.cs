using System.Collections.Immutable;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public sealed class SpectrumDescription
{
    internal SpectrumDescription(
        SpectrumDescriptionOptions options,
        string valueUnit,
        string frequencyUnit,
        string powerSpectralDensityUnit,
        string meanSquareUnit,
        string relativePowerUnit,
        string periodUnit,
        AlgorithmDescriptor algorithmDescriptor,
        SpectrumDescriptionDiagnostics diagnostics,
        AnalysisMetric totalWindowEnergyNormalizedMeanSquare,
        AnalysisMetric dominantFrequency,
        AnalysisMetric dominantPeriod,
        AnalysisMetric spectralCentroid,
        int? dominantBinIndex,
        ImmutableArray<SpectrumBandDescription> bands)
    {
        Options = options;
        ValueUnit = valueUnit;
        FrequencyUnit = frequencyUnit;
        PowerSpectralDensityUnit = powerSpectralDensityUnit;
        MeanSquareUnit = meanSquareUnit;
        RelativePowerUnit = relativePowerUnit;
        PeriodUnit = periodUnit;
        AlgorithmDescriptor = algorithmDescriptor;
        Diagnostics = diagnostics;
        TotalWindowEnergyNormalizedMeanSquare = totalWindowEnergyNormalizedMeanSquare;
        DominantFrequency = dominantFrequency;
        DominantPeriod = dominantPeriod;
        SpectralCentroid = spectralCentroid;
        DominantBinIndex = dominantBinIndex;
        Bands = bands;
    }

    public SpectrumDescriptionOptions Options { get; }

    public string ValueUnit { get; }

    public string FrequencyUnit { get; }

    public string PowerSpectralDensityUnit { get; }

    public string MeanSquareUnit { get; }

    public string RelativePowerUnit { get; }

    public string PeriodUnit { get; }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public SpectrumDescriptionDiagnostics Diagnostics { get; }

    public AnalysisMetric TotalWindowEnergyNormalizedMeanSquare { get; }

    public AnalysisMetric DominantFrequency { get; }

    public AnalysisMetric DominantPeriod { get; }

    public AnalysisMetric SpectralCentroid { get; }

    public int? DominantBinIndex { get; }

    public ImmutableArray<SpectrumBandDescription> Bands { get; }
}
