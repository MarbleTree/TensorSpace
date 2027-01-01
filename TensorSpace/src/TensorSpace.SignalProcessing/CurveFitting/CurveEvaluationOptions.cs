namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.3 P-1: the evaluation policy switch follows the accepted CurveFitOptions record pattern
// (accepted F144 remedy). The single member is init-only, so a with-expression may derive a new
// options value but nothing can mutate an options record a published result already carries.
// P-2: the record carries no domain, no tolerance, no derivative order and no unit; the caller
// defined alternative evaluation domain (U-2) stays deferred and is not realized by a field here.
public sealed record CurveEvaluationOptions
{
    public CurveEvaluationOptions(
        bool allowExtrapolation = false)
    {
        AllowExtrapolation = allowExtrapolation;
    }

    // P-1: false is the default, so every accepted call site keeps its accepted behaviour.
    public bool AllowExtrapolation { get; init; } = false;
}
