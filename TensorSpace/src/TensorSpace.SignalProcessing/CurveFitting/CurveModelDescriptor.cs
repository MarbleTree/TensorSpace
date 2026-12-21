using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveModelDescriptor
{
    public const string SupportedFamilyId = "tensorspace.signal-model";
    public const string SupportedModelTypeId = "tensorspace.curve-fitting.polynomial";
    public const string SupportedCoordinateSystemId = "tensorspace.curve-fitting.normalized-abscissa.v1";
    public const string SupportedCoefficientConventionId = "tensorspace.curve-fitting.normalized-basis.v1";
    public const string ScalarEvaluationCapabilityId = "evaluate.scalar";
    public const string BatchEvaluationCapabilityId = "evaluate.batch";

    private static readonly Version SupportedSchemaVersion = new(1, 0);

    private static readonly HashSet<string> SupportedCapabilities =
    [
        ScalarEvaluationCapabilityId,
        BatchEvaluationCapabilityId,
    ];

    public static CurveModelDescriptor Current { get; } = new(
        SupportedFamilyId,
        SupportedModelTypeId,
        SupportedSchemaVersion,
        [ScalarEvaluationCapabilityId, BatchEvaluationCapabilityId],
        SupportedCoordinateSystemId,
        SupportedCoefficientConventionId);

    public CurveModelDescriptor(
        string familyId,
        string modelTypeId,
        Version schemaVersion,
        IEnumerable<string> capabilityIds,
        string coordinateSystemId,
        string coefficientConventionId,
        IEnumerable<string>? requiredFeatures = null)
    {
        ValidateSupportedIdentifier(familyId, SupportedFamilyId, nameof(familyId));
        ValidateSupportedIdentifier(modelTypeId, SupportedModelTypeId, nameof(modelTypeId));
        ArgumentNullException.ThrowIfNull(schemaVersion);
        ArgumentNullException.ThrowIfNull(capabilityIds);
        ValidateSupportedIdentifier(coordinateSystemId, SupportedCoordinateSystemId, nameof(coordinateSystemId));
        ValidateSupportedIdentifier(coefficientConventionId, SupportedCoefficientConventionId, nameof(coefficientConventionId));

        if (schemaVersion.Build != -1 || schemaVersion.Revision != -1)
        {
            throw new ArgumentException("Model schema versions contain only major and minor components.", nameof(schemaVersion));
        }

        if (!schemaVersion.Equals(SupportedSchemaVersion))
        {
            throw new NotSupportedException($"Model schema version {schemaVersion} is not supported; supported version is {SupportedSchemaVersion}.");
        }

        FamilyId = familyId;
        ModelTypeId = modelTypeId;
        SchemaVersion = new Version(schemaVersion.ToString());
        CapabilityIds = CopyCapabilityIds(capabilityIds);
        CoordinateSystemId = coordinateSystemId;
        CoefficientConventionId = coefficientConventionId;
        RequiredFeatures = CopyRequiredFeatures(requiredFeatures);
    }

    public string FamilyId { get; }

    public string ModelTypeId { get; }

    public Version SchemaVersion { get; }

    public ImmutableArray<string> CapabilityIds { get; }

    public string CoordinateSystemId { get; }

    public string CoefficientConventionId { get; }

    public ImmutableArray<string> RequiredFeatures { get; }

    private static void ValidateSupportedIdentifier(string value, string supportedValue, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Identifier is required.", parameterName);
        }

        if (!string.Equals(value, supportedValue, StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Identifier '{value}' is not supported for {parameterName}.");
        }
    }

    private static ImmutableArray<string> CopyCapabilityIds(IEnumerable<string> capabilityIds)
    {
        List<string> copied = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (string? capabilityId in capabilityIds)
        {
            if (string.IsNullOrWhiteSpace(capabilityId))
            {
                throw new ArgumentException("Capability identifiers must not be null or whitespace.", nameof(capabilityIds));
            }

            if (!SupportedCapabilities.Contains(capabilityId))
            {
                throw new NotSupportedException($"Capability identifier '{capabilityId}' is not supported.");
            }

            if (!seen.Add(capabilityId))
            {
                throw new ArgumentException($"Capability identifier '{capabilityId}' is duplicated.", nameof(capabilityIds));
            }

            copied.Add(capabilityId);
        }

        if (copied.Count == 0)
        {
            throw new ArgumentException("At least one capability identifier is required.", nameof(capabilityIds));
        }

        copied.Sort(StringComparer.Ordinal);
        return ImmutableArray.CreateRange(copied);
    }

    private static ImmutableArray<string> CopyRequiredFeatures(IEnumerable<string>? requiredFeatures)
    {
        if (requiredFeatures is null)
        {
            return ImmutableArray<string>.Empty;
        }

        ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
        foreach (string feature in requiredFeatures)
        {
            if (string.IsNullOrWhiteSpace(feature))
            {
                throw new ArgumentException("Required features must be non-blank.", nameof(requiredFeatures));
            }

            builder.Add(feature);
        }

        return builder.MoveToImmutable();
    }
}
