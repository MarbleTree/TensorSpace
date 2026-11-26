namespace TensorSpace.SignalProcessing.Analysis.Spectral;

[Flags]
public enum SpectrumMetricSelection
{
    None = 0,
    TotalWindowEnergyNormalizedMeanSquare = 1 << 0,
    BandWindowEnergyNormalizedMeanSquare = 1 << 1,
    RelativeBandPower = 1 << 2,
    DominantFrequency = 1 << 3,
    DominantPeriod = 1 << 4,
    SpectralCentroid = 1 << 5,
    All = (1 << 6) - 1
}
