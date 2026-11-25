namespace TensorSpace.SignalProcessing.Smoothing;

public static class SmoothingErrorCodes
{
    public const string InvalidAxisKind = "smoothing.invalid_axis_kind";
    public const string NonFiniteInput = "smoothing.non_finite_input";
    public const string WindowExceedsInput = "smoothing.window_exceeds_input";
    public const string CancellationRequested = "smoothing.cancellation_requested";
    public const string ResourceBudgetExceeded = "smoothing.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "smoothing.time_budget_exceeded";
    public const string NumericalFailure = "smoothing.numerical_failure";
}
