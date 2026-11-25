using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.Serialization.Json;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;

namespace TensorSpace.Serialization.Json.Tests;

public class HarmonicModelJsonTests
{
    [Fact]
    public void Serialize_UsesStableUtf8PropertyOrderAndDeterministicBytes()
    {
        HarmonicModelSnapshot snapshot = CreateSnapshot(withProvenance: true);

        NumericResult<string> first = HarmonicModelJson.Serialize(snapshot);
        NumericResult<string> second = HarmonicModelJson.Serialize(snapshot);

        Assert.True(first.IsSuccess, first.IsSuccess ? string.Empty : first.ErrorMessage);
        Assert.True(second.IsSuccess, second.IsSuccess ? string.Empty : second.ErrorMessage);
        Assert.Equal(first.Value, second.Value);
        byte[] utf8 = Encoding.UTF8.GetBytes(first.Value);
        Assert.False(utf8.Length >= 3 && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF);
        Assert.True(first.Value.IndexOf("\"formatId\"", StringComparison.Ordinal)
            < first.Value.IndexOf("\"formatVersion\"", StringComparison.Ordinal));
        Assert.True(first.Value.IndexOf("\"formatVersion\"", StringComparison.Ordinal)
            < first.Value.IndexOf("\"requiredFeatures\"", StringComparison.Ordinal));
        Assert.True(first.Value.IndexOf("\"requiredFeatures\"", StringComparison.Ordinal)
            < first.Value.IndexOf("\"model\"", StringComparison.Ordinal));
        Assert.Contains("\"formatId\":\"tensorspace.model-snapshot\"", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("HarmonicModelSnapshot", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("ReconstructedSeries", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("ResidualSeries", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("observations", first.Value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("$type", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Type", first.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("TensorSpace.Serialization.Json", first.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_RejectsStringsThatCannotBeRepresentedAsUtf8()
    {
        HarmonicModelParameters parameters = new(
            3,
            1,
            1,
            "\ud800",
            "unitless",
            0,
            null,
            []);
        HarmonicModelSnapshot snapshot = new(HarmonicModelDescriptor.Current, parameters);

        AssertFailure(HarmonicModelJson.Serialize(snapshot), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void RoundTrip_PreservesParameterBitsUnitsOrderAndActualProvenance()
    {
        HarmonicModelSnapshot original = CreateSnapshot(withProvenance: true);
        string json = Success(HarmonicModelJson.Serialize(original));

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(json));

        Assert.Equal(original.Descriptor.FamilyId, restored.Descriptor.FamilyId);
        Assert.Equal(original.Descriptor.ModelTypeId, restored.Descriptor.ModelTypeId);
        Assert.Equal(original.Descriptor.SchemaVersion, restored.Descriptor.SchemaVersion);
        Assert.True(original.Descriptor.CapabilityIds.SequenceEqual(restored.Descriptor.CapabilityIds));
        Assert.True(original.Descriptor.RequiredFeatures.SequenceEqual(restored.Descriptor.RequiredFeatures));
        Assert.Equal(original.Descriptor.CoordinateSystemId, restored.Descriptor.CoordinateSystemId);
        Assert.Equal(original.Descriptor.CoefficientConventionId, restored.Descriptor.CoefficientConventionId);
        AssertParameterBitsEqual(original.Parameters, restored.Parameters);

        HarmonicFitProvenance originalProvenance = Assert.IsType<HarmonicFitProvenance>(original.FitProvenance);
        HarmonicFitProvenance restoredProvenance = Assert.IsType<HarmonicFitProvenance>(restored.FitProvenance);
        Assert.Equal(originalProvenance.AlgorithmDescriptor, restoredProvenance.AlgorithmDescriptor);
        Assert.Equal(originalProvenance.SampleCount, restoredProvenance.SampleCount);
        AssertBitsEqual(originalProvenance.SampleInterval, restoredProvenance.SampleInterval);
        Assert.Equal(originalProvenance.SampleIntervalUnit, restoredProvenance.SampleIntervalUnit);
        Assert.Equal(originalProvenance.FrequencyUnit, restoredProvenance.FrequencyUnit);
        AssertBitsEqual(originalProvenance.CenterSampleIndex, restoredProvenance.CenterSampleIndex);
        Assert.Equal(originalProvenance.ParameterCount, restoredProvenance.ParameterCount);
        Assert.Equal(originalProvenance.NumericalRank, restoredProvenance.NumericalRank);
        AssertBitsEqual(originalProvenance.RankTolerance, restoredProvenance.RankTolerance);
        AssertBitsEqual(originalProvenance.ConditionNumber, restoredProvenance.ConditionNumber);
        Assert.Equal(originalProvenance.IllConditioningPolicy, restoredProvenance.IllConditioningPolicy);
        Assert.Equal(originalProvenance.SolverName, restoredProvenance.SolverName);
        Assert.Equal(originalProvenance.SolverVersion, restoredProvenance.SolverVersion);
        Assert.Equal(originalProvenance.Warnings.ToArray(), restoredProvenance.Warnings.ToArray());
        Assert.NotSame(originalProvenance, restoredProvenance);
        Assert.Equal(json, Success(HarmonicModelJson.Serialize(restored)));
    }

    [Fact]
    public void RoundTrip_ManuallyAuthoredModelDoesNotInventProvenance()
    {
        HarmonicModelSnapshot original = CreateSnapshot(withProvenance: false);
        string json = Success(HarmonicModelJson.Serialize(original));

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(json));

        Assert.Null(restored.FitProvenance);
        Assert.DoesNotContain("fitProvenance", json, StringComparison.Ordinal);
        AssertParameterBitsEqual(original.Parameters, restored.Parameters);
    }

    [Fact]
    public void SmoothedFitSnapshot_RoundTripsAndRetainsLocalCoordinatesWithConsumerMapping()
    {
        const int inputCount = 100;
        const int windowSize = 5;
        const int coordinateOffset = windowSize - 1;
        const double frequency = 0.08;
        double[] inputValues = Enumerable.Range(0, inputCount)
            .Select(index => 0.7
                + (0.01 * (index - ((inputCount - 1) / 2d)))
                + (1.3 * Math.Cos((2 * Math.PI * frequency * index) + 0.24)))
            .ToArray();
        SampledSeries original = new(
            inputValues,
            TimeAxis.CreateUniform(inputCount, 0.5, "seconds"),
            "unitless");
        SmoothingResult smoothed = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize))
            .Smooth(original, new NumericContext()).Value;
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            smoothed.SmoothedSeries,
            new HarmonicFitOptions([frequency], includeLinearTrend: true),
            new NumericContext()).Value;
        HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();
        double[] localCoordinates = [0, 47, 95];
        HarmonicModelEvaluator evaluator = new();
        HarmonicEvaluationOptions evaluationOptions = HarmonicEvaluationOptions.Default;
        HarmonicEvaluationResult beforeSerialization = evaluator.EvaluateMany(
            snapshot,
            localCoordinates,
            new NumericContext(),
            evaluationOptions).Value;

        string json = Success(HarmonicModelJson.Serialize(snapshot));
        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(json));
        HarmonicEvaluationResult afterSerialization = evaluator.EvaluateMany(
            restored,
            localCoordinates,
            new NumericContext(),
            evaluationOptions).Value;

        Assert.Equal(96, snapshot.Parameters.TrainingSampleCount);
        Assert.Equal(47.5, snapshot.Parameters.CenterSampleIndex);
        Assert.Equal(96, restored.Parameters.TrainingSampleCount);
        Assert.Equal(47.5, restored.Parameters.CenterSampleIndex);
        Assert.Equal(coordinateOffset, smoothed.Diagnostics.OutputToInputIndexOffset);
        Assert.Equal(51.5, snapshot.Parameters.CenterSampleIndex + coordinateOffset);
        Assert.Null(snapshot.Parameters.GetType().GetProperty("OutputToInputIndexOffset"));
        Assert.True(beforeSerialization.Values.SequenceEqual(afterSerialization.Values));
        Assert.Equal(96, inputCount - coordinateOffset);
        double fractionalBefore = evaluator.Evaluate(snapshot, 47.5, new NumericContext()).Value;
        double fractionalAfter = evaluator.Evaluate(restored, 47.5, new NumericContext()).Value;
        Assert.Equal(fractionalBefore, fractionalAfter);

        for (int index = 0; index < localCoordinates.Length; index++)
        {
            int mappedOriginalIndex = checked((int)localCoordinates[index]) + coordinateOffset;
            Assert.True(Math.Abs(beforeSerialization.Values[index] - smoothed.SmoothedSeries[(int)localCoordinates[index]]) < 2e-12);
            Assert.Equal(localCoordinates[index] + coordinateOffset, mappedOriginalIndex);
        }

        NumericResult<double> defaultExtrapolation = evaluator.Evaluate(
            restored,
            96,
            new NumericContext());
        NumericResult<double> allowedExtrapolation = evaluator.Evaluate(
            restored,
            96,
            new NumericContext(),
            new HarmonicEvaluationOptions(allowExtrapolation: true));
        Assert.False(defaultExtrapolation.IsSuccess);
        Assert.Equal(HarmonicModelErrorCodes.ExtrapolationNotAllowed, defaultExtrapolation.ErrorCode);
        Assert.True(allowedExtrapolation.IsSuccess, allowedExtrapolation.IsSuccess ? string.Empty : allowedExtrapolation.ErrorMessage);
        Assert.Contains(allowedExtrapolation.Warnings, warning => warning.Code == HarmonicModelErrorCodes.ExtrapolationEvaluated);
    }

    [Fact]
    public void RoundTrip_AcceptsInterceptOnlySnapshot()
    {
        HarmonicModelParameters parameters = new(
            trainingSampleCount: 3,
            centerSampleIndex: 1,
            sampleInterval: 1,
            sampleIntervalUnit: "samples",
            valueUnit: "unitless",
            interceptAtCenter: 0,
            linearTrendSlopePerSample: null,
            harmonics: []);
        HarmonicModelSnapshot original = new(HarmonicModelDescriptor.Current, parameters);

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(Success(HarmonicModelJson.Serialize(original))));

        Assert.Empty(restored.Parameters.Harmonics);
        AssertParameterBitsEqual(parameters, restored.Parameters);
        Assert.Null(restored.FitProvenance);
    }

    [Fact]
    public void Deserialize_RetainsUnknownAlgorithmVersionAsUnverifiedProvenance()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: true)));
        string changed = json.Replace("\"version\":\"4.7.2\"", "\"version\":\"99.1.0\"", StringComparison.Ordinal);

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(changed));

        Assert.Equal(new Version(99, 1, 0), restored.FitProvenance!.AlgorithmDescriptor.Version);
    }

    [Fact]
    public void Deserialize_AcceptsCompatibleNewerFormatMinorAndIgnoresOptionalUnknownFields()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string compatible = json.Replace("\"formatVersion\":{\"major\":1,\"minor\":0}",
            "\"formatVersion\":{\"major\":1,\"minor\":1},\"extension\":{\"future\":true}",
            StringComparison.Ordinal);

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(compatible));

        AssertParameterBitsEqual(CreateSnapshot(withProvenance: false).Parameters, restored.Parameters);
    }

    [Fact]
    public void Deserialize_RejectsUnknownOptionalFieldInCurrentFormatMinor()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string changed = json.Insert(json.Length - 1, ",\"extension\":true");

        AssertFailure(HarmonicModelJson.Deserialize(changed), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void Deserialize_RejectsMalformedJsonDuplicateFieldsAndWrongShapes()
    {
        AssertFailure(HarmonicModelJson.Deserialize("{"), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize("[]"), HarmonicModelJsonErrorCodes.SerializationFailure);

        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string duplicate = json.Replace("\"formatId\":\"tensorspace.model-snapshot\"",
            "\"formatId\":\"tensorspace.model-snapshot\",\"formatId\":\"tensorspace.model-snapshot\"",
            StringComparison.Ordinal);
        AssertFailure(HarmonicModelJson.Deserialize(duplicate), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void Deserialize_RejectsDuplicatePropertiesAtNestedObjectLevels()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: true)));
        string duplicateVersion = json.Replace(
            "\"formatVersion\":{\"major\":1,\"minor\":0}",
            "\"formatVersion\":{\"major\":1,\"major\":1,\"minor\":0}",
            StringComparison.Ordinal);
        string duplicateParameter = json.Replace(
            "\"interceptAtCenter\":-0",
            "\"interceptAtCenter\":-0,\"interceptAtCenter\":-0",
            StringComparison.Ordinal);
        string duplicateWarningField = json.Replace(
            "\"code\":\"fit.warning\"",
            "\"code\":\"fit.warning\",\"code\":\"fit.warning\"",
            StringComparison.Ordinal);

        AssertFailure(HarmonicModelJson.Deserialize(duplicateVersion), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(duplicateParameter), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(duplicateWarningField), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void Deserialize_RejectsInvalidUnicodeAndEscapingWithoutReturningSnapshots()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false, valueUnit: "unitless")));
        string escapedUnpairedSurrogate = json.Replace(
            "\"valueUnit\":\"unitless\"",
            "\"valueUnit\":\"\\uD800\"",
            StringComparison.Ordinal);
        string invalidEscape = json.Replace(
            "\"valueUnit\":\"unitless\"",
            "\"valueUnit\":\"\\uZZZZ\"",
            StringComparison.Ordinal);
        string invalidUtf16 = json.Replace(
            "\"valueUnit\":\"unitless\"",
            "\"valueUnit\":\"\ud800\"",
            StringComparison.Ordinal);

        AssertFailure(HarmonicModelJson.Deserialize(escapedUnpairedSurrogate), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(invalidEscape), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(invalidUtf16), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void Deserialize_RejectsUnsupportedFormatIdVersionAndModelSchema()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        AssertFailure(
            HarmonicModelJson.Deserialize(json.Replace("tensorspace.model-snapshot", "unknown.format", StringComparison.Ordinal)),
            HarmonicModelJsonErrorCodes.UnsupportedFormatId);
        AssertFailure(
            HarmonicModelJson.Deserialize(json.Replace("\"formatVersion\":{\"major\":1,\"minor\":0}",
                "\"formatVersion\":{\"major\":2,\"minor\":0}", StringComparison.Ordinal)),
            HarmonicModelJsonErrorCodes.UnsupportedFormatVersion);
        AssertFailure(
            HarmonicModelJson.Deserialize(json.Replace("\"schemaVersion\":{\"major\":1,\"minor\":0}",
                "\"schemaVersion\":{\"major\":1,\"minor\":1}", StringComparison.Ordinal)),
            HarmonicModelJsonErrorCodes.UnsupportedSchemaVersion);
    }

    [Fact]
    public void Deserialize_RejectsUnsupportedIdentityConventionsAndRequiredFeatures()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string modelType = json.Replace(HarmonicModelDescriptor.SupportedModelTypeId, "unknown.model", StringComparison.Ordinal);
        string convention = json.Replace(HarmonicModelDescriptor.SupportedCoordinateSystemId, "unknown.coordinates", StringComparison.Ordinal);
        string feature = json.Replace("\"requiredFeatures\":[]", "\"requiredFeatures\":[\"feature.required\"]", StringComparison.Ordinal);

        AssertFailure(HarmonicModelJson.Deserialize(modelType), HarmonicModelJsonErrorCodes.UnsupportedModelType);
        AssertFailure(HarmonicModelJson.Deserialize(convention), HarmonicModelJsonErrorCodes.UnsupportedConvention);
        AssertFailure(HarmonicModelJson.Deserialize(feature), HarmonicModelJsonErrorCodes.UnsupportedFeature);
    }

    [Fact]
    public void Deserialize_RejectsInvalidUnitsFrequenciesDuplicatesAndNonfiniteNumbers()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string invalidFrequency = json.Replace("\"frequencyCyclesPerSample\":0.125", "\"frequencyCyclesPerSample\":0.5", StringComparison.Ordinal);
        string duplicateFrequency = json.Replace("\"frequencyCyclesPerSample\":0.25", "\"frequencyCyclesPerSample\":0.125", StringComparison.Ordinal);
        string nonfinite = json.Replace("\"interceptAtCenter\":-0", "\"interceptAtCenter\":1e9999", StringComparison.Ordinal);
        string nanToken = json.Replace("\"interceptAtCenter\":-0", "\"interceptAtCenter\":NaN", StringComparison.Ordinal);
        string infinityToken = json.Replace("\"interceptAtCenter\":-0", "\"interceptAtCenter\":Infinity", StringComparison.Ordinal);
        string nonnumber = json.Replace("\"sampleInterval\":{\"value\":0.25", "\"sampleInterval\":{\"value\":\"0.25\"", StringComparison.Ordinal);
        string blankUnit = json.Replace("\"unit\":\"seconds\"", "\"unit\":\"  \"", StringComparison.Ordinal);

        AssertFailure(HarmonicModelJson.Deserialize(invalidFrequency), HarmonicModelJsonErrorCodes.InvalidSnapshot);
        AssertFailure(HarmonicModelJson.Deserialize(duplicateFrequency), HarmonicModelJsonErrorCodes.InvalidSnapshot);
        AssertFailure(HarmonicModelJson.Deserialize(nonfinite), HarmonicModelJsonErrorCodes.InvalidSnapshot);
        AssertFailure(HarmonicModelJson.Deserialize(nanToken), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(infinityToken), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(nonnumber), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(blankUnit), HarmonicModelJsonErrorCodes.InvalidSnapshot);
    }

    [Fact]
    public void Deserialize_RejectsMalformedOrInconsistentFitProvenance()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: true)));
        string missingWarning = json.Replace("\"code\":\"fit.warning\",\"message\":\"measured warning\"", "\"code\":\"fit.warning\"", StringComparison.Ordinal);
        string mismatchedSampleCount = json.Replace("\"sampleCount\":17", "\"sampleCount\":18", StringComparison.Ordinal);
        string invalidPolicy = json.Replace("\"illConditioningPolicy\":\"Reject\"", "\"illConditioningPolicy\":\"Unknown\"", StringComparison.Ordinal);
        string wrongFrequencyUnits = json.Replace("\"frequencyUnit\":\"cycles per sample\"", "\"frequencyUnit\":\"Hz\"", StringComparison.Ordinal);
        string contradictoryWarning = json.Replace("\"code\":\"fit.warning\"", "\"code\":\"harmonic.ill_conditioned\"", StringComparison.Ordinal);

        AssertFailure(HarmonicModelJson.Deserialize(missingWarning), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(mismatchedSampleCount), HarmonicModelJsonErrorCodes.InvalidSnapshot);
        AssertFailure(HarmonicModelJson.Deserialize(invalidPolicy), HarmonicModelJsonErrorCodes.InvalidSnapshot);
        AssertFailure(HarmonicModelJson.Deserialize(wrongFrequencyUnits), HarmonicModelJsonErrorCodes.UnsupportedConvention);
        AssertFailure(HarmonicModelJson.Deserialize(contradictoryWarning), HarmonicModelJsonErrorCodes.InvalidSnapshot);
    }

    [Fact]
    public void Deserialize_RejectsMissingRequiredFieldsAndUnknownCapabilities()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string missingField = MutateJson(json, root => root["model"]!["parameters"]!.AsObject().Remove("interceptAtCenter"));
        string unknownCapability = MutateJson(json, root => root["model"]!["capabilityIds"]!.AsArray()[0] = "evaluate.future");

        AssertFailure(HarmonicModelJson.Deserialize(missingField), HarmonicModelJsonErrorCodes.SerializationFailure);
        AssertFailure(HarmonicModelJson.Deserialize(unknownCapability), HarmonicModelJsonErrorCodes.UnsupportedFeature);
    }

    [Fact]
    public void Deserialize_RejectsPayloadDepthAndComponentLimitBeforeModelConstruction()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        HarmonicModelJsonOptions oneComponent = new(maximumHarmonicComponents: 1);
        AssertFailure(
            HarmonicModelJson.Deserialize(json, oneComponent),
            HarmonicModelJsonErrorCodes.ComponentLimitExceeded);

        string tooDeep = new string('[', HarmonicModelJsonOptions.DefaultMaximumDepth + 1)
            + "0"
            + new string(']', HarmonicModelJsonOptions.DefaultMaximumDepth + 1);
        AssertFailure(HarmonicModelJson.Deserialize(tooDeep), HarmonicModelJsonErrorCodes.SerializationFailure);

        AssertFailure(
            HarmonicModelJson.Deserialize(json, new HarmonicModelJsonOptions(maximumDepth: 4)),
            HarmonicModelJsonErrorCodes.SerializationFailure);

        HarmonicModelJsonOptions smallPayload = new(maximumPayloadBytes: 32);
        AssertFailure(HarmonicModelJson.Deserialize(json, smallPayload), HarmonicModelJsonErrorCodes.PayloadTooLarge);
        HarmonicModelJsonOptions exactPayload = new(maximumPayloadBytes: Encoding.UTF8.GetByteCount(json));
        AssertParameterBitsEqual(CreateSnapshot(withProvenance: false).Parameters, Success(HarmonicModelJson.Deserialize(json, exactPayload)).Parameters);
        AssertFailure(
            HarmonicModelJson.Deserialize(new string(' ', HarmonicModelJsonOptions.DefaultMaximumPayloadBytes + 1)),
            HarmonicModelJsonErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public void Deserialize_RejectsOversizedOptionalStringArraysAndDeepUnknownMinorFields()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: false)));
        string compatible = json.Replace(
            "\"formatVersion\":{\"major\":1,\"minor\":0}",
            "\"formatVersion\":{\"major\":1,\"minor\":1}",
            StringComparison.Ordinal);
        string oversizedString = new string('x', 512);
        string optionalStrings = compatible.Insert(
            compatible.Length - 1,
            $",\"extensions\":{{\"labels\":[\"{oversizedString}\",\"{oversizedString}\"]}}");
        int optionalArrayLimit = Encoding.UTF8.GetByteCount(compatible) + 128;
        string nestedValue = string.Concat(Enumerable.Repeat("{\"next\":", HarmonicModelJsonOptions.DefaultMaximumDepth + 1))
            + "null"
            + new string('}', HarmonicModelJsonOptions.DefaultMaximumDepth + 1);
        string deeplyNested = compatible.Insert(compatible.Length - 1, $",\"extension\":{nestedValue}");

        AssertFailure(
            HarmonicModelJson.Deserialize(optionalStrings, new HarmonicModelJsonOptions(maximumPayloadBytes: optionalArrayLimit)),
            HarmonicModelJsonErrorCodes.PayloadTooLarge);
        AssertFailure(HarmonicModelJson.Deserialize(deeplyNested), HarmonicModelJsonErrorCodes.SerializationFailure);
    }

    [Fact]
    public void Deserialize_RejectsLargeWarningCollectionsBeforeConstructingProvenance()
    {
        string json = Success(HarmonicModelJson.Serialize(CreateSnapshot(withProvenance: true)));
        string existingWarnings = "\"warnings\":[{\"code\":\"fit.warning\",\"message\":\"measured warning\"}]";
        string largeWarnings = "\"warnings\":["
            + string.Join(",", Enumerable.Repeat("{\"code\":\"fit.warning\",\"message\":\"measured warning\"}", 256))
            + "]";
        string changed = json.Replace(existingWarnings, largeWarnings, StringComparison.Ordinal);

        AssertFailure(
            HarmonicModelJson.Deserialize(changed, new HarmonicModelJsonOptions(maximumPayloadBytes: 4_096)),
            HarmonicModelJsonErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public void Serialize_OutputMayExceedDefaultImportLimit()
    {
        string largeWarning = new('w', HarmonicModelJsonOptions.DefaultMaximumPayloadBytes + 1);
        HarmonicModelSnapshot snapshot = CreateSnapshot(withProvenance: true, warningMessage: largeWarning);

        string json = Success(HarmonicModelJson.Serialize(snapshot));

        Assert.True(Encoding.UTF8.GetByteCount(json) > HarmonicModelJsonOptions.DefaultMaximumPayloadBytes);
        AssertFailure(
            HarmonicModelJson.Deserialize(json),
            HarmonicModelJsonErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public void Deserialize_AcceptsExactlyTheDefaultHarmonicLimit()
    {
        const int componentCount = HarmonicModelJsonOptions.DefaultMaximumHarmonicComponents;
        HarmonicModelComponent[] components = Enumerable.Range(1, componentCount)
            .Select(index => new HarmonicModelComponent(index / 2049d, 0, 0))
            .ToArray();
        HarmonicModelParameters parameters = new(
            trainingSampleCount: 3_000,
            centerSampleIndex: 1_499.5,
            sampleInterval: 0.1,
            sampleIntervalUnit: "s",
            valueUnit: "V",
            interceptAtCenter: 0,
            linearTrendSlopePerSample: null,
            harmonics: components);
        HarmonicModelSnapshot snapshot = new(HarmonicModelDescriptor.Current, parameters);
        string json = Success(HarmonicModelJson.Serialize(snapshot));

        HarmonicModelSnapshot restored = Success(HarmonicModelJson.Deserialize(json));

        Assert.Equal(componentCount, restored.Parameters.Harmonics.Length);

        HarmonicModelComponent[] overLimit = components
            .Append(new HarmonicModelComponent(1025d / 2051, 0, 0))
            .ToArray();
        HarmonicModelParameters overLimitParameters = new(
            3_000,
            1_499.5,
            0.1,
            "s",
            "V",
            0,
            null,
            overLimit);
        string overLimitJson = Success(HarmonicModelJson.Serialize(new HarmonicModelSnapshot(HarmonicModelDescriptor.Current, overLimitParameters)));
        AssertFailure(HarmonicModelJson.Deserialize(overLimitJson), HarmonicModelJsonErrorCodes.ComponentLimitExceeded);
    }

    [Fact]
    public void JsonOptions_ExposeValidatedConfigurableLimits()
    {
        HarmonicModelJsonOptions options = new(maximumPayloadBytes: 128, maximumDepth: 8, maximumHarmonicComponents: 2);

        Assert.Equal(128, options.MaximumPayloadBytes);
        Assert.Equal(8, options.MaximumDepth);
        Assert.Equal(2, options.MaximumHarmonicComponents);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicModelJsonOptions(maximumPayloadBytes: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicModelJsonOptions(maximumDepth: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicModelJsonOptions(maximumHarmonicComponents: -1));
    }

    [Fact]
    public void AdapterReferencesSignalProcessingButNumericalAssembliesDoNotReferenceAdapter()
    {
        Assembly adapter = typeof(HarmonicModelJson).Assembly;
        Assembly signalProcessing = typeof(HarmonicModelSnapshot).Assembly;
        Assembly core = typeof(AlgorithmDescriptor).Assembly;
        AssemblyName[] adapterReferences = adapter.GetReferencedAssemblies();

        Assert.Contains(adapterReferences, reference => reference.Name == signalProcessing.GetName().Name);
        Assert.DoesNotContain(signalProcessing.GetReferencedAssemblies(), reference => reference.Name == adapter.GetName().Name);
        Assert.DoesNotContain(core.GetReferencedAssemblies(), reference => reference.Name == adapter.GetName().Name);
        Assert.DoesNotContain(signalProcessing.GetReferencedAssemblies(), reference => reference.Name == "System.Text.Json");
        Assert.Contains(adapterReferences, reference => reference.Name == "System.Text.Json");
    }

    private static HarmonicModelSnapshot CreateSnapshot(
        bool withProvenance,
        string valueUnit = " µV ",
        string warningMessage = "measured warning")
    {
        double negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        HarmonicModelParameters parameters = new(
            trainingSampleCount: 17,
            centerSampleIndex: 8,
            sampleInterval: 0.25,
            sampleIntervalUnit: " seconds ",
            valueUnit: valueUnit,
            interceptAtCenter: negativeZero,
            linearTrendSlopePerSample: double.Epsilon,
            harmonics:
            [
                new HarmonicModelComponent(0.125, negativeZero, double.Epsilon),
                new HarmonicModelComponent(0.25, 2.5, -0.75),
            ]);

        HarmonicFitProvenance? provenance = withProvenance
            ? new HarmonicFitProvenance(
                new AlgorithmDescriptor(
                    "tensorspace.test.fit",
                    new Version(4, 7, 2),
                    AlgorithmCapability.Fit,
                    "uniform sampling with an explicit positive interval",
                    "options-v1",
                    "output-v1"),
                sampleCount: 17,
                sampleInterval: 0.25,
                sampleIntervalUnit: "seconds",
                centerSampleIndex: 8,
                parameterCount: 6,
                numericalRank: 6,
                rankTolerance: double.Epsilon,
                conditionNumber: 1.5,
                illConditioningPolicy: IllConditioningPolicy.Reject,
                solverName: "Test QR solver",
                solverVersion: "1.2",
                warnings: [new NumericWarning("fit.warning", warningMessage)])
            : null;

        return new HarmonicModelSnapshot(HarmonicModelDescriptor.Current, parameters, provenance);
    }

    private static string Success(NumericResult<string> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"{result.ErrorCode}: {result.ErrorMessage}");
        return result.Value;
    }

    private static HarmonicModelSnapshot Success(NumericResult<HarmonicModelSnapshot> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"{result.ErrorCode}: {result.ErrorMessage}");
        return result.Value;
    }

    private static void AssertFailure<T>(NumericResult<T> result, string errorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(errorCode, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    private static void AssertParameterBitsEqual(HarmonicModelParameters expected, HarmonicModelParameters actual)
    {
        Assert.Equal(expected.TrainingSampleCount, actual.TrainingSampleCount);
        AssertBitsEqual(expected.CenterSampleIndex, actual.CenterSampleIndex);
        AssertBitsEqual(expected.SampleInterval, actual.SampleInterval);
        Assert.Equal(expected.SampleIntervalUnit, actual.SampleIntervalUnit);
        Assert.Equal(expected.ValueUnit, actual.ValueUnit);
        AssertBitsEqual(expected.InterceptAtCenter, actual.InterceptAtCenter);
        Assert.Equal(expected.LinearTrendSlopePerSample.HasValue, actual.LinearTrendSlopePerSample.HasValue);
        if (expected.LinearTrendSlopePerSample is double expectedTrend)
        {
            AssertBitsEqual(expectedTrend, actual.LinearTrendSlopePerSample!.Value);
        }

        Assert.Equal(expected.Harmonics.Length, actual.Harmonics.Length);
        for (int i = 0; i < expected.Harmonics.Length; i++)
        {
            AssertBitsEqual(expected.Harmonics[i].FrequencyCyclesPerSample, actual.Harmonics[i].FrequencyCyclesPerSample);
            AssertBitsEqual(expected.Harmonics[i].CosineCoefficient, actual.Harmonics[i].CosineCoefficient);
            AssertBitsEqual(expected.Harmonics[i].SineCoefficient, actual.Harmonics[i].SineCoefficient);
        }
    }

    private static void AssertBitsEqual(double expected, double actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
    }

    private static string MutateJson(string json, Action<JsonObject> mutate)
    {
        JsonObject root = JsonNode.Parse(json)!.AsObject();
        mutate(root);
        return root.ToJsonString();
    }
}
