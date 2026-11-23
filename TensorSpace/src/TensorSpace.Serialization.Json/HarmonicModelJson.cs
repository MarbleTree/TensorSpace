using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.Serialization.Json;

public static class HarmonicModelJson
{
    public const string SupportedFormatId = "tensorspace.model-snapshot";
    public const int SupportedFormatMajorVersion = 1;
    public const int SupportedFormatMinorVersion = 0;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static NumericResult<string> Serialize(HarmonicModelSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        try
        {
            ValidateSnapshotStrings(snapshot);
            ArrayBufferWriter<byte> buffer = new();
            using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = false }))
            {
                WriteSnapshot(writer, snapshot);
            }

            return NumericResult<string>.Success(Encoding.UTF8.GetString(buffer.WrittenSpan));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            return Failure<string>(
                HarmonicModelJsonErrorCodes.SerializationFailure,
                "The snapshot could not be represented by the supported JSON format.");
        }
    }

    public static NumericResult<HarmonicModelSnapshot> Deserialize(
        string json,
        HarmonicModelJsonOptions? options = null)
    {
        if (json is null)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.SerializationFailure,
                "A JSON payload is required.");
        }

        options ??= HarmonicModelJsonOptions.Default;
        if (json.Length > options.MaximumPayloadBytes)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.PayloadTooLarge,
                $"The UTF-8 JSON payload exceeds the configured {options.MaximumPayloadBytes}-byte limit.");
        }

        byte[] utf8Payload;
        try
        {
            int payloadByteCount = StrictUtf8.GetByteCount(json);
            if (payloadByteCount > options.MaximumPayloadBytes)
            {
                return Failure<HarmonicModelSnapshot>(
                    HarmonicModelJsonErrorCodes.PayloadTooLarge,
                    $"The UTF-8 JSON payload is {payloadByteCount} bytes; the configured limit is {options.MaximumPayloadBytes} bytes.");
            }

            utf8Payload = StrictUtf8.GetBytes(json);
        }
        catch (EncoderFallbackException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.SerializationFailure,
                "The JSON payload contains invalid UTF-16 text and cannot be encoded as UTF-8.");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(
                utf8Payload,
                new JsonDocumentOptions { MaxDepth = options.MaximumDepth });
            return ReadSnapshot(document.RootElement, options);
        }
        catch (JsonException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.SerializationFailure,
                "The JSON payload is malformed or exceeds the configured nesting-depth limit.");
        }
        catch (HarmonicModelJsonException exception)
        {
            return Failure<HarmonicModelSnapshot>(exception.ErrorCode, exception.Message);
        }
        catch (ArgumentException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.InvalidSnapshot,
                "A model or provenance field violates its documented validation rules.");
        }
        catch (NotSupportedException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.InvalidSnapshot,
                "A model or provenance field uses an unsupported value.");
        }
        catch (OverflowException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.InvalidSnapshot,
                "A model or provenance field is outside its supported numeric range.");
        }
        catch (InvalidOperationException)
        {
            return Failure<HarmonicModelSnapshot>(
                HarmonicModelJsonErrorCodes.SerializationFailure,
                "The JSON payload has an invalid structure or value type.");
        }
    }

    private static void WriteSnapshot(Utf8JsonWriter writer, HarmonicModelSnapshot snapshot)
    {
        HarmonicModelDescriptor descriptor = snapshot.Descriptor;
        HarmonicModelParameters parameters = snapshot.Parameters;

        writer.WriteStartObject();
        writer.WriteString("formatId", SupportedFormatId);
        writer.WritePropertyName("formatVersion");
        WriteVersion(writer, SupportedFormatMajorVersion, SupportedFormatMinorVersion);
        writer.WritePropertyName("requiredFeatures");
        WriteStrings(writer, descriptor.RequiredFeatures);
        writer.WritePropertyName("model");
        writer.WriteStartObject();
        writer.WriteString("familyId", descriptor.FamilyId);
        writer.WriteString("modelTypeId", descriptor.ModelTypeId);
        writer.WritePropertyName("schemaVersion");
        WriteVersion(writer, descriptor.SchemaVersion.Major, descriptor.SchemaVersion.Minor);
        writer.WritePropertyName("capabilityIds");
        WriteStrings(writer, descriptor.CapabilityIds);
        writer.WriteString("coordinateSystemId", descriptor.CoordinateSystemId);
        writer.WriteString("coefficientConventionId", descriptor.CoefficientConventionId);
        writer.WritePropertyName("parameters");
        WriteParameters(writer, parameters);

        if (snapshot.FitProvenance is not null)
        {
            writer.WritePropertyName("fitProvenance");
            WriteFitProvenance(writer, snapshot.FitProvenance);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteParameters(Utf8JsonWriter writer, HarmonicModelParameters parameters)
    {
        writer.WriteStartObject();
        writer.WriteNumber("trainingSampleCount", parameters.TrainingSampleCount);
        writer.WriteNumber("centerSampleIndex", parameters.CenterSampleIndex);
        writer.WritePropertyName("sampleInterval");
        writer.WriteStartObject();
        writer.WriteNumber("value", parameters.SampleInterval);
        writer.WriteString("unit", parameters.SampleIntervalUnit);
        writer.WriteEndObject();
        writer.WriteString("valueUnit", parameters.ValueUnit);
        writer.WriteNumber("interceptAtCenter", parameters.InterceptAtCenter);
        if (parameters.LinearTrendSlopePerSample is double slope)
        {
            writer.WriteNumber("linearTrendSlopePerSample", slope);
        }
        else
        {
            writer.WriteNull("linearTrendSlopePerSample");
        }

        writer.WritePropertyName("harmonics");
        writer.WriteStartArray();
        foreach (HarmonicModelComponent component in parameters.Harmonics)
        {
            writer.WriteStartObject();
            writer.WriteNumber("frequencyCyclesPerSample", component.FrequencyCyclesPerSample);
            writer.WriteNumber("cosineCoefficient", component.CosineCoefficient);
            writer.WriteNumber("sineCoefficient", component.SineCoefficient);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteFitProvenance(Utf8JsonWriter writer, HarmonicFitProvenance provenance)
    {
        AlgorithmDescriptor algorithm = provenance.AlgorithmDescriptor;
        writer.WriteStartObject();
        writer.WritePropertyName("algorithmDescriptor");
        writer.WriteStartObject();
        writer.WriteString("id", algorithm.Id);
        writer.WriteString("version", algorithm.Version.ToString());
        writer.WriteString("capability", algorithm.Capability.ToString());
        writer.WriteString("requiredSamplingAssumption", algorithm.RequiredSamplingAssumption);
        writer.WriteString("optionsSchemaVersion", algorithm.OptionsSchemaVersion);
        writer.WriteString("outputSchemaVersion", algorithm.OutputSchemaVersion);
        writer.WriteEndObject();
        writer.WriteNumber("sampleCount", provenance.SampleCount);
        writer.WriteNumber("sampleInterval", provenance.SampleInterval);
        writer.WriteString("sampleIntervalUnit", provenance.SampleIntervalUnit);
        writer.WriteString("frequencyUnit", provenance.FrequencyUnit);
        writer.WriteNumber("centerSampleIndex", provenance.CenterSampleIndex);
        writer.WriteNumber("parameterCount", provenance.ParameterCount);
        writer.WriteNumber("numericalRank", provenance.NumericalRank);
        writer.WriteNumber("rankTolerance", provenance.RankTolerance);
        writer.WriteNumber("conditionNumber", provenance.ConditionNumber);
        writer.WriteString("illConditioningPolicy", provenance.IllConditioningPolicy.ToString());
        writer.WriteString("solverName", provenance.SolverName);
        writer.WriteString("solverVersion", provenance.SolverVersion);
        writer.WritePropertyName("warnings");
        writer.WriteStartArray();
        foreach (NumericWarning warning in provenance.Warnings)
        {
            writer.WriteStartObject();
            writer.WriteString("code", warning.Code);
            writer.WriteString("message", warning.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteVersion(Utf8JsonWriter writer, int major, int minor)
    {
        writer.WriteStartObject();
        writer.WriteNumber("major", major);
        writer.WriteNumber("minor", minor);
        writer.WriteEndObject();
    }

    private static void WriteStrings(Utf8JsonWriter writer, IEnumerable<string> values)
    {
        writer.WriteStartArray();
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static void ValidateSnapshotStrings(HarmonicModelSnapshot snapshot)
    {
        HarmonicModelDescriptor descriptor = snapshot.Descriptor;
        ValidateUtf8String(descriptor.FamilyId);
        ValidateUtf8String(descriptor.ModelTypeId);
        ValidateUtf8String(descriptor.CoordinateSystemId);
        ValidateUtf8String(descriptor.CoefficientConventionId);
        foreach (string capability in descriptor.CapabilityIds)
        {
            ValidateUtf8String(capability);
        }

        foreach (string feature in descriptor.RequiredFeatures)
        {
            ValidateUtf8String(feature);
        }

        HarmonicModelParameters parameters = snapshot.Parameters;
        ValidateUtf8String(parameters.SampleIntervalUnit);
        ValidateUtf8String(parameters.ValueUnit);
        if (snapshot.FitProvenance is not HarmonicFitProvenance provenance)
        {
            return;
        }

        AlgorithmDescriptor algorithm = provenance.AlgorithmDescriptor;
        ValidateUtf8String(algorithm.Id);
        ValidateUtf8String(algorithm.RequiredSamplingAssumption);
        ValidateUtf8String(algorithm.OptionsSchemaVersion);
        ValidateUtf8String(algorithm.OutputSchemaVersion);
        ValidateUtf8String(provenance.SampleIntervalUnit);
        ValidateUtf8String(provenance.SolverName);
        ValidateUtf8String(provenance.SolverVersion);
        foreach (NumericWarning warning in provenance.Warnings)
        {
            ValidateUtf8String(warning.Code);
            ValidateUtf8String(warning.Message);
        }
    }

    private static void ValidateUtf8String(string value)
    {
        _ = StrictUtf8.GetByteCount(value);
    }

    private static NumericResult<HarmonicModelSnapshot> ReadSnapshot(JsonElement root, HarmonicModelJsonOptions options)
    {
        Dictionary<string, JsonElement> rootProperties = ReadObject(root, "$");
        string formatId = ReadString(rootProperties, "formatId", "$");
        if (!string.Equals(formatId, SupportedFormatId, StringComparison.Ordinal))
        {
            throw Error(HarmonicModelJsonErrorCodes.UnsupportedFormatId, $"Format identifier '{formatId}' is not supported.");
        }

        Version formatVersion = ReadVersion(rootProperties, "formatVersion", "$");
        if (formatVersion.Major != SupportedFormatMajorVersion || formatVersion.Minor < SupportedFormatMinorVersion)
        {
            throw Error(
                HarmonicModelJsonErrorCodes.UnsupportedFormatVersion,
                $"Format version {formatVersion} is not supported; supported major version is {SupportedFormatMajorVersion}.");
        }

        bool allowUnknownOptionalFields = formatVersion.Minor > SupportedFormatMinorVersion;
        ValidateKnownProperties(
            rootProperties,
            ["formatId", "formatVersion", "requiredFeatures", "model"],
            allowUnknownOptionalFields,
            "$");

        JsonElement requiredFeaturesElement = Required(rootProperties, "requiredFeatures", "$");
        string[] requiredFeatures = ReadStringArray(requiredFeaturesElement, "$.requiredFeatures");
        if (requiredFeatures.Length > 0)
        {
            throw Error(
                HarmonicModelJsonErrorCodes.UnsupportedFeature,
                $"Required feature '{requiredFeatures[0]}' is not supported by format version {SupportedFormatMajorVersion}.{SupportedFormatMinorVersion}.");
        }

        JsonElement modelElement = Required(rootProperties, "model", "$");
        Dictionary<string, JsonElement> modelProperties = ReadObject(modelElement, "$.model");
        ValidateKnownProperties(
            modelProperties,
            [
                "familyId", "modelTypeId", "schemaVersion", "capabilityIds", "coordinateSystemId",
                "coefficientConventionId", "parameters", "fitProvenance",
            ],
            allowUnknownOptionalFields,
            "$.model");

        string familyId = ReadString(modelProperties, "familyId", "$.model");
        string modelTypeId = ReadString(modelProperties, "modelTypeId", "$.model");
        if (!string.Equals(familyId, HarmonicModelDescriptor.SupportedFamilyId, StringComparison.Ordinal)
            || !string.Equals(modelTypeId, HarmonicModelDescriptor.SupportedModelTypeId, StringComparison.Ordinal))
        {
            throw Error(
                HarmonicModelJsonErrorCodes.UnsupportedModelType,
                $"Model family/type '{familyId}'/'{modelTypeId}' is not supported.");
        }

        Version schemaVersion = ReadVersion(modelProperties, "schemaVersion", "$.model");
        if (!schemaVersion.Equals(new Version(1, 0)))
        {
            throw Error(
                HarmonicModelJsonErrorCodes.UnsupportedSchemaVersion,
                $"Model schema version {schemaVersion} is not supported; supported version is 1.0.");
        }

        string coordinateSystemId = ReadString(modelProperties, "coordinateSystemId", "$.model");
        string coefficientConventionId = ReadString(modelProperties, "coefficientConventionId", "$.model");
        if (!string.Equals(coordinateSystemId, HarmonicModelDescriptor.SupportedCoordinateSystemId, StringComparison.Ordinal)
            || !string.Equals(coefficientConventionId, HarmonicModelDescriptor.SupportedCoefficientConventionId, StringComparison.Ordinal))
        {
            throw Error(
                HarmonicModelJsonErrorCodes.UnsupportedConvention,
                "The coordinate system or coefficient convention is not supported.");
        }

        string[] capabilityIds = ReadStringArray(Required(modelProperties, "capabilityIds", "$.model"), "$.model.capabilityIds");
        HashSet<string> uniqueCapabilities = new(StringComparer.Ordinal);
        foreach (string capabilityId in capabilityIds)
        {
            if (!uniqueCapabilities.Add(capabilityId))
            {
                throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"Capability identifier '{capabilityId}' is duplicated.");
            }

            if (capabilityId != HarmonicModelDescriptor.ScalarEvaluationCapabilityId
                && capabilityId != HarmonicModelDescriptor.BatchEvaluationCapabilityId)
            {
                throw Error(HarmonicModelJsonErrorCodes.UnsupportedFeature, $"Capability identifier '{capabilityId}' is not supported.");
            }
        }

        HarmonicModelDescriptor descriptor;
        try
        {
            descriptor = new HarmonicModelDescriptor(
                familyId,
                modelTypeId,
                schemaVersion,
                capabilityIds,
                coordinateSystemId,
                coefficientConventionId,
                requiredFeatures);
        }
        catch (ArgumentException)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "The model descriptor is invalid.");
        }
        catch (NotSupportedException)
        {
            throw Error(HarmonicModelJsonErrorCodes.UnsupportedFeature, "The model descriptor contains an unsupported capability or feature.");
        }

        JsonElement parametersElement = Required(modelProperties, "parameters", "$.model");
        HarmonicModelParameters parameters = ReadParameters(parametersElement, options, allowUnknownOptionalFields);

        HarmonicFitProvenance? provenance = null;
        if (modelProperties.TryGetValue("fitProvenance", out JsonElement provenanceElement))
        {
            provenance = ReadFitProvenance(provenanceElement, parameters, allowUnknownOptionalFields);
        }

        try
        {
            return NumericResult<HarmonicModelSnapshot>.Success(new HarmonicModelSnapshot(descriptor, parameters, provenance));
        }
        catch (ArgumentException)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "Fit provenance is inconsistent with the model parameters.");
        }
    }

    private static HarmonicModelParameters ReadParameters(
        JsonElement element,
        HarmonicModelJsonOptions options,
        bool allowUnknownOptionalFields)
    {
        Dictionary<string, JsonElement> properties = ReadObject(element, "$.model.parameters");
        ValidateKnownProperties(
            properties,
            [
                "trainingSampleCount", "centerSampleIndex", "sampleInterval", "valueUnit", "interceptAtCenter",
                "linearTrendSlopePerSample", "harmonics",
            ],
            allowUnknownOptionalFields,
            "$.model.parameters");

        int trainingSampleCount = ReadInt32(properties, "trainingSampleCount", "$.model.parameters");
        double centerSampleIndex = ReadNumber(properties, "centerSampleIndex", "$.model.parameters");
        Dictionary<string, JsonElement> intervalProperties = ReadObject(
            Required(properties, "sampleInterval", "$.model.parameters"),
            "$.model.parameters.sampleInterval");
        ValidateKnownProperties(intervalProperties, ["value", "unit"], allowUnknownOptionalFields, "$.model.parameters.sampleInterval");
        double sampleInterval = ReadNumber(intervalProperties, "value", "$.model.parameters.sampleInterval");
        string sampleIntervalUnit = ReadString(intervalProperties, "unit", "$.model.parameters.sampleInterval");
        string valueUnit = ReadString(properties, "valueUnit", "$.model.parameters");
        double interceptAtCenter = ReadNumber(properties, "interceptAtCenter", "$.model.parameters");
        double? linearTrendSlope = ReadNullableNumber(properties, "linearTrendSlopePerSample", "$.model.parameters");

        JsonElement harmonicsElement = Required(properties, "harmonics", "$.model.parameters");
        if (harmonicsElement.ValueKind != JsonValueKind.Array)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, "'$.model.parameters.harmonics' must be an array.");
        }

        int harmonicCount = harmonicsElement.GetArrayLength();
        if (harmonicCount > options.MaximumHarmonicComponents)
        {
            throw Error(
                HarmonicModelJsonErrorCodes.ComponentLimitExceeded,
                $"The payload contains {harmonicCount} harmonic components; the configured limit is {options.MaximumHarmonicComponents}.");
        }

        List<HarmonicModelComponent> harmonics = new(harmonicCount);
        int index = 0;
        foreach (JsonElement harmonicElement in harmonicsElement.EnumerateArray())
        {
            string path = $"$.model.parameters.harmonics[{index}]";
            Dictionary<string, JsonElement> harmonicProperties = ReadObject(harmonicElement, path);
            ValidateKnownProperties(
                harmonicProperties,
                ["frequencyCyclesPerSample", "cosineCoefficient", "sineCoefficient"],
                allowUnknownOptionalFields,
                path);

            double frequency = ReadNumber(harmonicProperties, "frequencyCyclesPerSample", path);
            double cosine = ReadNumber(harmonicProperties, "cosineCoefficient", path);
            double sine = ReadNumber(harmonicProperties, "sineCoefficient", path);
            try
            {
                harmonics.Add(new HarmonicModelComponent(frequency, cosine, sine));
            }
            catch (ArgumentOutOfRangeException)
            {
                throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"Harmonic component at {path} has an invalid frequency or coefficient.");
            }

            index++;
        }

        try
        {
            return new HarmonicModelParameters(
                trainingSampleCount,
                centerSampleIndex,
                sampleInterval,
                sampleIntervalUnit,
                valueUnit,
                interceptAtCenter,
                linearTrendSlope,
                harmonics);
        }
        catch (ArgumentException)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "Model parameters violate the supported sample, unit, frequency, or coefficient rules.");
        }
    }

    private static HarmonicFitProvenance ReadFitProvenance(
        JsonElement element,
        HarmonicModelParameters parameters,
        bool allowUnknownOptionalFields)
    {
        Dictionary<string, JsonElement> properties = ReadObject(element, "$.model.fitProvenance");
        ValidateKnownProperties(
            properties,
            [
                "algorithmDescriptor", "sampleCount", "sampleInterval", "sampleIntervalUnit", "frequencyUnit",
                "centerSampleIndex", "parameterCount", "numericalRank", "rankTolerance", "conditionNumber",
                "illConditioningPolicy", "solverName", "solverVersion", "warnings",
            ],
            allowUnknownOptionalFields,
            "$.model.fitProvenance");

        AlgorithmDescriptor algorithm = ReadAlgorithmDescriptor(
            Required(properties, "algorithmDescriptor", "$.model.fitProvenance"),
            allowUnknownOptionalFields);
        int sampleCount = ReadInt32(properties, "sampleCount", "$.model.fitProvenance");
        double sampleInterval = ReadNumber(properties, "sampleInterval", "$.model.fitProvenance");
        string sampleIntervalUnit = ReadString(properties, "sampleIntervalUnit", "$.model.fitProvenance");
        string frequencyUnit = ReadString(properties, "frequencyUnit", "$.model.fitProvenance");
        if (!string.Equals(frequencyUnit, "cycles per sample", StringComparison.Ordinal))
        {
            throw Error(HarmonicModelJsonErrorCodes.UnsupportedConvention, "Fit provenance frequencyUnit must be 'cycles per sample'.");
        }

        double centerSampleIndex = ReadNumber(properties, "centerSampleIndex", "$.model.fitProvenance");
        int parameterCount = ReadInt32(properties, "parameterCount", "$.model.fitProvenance");
        int numericalRank = ReadInt32(properties, "numericalRank", "$.model.fitProvenance");
        double rankTolerance = ReadNumber(properties, "rankTolerance", "$.model.fitProvenance");
        double conditionNumber = ReadNumber(properties, "conditionNumber", "$.model.fitProvenance");
        IllConditioningPolicy policy = ReadIllConditioningPolicy(properties, "illConditioningPolicy", "$.model.fitProvenance");
        string solverName = ReadString(properties, "solverName", "$.model.fitProvenance");
        string solverVersion = ReadString(properties, "solverVersion", "$.model.fitProvenance");
        ImmutableArray<NumericWarning> warnings = ReadWarnings(
            Required(properties, "warnings", "$.model.fitProvenance"),
            allowUnknownOptionalFields);

        if (policy == IllConditioningPolicy.Reject
            && warnings.Any(warning => warning.Code == HarmonicFitErrorCodes.IllConditioned))
        {
            throw Error(
                HarmonicModelJsonErrorCodes.InvalidSnapshot,
                "A successful fit cannot use the Reject policy and carry an ill-conditioning success warning.");
        }

        if (sampleCount != parameters.TrainingSampleCount
            || sampleInterval != parameters.SampleInterval
            || !string.Equals(sampleIntervalUnit.Trim(), parameters.SampleIntervalUnit, StringComparison.Ordinal)
            || centerSampleIndex != parameters.CenterSampleIndex)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "Fit provenance sample metadata does not match model parameters.");
        }

        try
        {
            return new HarmonicFitProvenance(
                algorithm,
                sampleCount,
                sampleInterval,
                sampleIntervalUnit,
                centerSampleIndex,
                parameterCount,
                numericalRank,
                rankTolerance,
                conditionNumber,
                policy,
                solverName,
                solverVersion,
                warnings);
        }
        catch (ArgumentException)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "Fit provenance fields are invalid or inconsistent.");
        }
    }

    private static AlgorithmDescriptor ReadAlgorithmDescriptor(JsonElement element, bool allowUnknownOptionalFields)
    {
        Dictionary<string, JsonElement> properties = ReadObject(element, "$.model.fitProvenance.algorithmDescriptor");
        ValidateKnownProperties(
            properties,
            ["id", "version", "capability", "requiredSamplingAssumption", "optionsSchemaVersion", "outputSchemaVersion"],
            allowUnknownOptionalFields,
            "$.model.fitProvenance.algorithmDescriptor");

        string versionText = ReadString(properties, "version", "$.model.fitProvenance.algorithmDescriptor");
        if (!Version.TryParse(versionText, out Version? version))
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "The provenance algorithm version is not a valid .NET version value.");
        }

        AlgorithmCapability capability = ReadAlgorithmCapability(properties, "capability", "$.model.fitProvenance.algorithmDescriptor");
        try
        {
            return new AlgorithmDescriptor(
                ReadString(properties, "id", "$.model.fitProvenance.algorithmDescriptor"),
                version,
                capability,
                ReadString(properties, "requiredSamplingAssumption", "$.model.fitProvenance.algorithmDescriptor"),
                ReadString(properties, "optionsSchemaVersion", "$.model.fitProvenance.algorithmDescriptor"),
                ReadString(properties, "outputSchemaVersion", "$.model.fitProvenance.algorithmDescriptor"));
        }
        catch (ArgumentException)
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, "The provenance algorithm descriptor is invalid.");
        }
    }

    private static ImmutableArray<NumericWarning> ReadWarnings(JsonElement element, bool allowUnknownOptionalFields)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, "'$.model.fitProvenance.warnings' must be an array.");
        }

        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>(element.GetArrayLength());
        int index = 0;
        foreach (JsonElement warningElement in element.EnumerateArray())
        {
            string path = $"$.model.fitProvenance.warnings[{index}]";
            Dictionary<string, JsonElement> properties = ReadObject(warningElement, path);
            ValidateKnownProperties(properties, ["code", "message"], allowUnknownOptionalFields, path);
            try
            {
                warnings.Add(new NumericWarning(
                    ReadString(properties, "code", path),
                    ReadString(properties, "message", path)));
            }
            catch (ArgumentException)
            {
                throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"Warning at {path} is invalid.");
            }

            index++;
        }

        return warnings.MoveToImmutable();
    }

    private static AlgorithmCapability ReadAlgorithmCapability(
        Dictionary<string, JsonElement> properties,
        string propertyName,
        string path)
    {
        string value = ReadString(properties, propertyName, path);
        return value switch
        {
            nameof(AlgorithmCapability.Transform) => AlgorithmCapability.Transform,
            nameof(AlgorithmCapability.Decompose) => AlgorithmCapability.Decompose,
            nameof(AlgorithmCapability.Fit) => AlgorithmCapability.Fit,
            nameof(AlgorithmCapability.Predict) => AlgorithmCapability.Predict,
            nameof(AlgorithmCapability.Utility) => AlgorithmCapability.Utility,
            _ => throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"Algorithm capability '{value}' is not recognized."),
        };
    }

    private static IllConditioningPolicy ReadIllConditioningPolicy(
        Dictionary<string, JsonElement> properties,
        string propertyName,
        string path)
    {
        string value = ReadString(properties, propertyName, path);
        return value switch
        {
            nameof(IllConditioningPolicy.Reject) => IllConditioningPolicy.Reject,
            nameof(IllConditioningPolicy.AllowWithWarning) => IllConditioningPolicy.AllowWithWarning,
            _ => throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"Ill-conditioning policy '{value}' is not recognized."),
        };
    }

    private static Version ReadVersion(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        string versionPath = $"{path}.{propertyName}";
        Dictionary<string, JsonElement> versionProperties = ReadObject(Required(properties, propertyName, path), versionPath);
        ValidateKnownProperties(versionProperties, ["major", "minor"], allowUnknownOptionalFields: false, versionPath);
        int major = ReadInt32(versionProperties, "major", versionPath);
        int minor = ReadInt32(versionProperties, "minor", versionPath);
        if (major < 0 || minor < 0)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{versionPath}' major/minor values must be nonnegative integers.");
        }

        return new Version(major, minor);
    }

    private static Dictionary<string, JsonElement> ReadObject(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}' must be an object.");
        }

        Dictionary<string, JsonElement> properties = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!properties.TryAdd(property.Name, property.Value))
            {
                throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}' contains duplicate property '{property.Name}'.");
            }
        }

        return properties;
    }

    private static void ValidateKnownProperties(
        Dictionary<string, JsonElement> properties,
        string[] knownNames,
        bool allowUnknownOptionalFields,
        string path)
    {
        if (allowUnknownOptionalFields)
        {
            return;
        }

        HashSet<string> known = new(knownNames, StringComparer.Ordinal);
        foreach (string name in properties.Keys)
        {
            if (!known.Contains(name))
            {
                throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}' contains unknown field '{name}'.");
            }
        }
    }

    private static JsonElement Required(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        if (!properties.TryGetValue(propertyName, out JsonElement element))
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"Required field '{path}.{propertyName}' is missing.");
        }

        return element;
    }

    private static string ReadString(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        JsonElement element = Required(properties, propertyName, path);
        if (element.ValueKind != JsonValueKind.String)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}.{propertyName}' must be a string.");
        }

        return element.GetString()!;
    }

    private static double ReadNumber(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        JsonElement element = Required(properties, propertyName, path);
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}.{propertyName}' must be a JSON number.");
        }

        if (!element.TryGetDouble(out double value) || !double.IsFinite(value))
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"'{path}.{propertyName}' must be a finite JSON number.");
        }

        return value;
    }

    private static double? ReadNullableNumber(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        JsonElement element = Required(properties, propertyName, path);
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}.{propertyName}' must be null or a JSON number.");
        }

        if (!element.TryGetDouble(out double value) || !double.IsFinite(value))
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"'{path}.{propertyName}' must be null or a finite JSON number.");
        }

        return value;
    }

    private static int ReadInt32(Dictionary<string, JsonElement> properties, string propertyName, string path)
    {
        JsonElement element = Required(properties, propertyName, path);
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}.{propertyName}' must be a JSON integer.");
        }

        if (!element.TryGetInt32(out int value))
        {
            throw Error(HarmonicModelJsonErrorCodes.InvalidSnapshot, $"'{path}.{propertyName}' must be a 32-bit integer.");
        }

        return value;
    }

    private static string[] ReadStringArray(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}' must be an array of strings.");
        }

        string[] values = new string[element.GetArrayLength()];
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw Error(HarmonicModelJsonErrorCodes.SerializationFailure, $"'{path}[{index}]' must be a string.");
            }

            values[index++] = item.GetString()!;
        }

        return values;
    }

    private static HarmonicModelJsonException Error(string errorCode, string message)
    {
        return new HarmonicModelJsonException(errorCode, message);
    }

    private static NumericResult<T> Failure<T>(string errorCode, string errorMessage)
    {
        return NumericResult<T>.Failure(errorCode, errorMessage);
    }

    private sealed class HarmonicModelJsonException(string errorCode, string message) : Exception(message)
    {
        public string ErrorCode { get; } = errorCode;
    }
}
