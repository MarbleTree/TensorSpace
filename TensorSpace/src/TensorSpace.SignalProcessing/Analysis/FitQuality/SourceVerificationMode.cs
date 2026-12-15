namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

// T2.6.2 (Q2/Q5): the two implemented source-verification tiers. There is no
// "no verification" mode: whenever a source-dependent metric is requested the mode
// is required by the options, and a required identity check is never silently
// downgraded to the weaker residual-consistency predicate. The deferred
// deterministic content-fingerprint tier (tier 2) has no member here (Q6).
public enum SourceVerificationMode
{
    // Tier 0: sampling-metadata match plus the bitwise residual-consistency
    // predicate fl(y'[i] - yHat[i]) == r[i]. A strong necessary condition that is
    // not unique, so it can only ever establish "consistent", never identity.
    ConsistencyPredicate = 0,

    // Tier 1 (Q2 accepted as the smallest reliable contract): the supplied series
    // must be the very immutable SampledSeries instance the fit consumed, compared
    // with reference equality. Opt-in through HarmonicFitOptions.RetainSourceSeries.
    ReferenceIdentity = 1,
}
