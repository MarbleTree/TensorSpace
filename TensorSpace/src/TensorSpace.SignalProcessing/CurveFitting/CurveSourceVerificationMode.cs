namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-4: the curve-local source-verification modes, ordered by strength of demand and
// not by cost. ReferenceIdentity never falls back to the predicate (S-4b) and
// ConsistencyPredicate never reports identity (S-2). NotRequested means the operation must
// not depend on the source at all, which step 2 of the entry-point order enforces (S-4a).
public enum CurveSourceVerificationMode
{
    NotRequested = 0,
    ConsistencyPredicate = 1,
    ReferenceIdentity = 2,
    Automatic = 3,
}
