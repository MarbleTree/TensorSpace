namespace TensorSpace.SignalProcessing.Windows;

public static class WindowErrorCodes
{
    public const string InvalidInput = "window.invalid_input";
    public const string NonFiniteInput = "window.non_finite_input";
    public const string CancellationRequested = "window.cancellation_requested";
    public const string ResourceBudgetExceeded = "window.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "window.time_budget_exceeded";
    public const string NumericalFailure = "window.numerical_failure";
}
