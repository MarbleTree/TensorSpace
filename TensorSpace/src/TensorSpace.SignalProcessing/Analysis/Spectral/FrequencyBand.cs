namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public readonly record struct FrequencyBand
{
    public FrequencyBand(double lowerFrequency, double upperFrequency)
    {
        if (!double.IsFinite(lowerFrequency) || lowerFrequency < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lowerFrequency), lowerFrequency, "Lower frequency must be finite and nonnegative.");
        }

        if (!double.IsFinite(upperFrequency) || upperFrequency <= lowerFrequency)
        {
            throw new ArgumentOutOfRangeException(nameof(upperFrequency), upperFrequency, "Upper frequency must be finite and greater than the lower frequency.");
        }

        LowerFrequency = lowerFrequency;
        UpperFrequency = upperFrequency;
    }

    public double LowerFrequency { get; }

    public double UpperFrequency { get; }
}
