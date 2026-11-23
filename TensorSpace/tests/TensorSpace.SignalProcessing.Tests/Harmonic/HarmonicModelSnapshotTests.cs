using System.Reflection;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicModelSnapshotTests
{
    [Fact]
    public void CurrentDescriptorUsesStableModelIdentityWithoutAlgorithmProvenance()
    {
        HarmonicModelDescriptor descriptor = HarmonicModelDescriptor.Current;

        Assert.Equal("tensorspace.signal-model", descriptor.FamilyId);
        Assert.Equal("tensorspace.harmonic.fixed-frequency", descriptor.ModelTypeId);
        Assert.Equal(new Version(1, 0), descriptor.SchemaVersion);
        Assert.Equal("tensorspace.sample-index-from-training-start.v1", descriptor.CoordinateSystemId);
        Assert.Equal("tensorspace.harmonic.centered-cosine-sine.v1", descriptor.CoefficientConventionId);
        Assert.True(new[] { "evaluate.batch", "evaluate.scalar" }.SequenceEqual(descriptor.CapabilityIds));
        Assert.Empty(descriptor.RequiredFeatures);
        Assert.DoesNotContain(typeof(HarmonicModelDescriptor).GetProperties(), property => property.Name.Contains("Algorithm", StringComparison.Ordinal));
    }

    [Fact]
    public void DescriptorCopiesAndSortsCapabilityIds()
    {
        List<string> capabilities = ["evaluate.scalar", "evaluate.batch"];
        HarmonicModelDescriptor descriptor = CreateDescriptor(capabilityIds: capabilities);
        capabilities[0] = "unknown.changed.after-construction";

        Assert.True(new[] { "evaluate.batch", "evaluate.scalar" }.SequenceEqual(descriptor.CapabilityIds));
    }

    [Fact]
    public void DescriptorRejectsBlankIdentity()
    {
        Assert.Throws<ArgumentException>(() => CreateDescriptor(familyId: ""));
        Assert.Throws<ArgumentException>(() => CreateDescriptor(modelTypeId: ""));
    }

    [Fact]
    public void DescriptorRejectsUnsupportedFamilyOrModelType()
    {
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(familyId: "other.family"));
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(modelTypeId: "other.model"));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public void DescriptorRejectsUnsupportedSchemaMajorOrMinor(int major, int minor)
    {
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(schemaVersion: new Version(major, minor)));
    }

    [Fact]
    public void DescriptorRejectsSchemaVersionWithBuildComponent()
    {
        Assert.Throws<ArgumentException>(() => CreateDescriptor(schemaVersion: new Version(1, 0, 0)));
    }

    [Fact]
    public void DescriptorRejectsUnsupportedConventionsCapabilitiesAndRequiredFeatures()
    {
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(coordinateSystemId: "tensorspace.other-coordinate.v1"));
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(coefficientConventionId: "tensorspace.harmonic.other.v1"));
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(capabilityIds: ["evaluate.scalar", "evaluate.future"]));
        Assert.Throws<ArgumentException>(() => CreateDescriptor(capabilityIds: ["evaluate.scalar", "evaluate.scalar"]));
        Assert.Throws<NotSupportedException>(() => CreateDescriptor(requiredFeatures: ["tensorspace.harmonic.unknown.v1"]));
        Assert.Throws<ArgumentException>(() => CreateDescriptor(requiredFeatures: ["same.feature", "same.feature"]));
    }

    [Theory]
    [InlineData(5, 2)]
    [InlineData(4, 1.5)]
    public void ParametersPreserveOddAndEvenTrainingCenters(int sampleCount, double center)
    {
        HarmonicModelParameters parameters = CreateParameters(
            trainingSampleCount: sampleCount,
            centerSampleIndex: center);

        Assert.Equal(sampleCount, parameters.TrainingSampleCount);
        Assert.Equal(center, parameters.CenterSampleIndex);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ParametersRejectNonpositiveSampleCounts(int sampleCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateParameters(trainingSampleCount: sampleCount));
    }

    [Fact]
    public void ParametersRejectInconsistentCenterAndInvalidUnits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateParameters(centerSampleIndex: 2.5));
        Assert.Throws<ArgumentException>(() => CreateParameters(sampleIntervalUnit: "  "));
        Assert.Throws<ArgumentException>(() => CreateParameters(valueUnit: "  "));
        Assert.Throws<ArgumentException>(() => CreateParameters(sampleIntervalUnit: null!));
        Assert.Throws<ArgumentException>(() => CreateParameters(valueUnit: null!));
    }

    [Fact]
    public void ParametersRejectNonfiniteScalarsAndDuplicateOrDefaultComponents()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateParameters(sampleInterval: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateParameters(interceptAtCenter: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateParameters(linearTrendSlopePerSample: double.NegativeInfinity));
        Assert.Throws<ArgumentException>(() => CreateParameters(harmonics: [CreateComponent(0.125), CreateComponent(0.125)]));
        Assert.Throws<ArgumentException>(() => CreateParameters(harmonics: [default]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ComponentsRejectInvalidFrequencies(double frequency)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateComponent(frequency));
    }

    [Fact]
    public void ComponentsRejectNonfiniteCoefficients()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicModelComponent(0.125, double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HarmonicModelComponent(0.125, 0, double.NegativeInfinity));
    }

    [Fact]
    public void ParametersDefensivelyCopyAndPreserveOrderedCoefficientBits()
    {
        double negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        List<HarmonicModelComponent> source =
        [
            new(0.1875, negativeZero, 1.125),
            new(0.0625, -2.25, negativeZero),
        ];

        HarmonicModelParameters parameters = CreateParameters(harmonics: source);
        source.Clear();
        source.Add(CreateComponent(0.25));

        Assert.Equal(2, parameters.Harmonics.Length);
        Assert.Equal(0.1875, parameters.Harmonics[0].FrequencyCyclesPerSample);
        Assert.Equal(BitConverter.DoubleToInt64Bits(negativeZero), BitConverter.DoubleToInt64Bits(parameters.Harmonics[0].CosineCoefficient));
        Assert.Equal(1.125, parameters.Harmonics[0].SineCoefficient);
        Assert.Equal(0.0625, parameters.Harmonics[1].FrequencyCyclesPerSample);
        Assert.Equal(-2.25, parameters.Harmonics[1].CosineCoefficient);
        Assert.Equal(BitConverter.DoubleToInt64Bits(negativeZero), BitConverter.DoubleToInt64Bits(parameters.Harmonics[1].SineCoefficient));
        Assert.Throws<NotSupportedException>(() => ((IList<HarmonicModelComponent>)parameters.Harmonics)[0] = default);
    }

    [Fact]
    public void ManuallyAuthoredSnapshotHasNoFabricatedFitProvenance()
    {
        HarmonicModelParameters parameters = CreateParameters(harmonics: [CreateComponent(0.125)]);
        HarmonicModelSnapshot snapshot = new(HarmonicModelDescriptor.Current, parameters);

        Assert.Same(parameters, snapshot.Parameters);
        Assert.Null(snapshot.FitProvenance);
    }

    [Fact]
    public void FitConversionPreservesParametersAndCompleteActualProvenance()
    {
        HarmonicFitResult fit = CreateFitResult(sampleCount: 33);
        HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();

        Assert.Equal(HarmonicModelDescriptor.Current.ModelTypeId, snapshot.Descriptor.ModelTypeId);
        Assert.Equal(fit.Diagnostics.SampleCount, snapshot.Parameters.TrainingSampleCount);
        Assert.Equal(fit.Diagnostics.CenterSampleIndex, snapshot.Parameters.CenterSampleIndex);
        Assert.Equal(fit.Diagnostics.SampleInterval, snapshot.Parameters.SampleInterval);
        Assert.Equal(fit.Diagnostics.SampleIntervalUnit, snapshot.Parameters.SampleIntervalUnit);
        Assert.Equal(fit.ReconstructedSeries.ValueUnit, snapshot.Parameters.ValueUnit);
        Assert.Equal(fit.InterceptAtCenter, snapshot.Parameters.InterceptAtCenter);
        Assert.Equal(fit.LinearTrendSlopePerSample, snapshot.Parameters.LinearTrendSlopePerSample);
        Assert.Equal(fit.Components.Length, snapshot.Parameters.Harmonics.Length);

        for (int i = 0; i < fit.Components.Length; i++)
        {
            FittedHarmonicComponent fitted = fit.Components[i];
            HarmonicModelComponent model = snapshot.Parameters.Harmonics[i];
            Assert.Equal(BitConverter.DoubleToInt64Bits(fitted.FrequencyCyclesPerSample), BitConverter.DoubleToInt64Bits(model.FrequencyCyclesPerSample));
            Assert.Equal(BitConverter.DoubleToInt64Bits(fitted.CosineCoefficient), BitConverter.DoubleToInt64Bits(model.CosineCoefficient));
            Assert.Equal(BitConverter.DoubleToInt64Bits(fitted.SineCoefficient), BitConverter.DoubleToInt64Bits(model.SineCoefficient));
        }

        HarmonicFitProvenance provenance = Assert.IsType<HarmonicFitProvenance>(snapshot.FitProvenance);
        Assert.Equal(fit.Diagnostics.AlgorithmDescriptor, provenance.AlgorithmDescriptor);
        Assert.NotSame(fit.Diagnostics.AlgorithmDescriptor, provenance.AlgorithmDescriptor);
        Assert.Equal(fit.Diagnostics.SampleCount, provenance.SampleCount);
        Assert.Equal(fit.Diagnostics.SampleInterval, provenance.SampleInterval);
        Assert.Equal(fit.Diagnostics.SampleIntervalUnit, provenance.SampleIntervalUnit);
        Assert.Equal(fit.Diagnostics.CenterSampleIndex, provenance.CenterSampleIndex);
        Assert.Equal(fit.Diagnostics.ParameterCount, provenance.ParameterCount);
        Assert.Equal(fit.Diagnostics.NumericalRank, provenance.NumericalRank);
        Assert.Equal(fit.Diagnostics.RankTolerance, provenance.RankTolerance);
        Assert.Equal(fit.Diagnostics.ConditionNumber, provenance.ConditionNumber);
        Assert.Equal(fit.Diagnostics.IllConditioningPolicy, provenance.IllConditioningPolicy);
        Assert.Equal(fit.Diagnostics.SolverName, provenance.SolverName);
        Assert.Equal(fit.Diagnostics.SolverVersion, provenance.SolverVersion);
        Assert.Equal(fit.Diagnostics.Warnings.ToArray(), provenance.Warnings.ToArray());
    }

    [Fact]
    public void FitConversionCopiesActualConditioningWarningIntoProvenance()
    {
        HarmonicFitResult fit = CreateIllConditionedFitResult();
        HarmonicFitProvenance provenance = Assert.IsType<HarmonicFitProvenance>(fit.ToModelSnapshot().FitProvenance);
        var sourceWarning = Assert.Single(fit.Diagnostics.Warnings);
        var copiedWarning = Assert.Single(provenance.Warnings);

        Assert.Equal(IllConditioningPolicy.AllowWithWarning, provenance.IllConditioningPolicy);
        Assert.Equal(sourceWarning.Code, copiedWarning.Code);
        Assert.Equal(sourceWarning.Message, copiedWarning.Message);
        Assert.NotSame(sourceWarning, copiedWarning);
    }

    [Fact]
    public void SnapshotRejectsProvenanceThatDoesNotMatchParameters()
    {
        HarmonicFitResult fit = CreateFitResult(sampleCount: 33);
        HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();
        HarmonicModelParameters incompatible = CreateParameters(
            trainingSampleCount: snapshot.Parameters.TrainingSampleCount,
            centerSampleIndex: snapshot.Parameters.CenterSampleIndex,
            sampleInterval: snapshot.Parameters.SampleInterval,
            sampleIntervalUnit: snapshot.Parameters.SampleIntervalUnit,
            valueUnit: snapshot.Parameters.ValueUnit,
            harmonics: []);

        Assert.Throws<ArgumentException>(() => new HarmonicModelSnapshot(snapshot.Descriptor, incompatible, snapshot.FitProvenance));
    }

    [Fact]
    public void SnapshotDoesNotExposeTrainingResultOrSeriesArtifacts()
    {
        HarmonicModelSnapshot snapshot = CreateFitResult(sampleCount: 32).ToModelSnapshot();
        Type[] artifactTypes = [typeof(HarmonicFitResult), typeof(HarmonicFitDiagnostics), typeof(SampledSeries)];

        foreach (PropertyInfo property in typeof(HarmonicModelSnapshot).GetProperties())
        {
            Assert.DoesNotContain(artifactTypes, artifactType => artifactType.IsAssignableFrom(property.PropertyType));
        }

        foreach (PropertyInfo property in typeof(HarmonicFitProvenance).GetProperties())
        {
            Assert.DoesNotContain(artifactTypes, artifactType => artifactType.IsAssignableFrom(property.PropertyType));
        }

        Assert.DoesNotContain(typeof(HarmonicModelSnapshot).GetFields(BindingFlags.Instance | BindingFlags.NonPublic), field =>
            artifactTypes.Any(artifactType => artifactType.IsAssignableFrom(field.FieldType)));
        Assert.NotNull(snapshot.Parameters);
    }

    [Fact]
    public void SignalProcessingHasNoForbiddenModelSerializerDatabaseOrApplicationReferences()
    {
        string[] forbiddenPrefixes =
        [
            "TensorSpace.Models",
            "TensorSpace.Serialization",
            "Aetherion",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore",
            "Npgsql",
            "System.Data.SqlClient",
            "System.Text.Json",
            "Newtonsoft.Json",
        ];

        Assembly signalProcessingAssembly = typeof(HarmonicModelSnapshot).Assembly;
        Assert.DoesNotContain(signalProcessingAssembly.GetReferencedAssemblies(), reference =>
            forbiddenPrefixes.Any(prefix => reference.Name?.StartsWith(prefix, StringComparison.Ordinal) == true));
    }

    private static HarmonicModelDescriptor CreateDescriptor(
        string familyId = HarmonicModelDescriptor.SupportedFamilyId,
        string modelTypeId = HarmonicModelDescriptor.SupportedModelTypeId,
        Version? schemaVersion = null,
        IEnumerable<string>? capabilityIds = null,
        string coordinateSystemId = HarmonicModelDescriptor.SupportedCoordinateSystemId,
        string coefficientConventionId = HarmonicModelDescriptor.SupportedCoefficientConventionId,
        IEnumerable<string>? requiredFeatures = null)
    {
        return new HarmonicModelDescriptor(
            familyId,
            modelTypeId,
            schemaVersion ?? new Version(1, 0),
            capabilityIds ?? ["evaluate.batch", "evaluate.scalar"],
            coordinateSystemId,
            coefficientConventionId,
            requiredFeatures);
    }

    private static HarmonicModelParameters CreateParameters(
        int trainingSampleCount = 5,
        double? centerSampleIndex = null,
        double sampleInterval = 0.25,
        string sampleIntervalUnit = "seconds",
        string valueUnit = "volts",
        double interceptAtCenter = 1.25,
        double? linearTrendSlopePerSample = null,
        IEnumerable<HarmonicModelComponent>? harmonics = null)
    {
        return new HarmonicModelParameters(
            trainingSampleCount,
            centerSampleIndex ?? (trainingSampleCount - 1) / 2d,
            sampleInterval,
            sampleIntervalUnit,
            valueUnit,
            interceptAtCenter,
            linearTrendSlopePerSample,
            harmonics ?? []);
    }

    private static HarmonicModelComponent CreateComponent(double frequency)
    {
        return new HarmonicModelComponent(frequency, 1, -0.5);
    }

    private static HarmonicFitResult CreateFitResult(int sampleCount)
    {
        const double frequency = 5d / 33;
        const double interval = 0.25;
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => 1.5 + (0.25 * (index - center)) + (2 * Math.Cos(2 * Math.PI * frequency * (index - center))) - (0.75 * Math.Sin(2 * Math.PI * frequency * (index - center))))
            .ToArray();
        SampledSeries series = new(values, TimeAxis.CreateUniform(sampleCount, interval, "seconds"), "volts");
        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(
            series,
            new HarmonicFitOptions([frequency], includeLinearTrend: true),
            new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        return result.Value;
    }

    private static HarmonicFitResult CreateIllConditionedFitResult()
    {
        const int sampleCount = 128;
        const double separation = 1e-11;
        double firstFrequency = 8d / sampleCount;
        double secondFrequency = firstFrequency + separation;
        double center = (sampleCount - 1) / 2d;
        double[] values = Enumerable.Range(0, sampleCount)
            .Select(index => Math.Cos((2 * Math.PI * firstFrequency * (index - center)) + 0.23)
                + (0.8 * Math.Cos((2 * Math.PI * secondFrequency * (index - center)) - 0.41)))
            .ToArray();
        SampledSeries series = new(values, TimeAxis.CreateUniform(sampleCount, 1, "samples"), "unitless");
        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(
            series,
            new HarmonicFitOptions(
                [firstFrequency, secondFrequency],
                illConditioningPolicy: IllConditioningPolicy.AllowWithWarning),
            new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        return result.Value;
    }
}
