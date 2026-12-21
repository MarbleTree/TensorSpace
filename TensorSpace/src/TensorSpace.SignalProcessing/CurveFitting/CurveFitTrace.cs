namespace TensorSpace.SignalProcessing.CurveFitting;

// F129: diagnostic availability is driven by these computed flags, never by the
// stage ordinal alone. RankComputed is set only after the singular values have been
// validated finite and the rank tolerance has itself been computed and validated.
internal sealed class CurveFitTrace
{
    public CurveFitFailureStage Stage { get; set; }

    public bool RankComputed { get; set; }

    public bool ConditionNumberAvailable { get; set; }

    public int NumericalRank { get; set; }

    public double RankTolerance { get; set; }

    public double ConditionNumber { get; set; }
}
