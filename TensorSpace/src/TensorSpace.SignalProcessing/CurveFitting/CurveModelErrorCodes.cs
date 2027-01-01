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
}
