namespace TensorSpace.SignalProcessing.Harmonic;

public static class HarmonicModelErrorCodes
{
    public const string InvalidSnapshot = "model.invalid_snapshot";
    public const string UnsupportedModelType = "model.unsupported_model_type";
    public const string UnsupportedSchemaVersion = "model.unsupported_schema_version";
    public const string UnsupportedFeature = "model.unsupported_feature";
    public const string InvalidCoordinate = "model.invalid_coordinate";
    public const string ExtrapolationNotAllowed = "model.extrapolation_not_allowed";
    public const string NumericalFailure = "model.numerical_failure";
    public const string CancellationRequested = "model.cancellation_requested";
    public const string ResourceBudgetExceeded = "model.resource_budget_exceeded";
    public const string TimeBudgetExceeded = "model.time_budget_exceeded";
    public const string SerializationFailure = "model.serialization_failure";
    public const string ExtrapolationEvaluated = "model.extrapolation_evaluated";
}
