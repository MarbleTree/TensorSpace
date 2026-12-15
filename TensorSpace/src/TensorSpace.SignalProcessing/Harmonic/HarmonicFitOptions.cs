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
        RetainSourceSeries = false;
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
        RetainSourceSeries = false;
    }

    // T2.6.2 (Q2): additive arity for the opt-in source-reference retention
    // control. The existing three- and four-parameter constructors stay byte-identical
    // and default RetainSourceSeries to false, so legacy behaviour and legacy
    // resource estimates are preserved. Retention stores only a pointer to the
    // immutable SampledSeries the fit actually consumed - it never copies the
    // observation array - but it extends that object's live lifetime for as long as
    // the returned HarmonicFitResult is reachable, which retains at least 8N bytes
    // of observation payload plus the series object and its axis metadata. That
    // retained lifetime cost is reported as a lifetime obligation, not as operation
    // allocation, and the retained reference is kept out of every portable snapshot
    // and JSON schema.
    public HarmonicFitOptions(
        IEnumerable<double> frequenciesCyclesPerSample,
        bool includeLinearTrend,
        IllConditioningPolicy illConditioningPolicy,
        HarmonicSingularValueRetention singularValueRetention,
        bool retainSourceSeries)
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
        RetainSourceSeries = retainSourceSeries;
    }

    public ImmutableArray<double> FrequenciesCyclesPerSample { get; }

    public bool IncludeLinearTrend { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public HarmonicSingularValueRetention SingularValueRetention { get; } = HarmonicSingularValueRetention.None;

    // T2.6.2 (Q2): opt-in retention of the consumed source reference. Default false.
    public bool RetainSourceSeries { get; } = false;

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
