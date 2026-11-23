namespace TensorSpace.SignalProcessing.Spectral;

public readonly record struct SpectrumBin(
    int Index,
    double FrequencyCyclesPerSample,
    double Frequency,
    double DftReal,
    double DftImaginary,
    double Magnitude,
    double OneSidedAmplitude,
    double OneSidedPowerSpectralDensity);
