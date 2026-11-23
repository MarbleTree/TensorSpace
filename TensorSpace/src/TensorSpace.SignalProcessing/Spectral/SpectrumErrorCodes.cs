namespace TensorSpace.SignalProcessing.Spectral;

public static class SpectrumErrorCodes
{
    public const string InvalidAxisKind = "spectral.invalid_axis_kind";
    public const string InvalidWindowLength = "spectral.invalid_window_length";
    public const string NonFiniteInput = "spectral.non_finite_input";
    public const string ZeroCoherentGain = "spectral.zero_coherent_gain";
    public const string ZeroWindowEnergy = "spectral.zero_window_energy";
    public const string CancellationRequested = "spectral.cancellation_requested";
    public const string ResourceBudgetExceeded = "spectral.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "spectral.time_budget_exceeded";
    public const string NumericalFailure = "spectral.numerical_failure";
}
