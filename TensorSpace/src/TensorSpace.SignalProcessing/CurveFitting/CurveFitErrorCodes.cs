namespace TensorSpace.SignalProcessing.CurveFitting;

public static class CurveFitErrorCodes
{
    public const string InvalidAxisKind = "curve.invalid_axis_kind";
    public const string MissingObservation = "curve.missing_observation";
    public const string NonFiniteInput = "curve.non_finite_input";
    public const string InsufficientSamples = "curve.insufficient_samples";
    public const string InvalidDegree = "curve.invalid_degree";
    public const string RankDeficient = "curve.rank_deficient";
    public const string IllConditioned = "curve.ill_conditioned";
    public const string NumericalFailure = "curve.numerical_failure";
    public const string CancellationRequested = "curve.cancellation_requested";
    public const string ResourceBudgetExceeded = "curve.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "curve.time_budget_exceeded";
    public const string NonzeroUnderflow = "curve.nonzero_underflow";
}
