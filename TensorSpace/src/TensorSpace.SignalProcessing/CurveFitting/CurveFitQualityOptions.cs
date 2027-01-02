namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-1/P-1a: the accepted eager validation policy (F144/F164 remedy, as in CurveFitOptions
// and DescriptiveStatisticsOptions). Both members are validated constructor parameters, so both
// accessors are read-only: a record whose accessors are { get; } cannot be modified by a
// with-expression, and no caller can hand the operation an options value the constructor did
// not validate. The analysis entry point re-checks the same two rules defensively.
public sealed record CurveFitQualityOptions
{
    public CurveFitQualityOptions(
        CurveFitQualitySelection metricSelection = CurveFitQualitySelection.All,
        CurveSourceVerificationMode sourceVerification = CurveSourceVerificationMode.Automatic)
    {
        if ((metricSelection & ~CurveFitQualitySelection.All) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(metricSelection),
                metricSelection,
                "Unknown curve goodness-of-fit selection bits are not supported.");
        }

        if (!Enum.IsDefined(sourceVerification))
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourceVerification),
                sourceVerification,
                "Unsupported curve source-verification mode.");
        }

        MetricSelection = metricSelection;
        SourceVerification = sourceVerification;
    }

    public CurveFitQualitySelection MetricSelection { get; }

    public CurveSourceVerificationMode SourceVerification { get; }
}
