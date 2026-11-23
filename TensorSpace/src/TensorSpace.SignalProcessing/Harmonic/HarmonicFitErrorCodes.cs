namespace TensorSpace.SignalProcessing.Harmonic;

public static class HarmonicFitErrorCodes
{
    public const string InvalidAxisKind = "harmonic.invalid_axis_kind";
    public const string MissingObservation = "harmonic.missing_observation";
    public const string NonFiniteInput = "harmonic.non_finite_input";
    public const string InsufficientSamples = "harmonic.insufficient_samples";
    public const string RankDeficient = "harmonic.rank_deficient";
    public const string IllConditioned = "harmonic.ill_conditioned";
    public const string NumericalFailure = "harmonic.numerical_failure";
    public const string CancellationRequested = "harmonic.cancellation_requested";
    public const string ResourceBudgetExceeded = "harmonic.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "harmonic.time_budget_exceeded";
    public const string PhaseUndefinedWarning = "harmonic.phase_undefined";
    public const string NoResidualDegreesOfFreedomWarning = "harmonic.no_residual_degrees_of_freedom";
}
