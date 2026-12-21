using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// The snapshot is the complete model bridge: it carries units, coefficients, the normalization
// record and the training domain, so evaluation never needs the ObservationSet.
public class CurveModelSnapshotTests
{
    [Fact]
    public void SnapshotCarriesTheFittedModel()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");
        NumericResult<CurveFitResult> fit = new CurveRegressor().Fit(observations, new CurveFitOptions(), Context());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        CurveFitResult result = fit.Value;
        CurveModelSnapshot snapshot = result.ToModelSnapshot();

        Assert.Equal(CurveModelDescriptor.SupportedModelTypeId, snapshot.Descriptor.ModelTypeId);
        Assert.Equal(CurveModelDescriptor.Current.SchemaVersion, snapshot.Descriptor.SchemaVersion);
        Assert.True(snapshot.Descriptor.CapabilityIds.Contains(CurveModelDescriptor.ScalarEvaluationCapabilityId), "scalar capability");
        Assert.True(snapshot.Descriptor.CapabilityIds.Contains(CurveModelDescriptor.BatchEvaluationCapabilityId), "batch capability");

        Assert.Equal(result.Count, snapshot.Parameters.TrainingSampleCount);
        Assert.Equal(result.CenterX, snapshot.Parameters.CenterX);
        Assert.Equal(result.ScaleX, snapshot.Parameters.ScaleX);
        Assert.Equal(result.TrainingXMin, snapshot.Parameters.TrainingXMin);
        Assert.Equal(result.TrainingXMax, snapshot.Parameters.TrainingXMax);
        Assert.Equal(result.IndependentUnit, snapshot.Parameters.IndependentUnit);
        Assert.Equal(result.DependentUnit, snapshot.Parameters.DependentUnit);
        Assert.Equal(2, snapshot.Parameters.Coefficients.Length);
        Assert.Equal(result.NormalizedCoefficients[0], snapshot.Parameters.Coefficients[0]);
        Assert.Equal(result.NormalizedCoefficients[1], snapshot.Parameters.Coefficients[1]);
    }

    [Fact]
    public void SnapshotProvenanceAgreesWithFitDiagnostics()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [3d, 5d, 7d, 9d, 11d], "sample", "unit");
        CurveFitResult result = new CurveRegressor().Fit(observations, new CurveFitOptions(), Context()).Value;
        CurveModelSnapshot snapshot = result.ToModelSnapshot();

        CurveFitProvenance? provenance = snapshot.FitProvenance;
        Assert.True(provenance is not null, "the bridge always attaches provenance");
        Assert.Equal(result.Diagnostics.SampleCount, provenance!.SampleCount);
        Assert.Equal(result.Diagnostics.ParameterCount, provenance!.ParameterCount);
        Assert.Equal(result.Diagnostics.NumericalRank, provenance!.NumericalRank);
        Assert.Equal(result.Diagnostics.RankTolerance, provenance!.RankTolerance);
        Assert.Equal(result.Diagnostics.ConditionNumberAvailable, provenance!.ConditionNumberAvailable);
        double? provenanceKappa = provenance!.ConditionNumber;
        Assert.Equal(result.Diagnostics.ConditionNumber, provenanceKappa ?? 0d);
        Assert.Equal(result.Diagnostics.IllConditioningPolicy, provenance!.IllConditioningPolicy);
        Assert.Equal(CurveRegressor.AlgorithmDescriptor.Id, provenance!.AlgorithmDescriptor.Id);
        Assert.Equal("Math.NET Numerics Householder QR and singular-value-only SVD", provenance!.SolverName);
        Assert.Equal("5.0.0", provenance!.SolverVersion);
    }

    [Fact]
    public void SnapshotWithoutProvenanceIsStillEvaluable()
    {
        CurveModelParameters parameters = new(4, 1.5, 1.5, 0d, 3d, ImmutableArray.Create(1d, 2d), "sample", "unit");
        CurveModelSnapshot snapshot = new(CurveModelDescriptor.Current, parameters);

        Assert.True(snapshot.FitProvenance is null, "provenance is optional on the snapshot");
        NumericResult<CurveEvaluationResult> evaluated = new CurveModelEvaluator().EvaluateMany(
            snapshot,
            [0d, 1d, 2d, 3d],
            Context());
        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
    }

    [Fact]
    public void SnapshotRejectsInconsistentProvenance()
    {
        CurveModelParameters parameters = new(4, 1.5, 1.5, 0d, 3d, ImmutableArray.Create(1d, 2d), "sample", "unit");
        CurveFitProvenance mismatched = new(
            CurveRegressor.AlgorithmDescriptor,
            5,
            2,
            2,
            1d,
            true,
            1d,
            IllConditioningPolicy.Reject,
            ImmutableArray<NumericWarning>.Empty);

        Assert.Throws<ArgumentException>(
            () => new CurveModelSnapshot(CurveModelDescriptor.Current, parameters, mismatched));
    }

    [Fact]
    public void ParametersRejectAnInvalidNormalizationRecord()
    {
        Assert.Throws<ArgumentException>(
            () => new CurveModelParameters(4, 1.5, 0d, 0d, 3d, ImmutableArray.Create(1d, 2d), "sample", "unit"));
        Assert.Throws<ArgumentException>(
            () => new CurveModelParameters(4, double.PositiveInfinity, 1.5, 0d, 3d, ImmutableArray.Create(1d, 2d), "sample", "unit"));
        Assert.Throws<ArgumentException>(
            () => new CurveModelParameters(4, 1.5, 1.5, 3d, 0d, ImmutableArray.Create(1d, 2d), "sample", "unit"));
        Assert.Throws<ArgumentException>(
            () => new CurveModelParameters(4, 1.5, 1.5, 0d, 3d, ImmutableArray.Create(1d, double.PositiveInfinity), "sample", "unit"));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new CurveModelParameters(0, 0d, 1d, 0d, 0d, ImmutableArray.Create(1d, 2d), "sample", "unit"));
    }

    [Fact]
    public void DescriptorRejectsRequiredFeaturesBecauseSchemaOneDeclaresNone()
    {
        // F133: schema 1.0 declares no required features, so a declared feature is rejected
        // rather than silently carried into the snapshot.
        Assert.True(CurveModelDescriptor.Current.RequiredFeatures.Length == 0, "the current schema declares no required features");

        Assert.Throws<NotSupportedException>(
            () => new CurveModelDescriptor(
                CurveModelDescriptor.SupportedFamilyId,
                CurveModelDescriptor.SupportedModelTypeId,
                new Version(1, 0),
                [CurveModelDescriptor.ScalarEvaluationCapabilityId],
                CurveModelDescriptor.SupportedCoordinateSystemId,
                CurveModelDescriptor.SupportedCoefficientConventionId,
                ["tensorspace.curve-fitting.derivatives.v1"]));

        Assert.Throws<ArgumentException>(
            () => new CurveModelDescriptor(
                CurveModelDescriptor.SupportedFamilyId,
                CurveModelDescriptor.SupportedModelTypeId,
                new Version(1, 0),
                [CurveModelDescriptor.ScalarEvaluationCapabilityId],
                CurveModelDescriptor.SupportedCoordinateSystemId,
                CurveModelDescriptor.SupportedCoefficientConventionId,
                ["  "]));

        Assert.Throws<ArgumentException>(
            () => new CurveModelDescriptor(
                CurveModelDescriptor.SupportedFamilyId,
                CurveModelDescriptor.SupportedModelTypeId,
                new Version(1, 0),
                [CurveModelDescriptor.ScalarEvaluationCapabilityId],
                CurveModelDescriptor.SupportedCoordinateSystemId,
                CurveModelDescriptor.SupportedCoefficientConventionId,
                ["feature.a", "feature.a"]));
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }
}
