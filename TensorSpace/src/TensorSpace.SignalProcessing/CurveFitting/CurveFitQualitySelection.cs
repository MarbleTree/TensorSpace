using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-3: the curve-local goodness-of-fit selection vocabulary. The harmonic
// FitQualitySelection vocabulary is deliberately not reused as a type (design §7 C-5);
// the member names follow it so the two surfaces read alike without sharing a carrier.
// ResidualStandardError is absent by design: it is an inference statistic (§8 U-8).
[Flags]
public enum CurveFitQualitySelection
{
    None = 0,
    SumOfResidualSquares = 1 << 0,
    TotalSumOfSquares = 1 << 1,
    CoefficientOfDetermination = 1 << 2,
    MeanAbsoluteError = 1 << 3,
    All = (1 << 4) - 1,
}

// T7.4 §4.4a: the one declared conversion order. Accumulation may be organised by
// selected path, but the conversions always run in this order, so the first
// unrepresentable selected metric is the one that aborts publication (N-11, N-12a).
internal static class CurveFitQualityMetricOrder
{
    internal static readonly ImmutableArray<CurveFitQualitySelection> Conversions =
        ImmutableArray<CurveFitQualitySelection>.Empty
            .Add(CurveFitQualitySelection.SumOfResidualSquares)
            .Add(CurveFitQualitySelection.TotalSumOfSquares)
            .Add(CurveFitQualitySelection.CoefficientOfDetermination)
            .Add(CurveFitQualitySelection.MeanAbsoluteError);
}
