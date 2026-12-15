namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

// T2.6.2 (T2.6-PUBLIC-CONTRACTS.md section 5): the goodness-of-fit operation offers
// exactly two independently selectable metrics. Residual energy is NOT offered here -
// it is already authoritative as ResidualDescription.Energy - and mean absolute error
// is NOT offered here either, because it is reachable as DescriptiveStatisticsResult.MeanAbsoluteValue
// on the existing descriptive-statistics surface (Q3).
[Flags]
public enum FitQualitySelection
{
    None = 0,
    TotalSumOfSquares = 1 << 0,
    CoefficientOfDetermination = 1 << 1,
    All = (1 << 2) - 1,
}
