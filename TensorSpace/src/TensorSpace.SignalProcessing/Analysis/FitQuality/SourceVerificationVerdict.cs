namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

// T2.6.2 (Q5 accepted): the three verification verdicts. There is deliberately no
// VerifiedByConsistencyPredicate verdict - the residual-consistency predicate can
// only ever label a series as consistent, never as the consumed source.
public enum SourceVerificationVerdict
{
    // Tier 1 passed: the supplied series is the very immutable SampledSeries
    // instance the fit consumed (reference equality).
    VerifiedByReferenceIdentity = 0,

    // Tier 0 passed: sampling metadata matched and the bitwise residual-consistency
    // predicate held for every index. Identity remains unestablished, so the
    // published metrics are labelled consistent, never verified diagnostics of the
    // original source (analysis.source_identity_unverified is emitted).
    ConsistentNotVerified = 1,

    // Verification failed. When a source-dependent metric is requested this verdict
    // is never published: the operation fails hard with
    // analysis.source_series_mismatch instead, because mathematical undefinedness
    // is reserved for genuinely undefined quantities and is never used to hide an
    // input mismatch (Q5). It is only published for an explicitly requested
    // informational ConsistencyPredicate check with no source-dependent metric
    // selected.
    Rejected = 2,
}
