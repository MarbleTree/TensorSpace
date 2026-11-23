namespace TensorSpace.Core.Metadata;

public sealed record AlgorithmDescriptor
{
    public AlgorithmDescriptor(
        string id,
        Version version,
        AlgorithmCapability capability,
        string requiredSamplingAssumption,
        string optionsSchemaVersion,
        string outputSchemaVersion)
    {
        ValidateEnum(capability, nameof(capability));

        Id = NormalizeRequired(id, nameof(id));
        Version = version ?? throw new ArgumentNullException(nameof(version));
        Capability = capability;
        RequiredSamplingAssumption = NormalizeRequired(requiredSamplingAssumption, nameof(requiredSamplingAssumption));
        OptionsSchemaVersion = NormalizeRequired(optionsSchemaVersion, nameof(optionsSchemaVersion));
        OutputSchemaVersion = NormalizeRequired(outputSchemaVersion, nameof(outputSchemaVersion));
    }

    public string Id { get; }

    public Version Version { get; }

    public AlgorithmCapability Capability { get; }

    public string RequiredSamplingAssumption { get; }

    public string OptionsSchemaVersion { get; }

    public string OutputSchemaVersion { get; }

    private static string NormalizeRequired(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value is required.", paramName);
        }

        return value.Trim();
    }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
