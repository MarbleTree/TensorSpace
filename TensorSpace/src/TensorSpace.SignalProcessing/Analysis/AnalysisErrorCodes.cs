namespace TensorSpace.SignalProcessing.Analysis;

public static class AnalysisErrorCodes
{
    public const string InvalidAxisKind = "analysis.invalid_axis_kind";
    public const string InvalidSpectrum = "analysis.invalid_spectrum";
    public const string InvalidBand = "analysis.invalid_band";
    public const string NonFiniteInput = "analysis.non_finite_input";
    public const string InsufficientSamples = "analysis.insufficient_samples";
    public const string NumericalFailure = "analysis.numerical_failure";
    public const string CancellationRequested = "analysis.cancellation_requested";
    public const string ResourceBudgetExceeded = "analysis.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "analysis.time_budget_exceeded";

    // T2.6.2 (Q8 approved): a required source verification failed. This is an
    // input mismatch, never mathematical undefinedness.
    public const string SourceSeriesMismatch = "analysis.source_series_mismatch";
}
