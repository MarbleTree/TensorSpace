namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed record CurveFitOptions
{
    public CurveFitOptions(
        int degree = 1,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject,
        bool retainSource = false)
    {
        // F132 (D-24): the degree is not eagerly validated. Every unsupported degree, including
        // a negative one, is reported by the regressor as the curve.invalid_degree error code.
        if (!Enum.IsDefined(illConditioningPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(illConditioningPolicy), illConditioningPolicy, "Unsupported ill-conditioning policy.");
        }

        Degree = degree;
        IllConditioningPolicy = illConditioningPolicy;
        RetainSource = retainSource;
        SingularValueRetention = CurveSingularValueRetention.None;
    }

    public int Degree { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public bool RetainSource { get; }

    // T7.2 P-1/F144: the accepted constructor signature is not extended positionally, so the additive
    // retention API is the record with-expression (options with { SingularValueRetention = ... }).
    // The field is init-only, so a with-expression may derive a new record but no assignment can
    // mutate an options record a published result already carries. A with-expression still bypasses
    // the constructor, so the regressor validates this enum at the accepted entry-point
    // programming-error position instead (T7.2-CP0-DESIGN.md P-1).
    public CurveSingularValueRetention SingularValueRetention { get; init; } = CurveSingularValueRetention.None;
}
