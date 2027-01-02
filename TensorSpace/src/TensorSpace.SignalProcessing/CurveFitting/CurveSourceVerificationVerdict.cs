namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-10: the curve-local verification verdicts. Rejected is the verification stage's
// internal verdict only: a rejected source is published as curve.source_series_mismatch,
// so a successful result never carries it (S-6, §3.6 step 8).
public enum CurveSourceVerificationVerdict
{
    NotRequested = 0,
    VerifiedByRetention = 1,
    ConsistentNotVerified = 2,
    Rejected = 3,
}
