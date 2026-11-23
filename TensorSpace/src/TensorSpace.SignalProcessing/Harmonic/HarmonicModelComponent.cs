namespace TensorSpace.SignalProcessing.Harmonic;

public readonly record struct HarmonicModelComponent
{
    public HarmonicModelComponent(
        double frequencyCyclesPerSample,
        double cosineCoefficient,
        double sineCoefficient)
    {
        if (!double.IsFinite(frequencyCyclesPerSample) || frequencyCyclesPerSample <= 0 || frequencyCyclesPerSample >= 0.5)
        {
            throw new ArgumentOutOfRangeException(
                nameof(frequencyCyclesPerSample),
                frequencyCyclesPerSample,
                "Frequency must be finite and strictly between zero and Nyquist (0.5 cycles/sample).");
        }

        if (!double.IsFinite(cosineCoefficient))
        {
            throw new ArgumentOutOfRangeException(nameof(cosineCoefficient), cosineCoefficient, "Cosine coefficient must be finite.");
        }

        if (!double.IsFinite(sineCoefficient))
        {
            throw new ArgumentOutOfRangeException(nameof(sineCoefficient), sineCoefficient, "Sine coefficient must be finite.");
        }

        FrequencyCyclesPerSample = frequencyCyclesPerSample;
        CosineCoefficient = cosineCoefficient;
        SineCoefficient = sineCoefficient;
    }

    public double FrequencyCyclesPerSample { get; }

    public double CosineCoefficient { get; }

    public double SineCoefficient { get; }
}
