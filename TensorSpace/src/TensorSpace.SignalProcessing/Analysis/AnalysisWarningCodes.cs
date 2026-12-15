namespace TensorSpace.SignalProcessing.Analysis;

public static class AnalysisWarningCodes
{
    public const string NonzeroUnderflow = "analysis.nonzero_underflow";
    public const string RSquaredBelowZero = "analysis.r_squared_below_zero";

    // T2.6.2 (Q8 approved): source-dependent metrics were published under the
    // explicitly selected residual-consistency tier, so identity is unestablished.
    public const string SourceIdentityUnverified = "analysis.source_identity_unverified";
}
