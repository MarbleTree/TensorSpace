namespace TensorSpace.SignalProcessing.CurveFitting;

public static class CurveModelErrorCodes
{
    public const string InvalidSnapshot = "curve.invalid_snapshot";
    public const string UnsupportedModelType = "curve.unsupported_model_type";
    public const string UnsupportedSchemaVersion = "curve.unsupported_schema_version";
    public const string UnsupportedFeature = "curve.unsupported_feature";
    public const string InvalidCoordinate = "curve.invalid_coordinate";
    public const string ExtrapolationNotAllowed = "curve.extrapolation_not_allowed";
    public const string NumericalFailure = "curve.numerical_failure";
    public const string CancellationRequested = "curve.cancellation_requested";
    public const string ResourceBudgetExceeded = "curve.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "curve.time_budget_exceeded";

    // T7.3 P-12: additive evaluation-surface codes. curve.extrapolation_not_allowed (rejection) and
    // curve.numerical_failure (failure) already exist above and keep their spelling.
    public const string ExtrapolationEvaluated = "curve.extrapolation_evaluated";
    public const string NonzeroUnderflow = "curve.nonzero_underflow";

    // T7.4 §3.6/§5: additive diagnostics-surface codes. curve.insufficient_samples,
    // curve.non_finite_input, curve.numerical_failure and curve.nonzero_underflow are reused from
    // CurveFitErrorCodes and CurveModelErrorCodes above, not restated. curve.source_series_mismatch
    // is an error code and never a warning (P-17a); curve.r_squared_below_zero is a warning code
    // and never an error code (N-10).
    public const string SourceSeriesMismatch = "curve.source_series_mismatch";
    public const string ResidualSequenceMisaligned = "curve.residual_sequence_misaligned";
    public const string SourceVerificationRequired = "curve.source_verification_required";
    public const string SourceIdentityUnverified = "curve.source_identity_unverified";
    public const string RSquaredBelowZero = "curve.r_squared_below_zero";
}
