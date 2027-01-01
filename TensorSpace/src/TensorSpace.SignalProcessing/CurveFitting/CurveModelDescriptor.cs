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

    // T7.3 P-11: the polynomial model type declares the two derivative operations additively. The
    // accepted two ids keep their exact spelling and ordering, and the family, model type,
    // coordinate-system, coefficient-convention and schema-version strings are unchanged.
    public const string FirstDerivativeCapabilityId = "evaluate.derivative.first";
    public const string SecondDerivativeCapabilityId = "evaluate.derivative.second";

    private static readonly Version SupportedSchemaVersion = new(1, 0);

    // P-11: the acceptance set is extended at compile time alongside the published capability list,
    // so an unknown capability string is still rejected at construction rather than at runtime.
    private static readonly HashSet<string> SupportedCapabilities =
    [
        ScalarEvaluationCapabilityId,
        BatchEvaluationCapabilityId,
        FirstDerivativeCapabilityId,
        SecondDerivativeCapabilityId,
    ];

    public static CurveModelDescriptor Current { get; } = new(
        SupportedFamilyId,
        SupportedModelTypeId,
        SupportedSchemaVersion,
        [
            ScalarEvaluationCapabilityId,
            BatchEvaluationCapabilityId,
            FirstDerivativeCapabilityId,
            SecondDerivativeCapabilityId,
        ],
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

    // F133: schema 1.0 declares no required features, so a declared feature is rejected rather
    // than silently retained; duplicates and blank identifiers are argument errors.
    private static ImmutableArray<string> CopyRequiredFeatures(IEnumerable<string>? requiredFeatures)
    {
        if (requiredFeatures is null)
        {
            return ImmutableArray<string>.Empty;
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        string? firstUnsupported = null;
        foreach (string? feature in requiredFeatures)
        {
            if (string.IsNullOrWhiteSpace(feature))
            {
                throw new ArgumentException("Required feature identifiers must not be null or whitespace.", nameof(requiredFeatures));
            }

            if (!seen.Add(feature))
            {
                throw new ArgumentException($"Required feature identifier '{feature}' is duplicated.", nameof(requiredFeatures));
            }

            firstUnsupported ??= feature;
        }

        if (firstUnsupported is not null)
        {
            throw new NotSupportedException($"Required feature identifier '{firstUnsupported}' is not supported by schema 1.0.");
        }

        return ImmutableArray<string>.Empty;
    }
}
