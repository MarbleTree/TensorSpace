using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed record HarmonicFitOptions
{
    public HarmonicFitOptions(
        IEnumerable<double> frequenciesCyclesPerSample,
        bool includeLinearTrend = false,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject)
    {
        ArgumentNullException.ThrowIfNull(frequenciesCyclesPerSample);
        if (!Enum.IsDefined(illConditioningPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(illConditioningPolicy), illConditioningPolicy, "Unsupported ill-conditioning policy.");
        }

        FrequenciesCyclesPerSample = ValidateFrequenciesCyclesPerSample(frequenciesCyclesPerSample);
        IncludeLinearTrend = includeLinearTrend;
        IllConditioningPolicy = illConditioningPolicy;
        SingularValueRetention = HarmonicSingularValueRetention.None;
    }

    public HarmonicFitOptions(
        IEnumerable<double> frequenciesCyclesPerSample,
        bool includeLinearTrend,
        IllConditioningPolicy illConditioningPolicy,
        HarmonicSingularValueRetention singularValueRetention)
    {
        ArgumentNullException.ThrowIfNull(frequenciesCyclesPerSample);
        if (!Enum.IsDefined(illConditioningPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(illConditioningPolicy), illConditioningPolicy, "Unsupported ill-conditioning policy.");
        }

        if (!Enum.IsDefined(singularValueRetention))
        {
            throw new ArgumentOutOfRangeException(nameof(singularValueRetention), singularValueRetention, "Unsupported singular-value retention.");
        }

        FrequenciesCyclesPerSample = ValidateFrequenciesCyclesPerSample(frequenciesCyclesPerSample);
        IncludeLinearTrend = includeLinearTrend;
        IllConditioningPolicy = illConditioningPolicy;
        SingularValueRetention = singularValueRetention;
    }

    public ImmutableArray<double> FrequenciesCyclesPerSample { get; }

    public bool IncludeLinearTrend { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public HarmonicSingularValueRetention SingularValueRetention { get; } = HarmonicSingularValueRetention.None;

    private static ImmutableArray<double> ValidateFrequenciesCyclesPerSample(IEnumerable<double> frequenciesCyclesPerSample)
    {
        ImmutableArray<double>.Builder frequencies = ImmutableArray.CreateBuilder<double>();
        HashSet<double> seen = new();
        int index = 0;
        foreach (double frequency in frequenciesCyclesPerSample)
        {
            if (!double.IsFinite(frequency) || frequency <= 0 || frequency >= 0.5)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(frequenciesCyclesPerSample),
                    frequency,
                    $"Frequency at index {index} must be finite and strictly between zero and Nyquist (0.5 cycles/sample).");
            }

            if (!seen.Add(frequency))
            {
                throw new ArgumentException($"Frequency at index {index} duplicates an earlier frequency.", nameof(frequenciesCyclesPerSample));
            }

            frequencies.Add(frequency);
            index++;
        }

        return frequencies.ToImmutable();
    }
}
