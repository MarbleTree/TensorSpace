namespace TensorSpace.SignalProcessing.Preprocessing;

public static class PreprocessingErrorCodes
{
    public const string InvalidAxisKind = "preprocessing.invalid_axis_kind";
    public const string NonFiniteInput = "preprocessing.non_finite_input";
    public const string CancellationRequested = "preprocessing.cancellation_requested";
    public const string ResourceBudgetExceeded = "preprocessing.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "preprocessing.time_budget_exceeded";
    public const string NumericalFailure = "preprocessing.numerical_failure";
}
