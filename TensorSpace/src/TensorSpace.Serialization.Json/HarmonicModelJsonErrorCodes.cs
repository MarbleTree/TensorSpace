using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.Serialization.Json;

public static class HarmonicModelJsonErrorCodes
{
    public const string SerializationFailure = HarmonicModelErrorCodes.SerializationFailure;
    public const string UnsupportedFormatId = "model.unsupported_format_id";
    public const string UnsupportedFormatVersion = "model.unsupported_format_version";
    public const string UnsupportedModelType = HarmonicModelErrorCodes.UnsupportedModelType;
    public const string UnsupportedSchemaVersion = HarmonicModelErrorCodes.UnsupportedSchemaVersion;
    public const string UnsupportedConvention = "model.unsupported_convention";
    public const string UnsupportedFeature = HarmonicModelErrorCodes.UnsupportedFeature;
    public const string InvalidSnapshot = HarmonicModelErrorCodes.InvalidSnapshot;
    public const string PayloadTooLarge = "model.payload_too_large";
    public const string ComponentLimitExceeded = "model.component_limit_exceeded";
}
