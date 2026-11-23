namespace TensorSpace.SignalProcessing.Spectral;

public static class PeakDetectionErrorCodes
{
    public const string InvalidSpectrum = "peak.invalid_spectrum";
    public const string CancellationRequested = "peak.cancellation_requested";
    public const string ResourceBudgetExceeded = "peak.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "peak.time_budget_exceeded";
    public const string ZeroSpectrumWarning = "peak.zero_spectrum";
    public const string FlatSpectrumWarning = "peak.flat_spectrum";
    public const string NoCandidatesWarning = "peak.no_candidates";
}
