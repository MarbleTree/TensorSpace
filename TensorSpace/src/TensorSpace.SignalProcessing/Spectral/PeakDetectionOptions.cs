namespace TensorSpace.SignalProcessing.Spectral;

public sealed record PeakDetectionOptions
{
    public PeakDetectionOptions(
        double minimumFrequency = 0,
        double? maximumFrequency = null,
        int maximumCandidateCount = 5,
        double minimumSeparation = 0,
        PeakSeparationUnit minimumSeparationUnit = PeakSeparationUnit.FftBins,
        bool includeDc = false,
        bool includeNyquist = false,
        PeakRankingMetric rankingMetric = PeakRankingMetric.OneSidedAmplitude)
    {
        if (!double.IsFinite(minimumFrequency) || minimumFrequency < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumFrequency), minimumFrequency, "Minimum frequency must be finite and nonnegative.");
        }

        if (maximumFrequency.HasValue
            && (!double.IsFinite(maximumFrequency.Value) || maximumFrequency.Value < minimumFrequency))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumFrequency), maximumFrequency, "Maximum frequency must be finite and greater than or equal to minimum frequency.");
        }

        if (maximumCandidateCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCandidateCount), maximumCandidateCount, "Maximum candidate count must be greater than zero.");
        }

        if (!double.IsFinite(minimumSeparation) || minimumSeparation < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumSeparation), minimumSeparation, "Minimum separation must be finite and nonnegative.");
        }

        ValidateEnum(minimumSeparationUnit, nameof(minimumSeparationUnit));
        ValidateEnum(rankingMetric, nameof(rankingMetric));

        MinimumFrequency = minimumFrequency;
        MaximumFrequency = maximumFrequency;
        MaximumCandidateCount = maximumCandidateCount;
        MinimumSeparation = minimumSeparation;
        MinimumSeparationUnit = minimumSeparationUnit;
        IncludeDc = includeDc;
        IncludeNyquist = includeNyquist;
        RankingMetric = rankingMetric;
    }

    public static PeakDetectionOptions Default { get; } = new();

    public double MinimumFrequency { get; }

    public double? MaximumFrequency { get; }

    public int MaximumCandidateCount { get; }

    public double MinimumSeparation { get; }

    public PeakSeparationUnit MinimumSeparationUnit { get; }

    public bool IncludeDc { get; }

    public bool IncludeNyquist { get; }

    public PeakRankingMetric RankingMetric { get; }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
