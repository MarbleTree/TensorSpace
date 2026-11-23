namespace TensorSpace.SignalProcessing.Spectral;

public readonly record struct SpectralPeak(
    int BinIndex,
    double FrequencyCyclesPerSample,
    double Frequency,
    double OneSidedAmplitude,
    double OneSidedPowerSpectralDensity,
    PeakRankingMetric RankingMetric,
    double RankingValue);
