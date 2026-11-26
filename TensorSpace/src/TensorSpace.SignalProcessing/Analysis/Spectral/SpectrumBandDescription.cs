namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public readonly record struct SpectrumBandDescription(
    FrequencyBand Band,
    AnalysisMetric BandWindowEnergyNormalizedMeanSquare,
    AnalysisMetric RelativeBandPower);
