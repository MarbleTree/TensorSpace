namespace TensorSpace.SignalProcessing.FourierTransforms;

public static class FourierErrorCodes
{
    public const string EmptyInput = "fourier.empty_input";
    public const string InvalidLength = "fourier.invalid_length";
    public const string UnsupportedLength = "fourier.unsupported_length";
    public const string NonFiniteInput = "fourier.non_finite_input";
    public const string NonFiniteOutput = "fourier.non_finite_output";
    public const string ScaleNotRepresentable = "fourier.scale_not_representable";
    public const string ConjugateSymmetryViolation = "fourier.conjugate_symmetry_violation";
    public const string RealPartNotRepresentable = "fourier.real_part_not_representable";
    public const string FrequencyResolutionInvalid = "fourier.frequency_resolution_invalid";
    public const string InvalidSamplingInterval = "fourier.invalid_sampling_interval";
    public const string CancellationRequested = "fourier.cancellation_requested";
    public const string ResourceBudgetExceeded = "fourier.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "fourier.time_budget_exceeded";
    public const string BackendUnavailable = "fourier.backend_unavailable";
    public const string NumericalFailure = "fourier.numerical_failure";
}
