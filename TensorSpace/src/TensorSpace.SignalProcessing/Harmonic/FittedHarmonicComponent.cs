namespace TensorSpace.SignalProcessing.Harmonic;

public readonly record struct FittedHarmonicComponent(
    double FrequencyCyclesPerSample,
    double CosineCoefficient,
    double SineCoefficient,
    double Amplitude,
    double? PhaseRadians);
