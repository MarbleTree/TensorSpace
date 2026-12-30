using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2-R1 F145: CurveSolverDiagnostics validates its own payload, not only its shape, and the
// published diagnostics keep the F137 object identity. The numerical failure classification and the
// P-8 publication policy are asserted by the fixture suites and are unchanged here.
public class CurveSolverDiagnosticsInvariantTests
{
    private readonly CurveRegressor _regressor = new();

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static CurveSolverDiagnostics BuildFullArray(int parameterCount, ImmutableArray<double> values, double maximum, double minimum)
    {
        return new CurveSolverDiagnostics(
            CurveDesignConvention.NormalizedMonomialV1,
            CurveSingularValueRetention.FullArray,
            parameterCount + 2,
            parameterCount,
            maximum,
            minimum,
            values);
    }

    // ---------------- the accepted payload shapes are admitted ----------------

    [Fact]
    public void Invariants_ExtremaCarriesAnEmptyArray()
    {
        CurveSolverDiagnostics extrema = new(
            CurveDesignConvention.NormalizedMonomialV1,
            CurveSingularValueRetention.Extrema,
            5,
            3,
            1.329272353149410162078199d,
            0.4827369999830441133757797d,
            ImmutableArray<double>.Empty);

        Assert.True(0 == extrema.SingularValues.Length, "Extrema retains no array");
        Assert.True(extrema.MaximumSingularValue >= extrema.MinimumSingularValue, "the declared extrema are ordered");
    }

    [Fact]
    public void Invariants_FullArrayCarriesExactlyParameterCountValues()
    {
        CurveSolverDiagnostics fullArray = BuildFullArray(3, [3d, 2d, 1d], 3d, 1d);
        Assert.True(3 == fullArray.SingularValues.Length, "FullArray retains exactly p values");
        Assert.True(fullArray.SingularValues[0] == fullArray.MaximumSingularValue, "the declared maximum is the first value");
        Assert.True(fullArray.SingularValues[2] == fullArray.MinimumSingularValue, "the declared minimum is the last value");
    }

    // ---------------- direct invariant rejections ----------------

    [Fact]
    public void Invariants_RetentionNoneConstructsNoCarrier()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new CurveSolverDiagnostics(
                CurveDesignConvention.NormalizedMonomialV1,
                CurveSingularValueRetention.None,
                5,
                3,
                3d,
                1d,
                ImmutableArray<double>.Empty));
    }

    [Fact]
    public void Invariants_AFullArrayOfTheWrongLengthIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, 2d], 3d, 2d));
    }

    [Fact]
    public void Invariants_AnExtremaCarrierWithARetainedArrayIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => new CurveSolverDiagnostics(
                CurveDesignConvention.NormalizedMonomialV1,
                CurveSingularValueRetention.Extrema,
                5,
                3,
                3d,
                1d,
                [3d, 2d, 1d]));
    }

    [Fact]
    public void Invariants_ANonFiniteRetainedValueIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, double.PositiveInfinity, 1d], 3d, 1d));
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, double.NaN, 1d], 3d, 1d));
    }

    [Fact]
    public void Invariants_ANegativeRetainedValueIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, 2d, -1d], 3d, 0d));
    }

    [Fact]
    public void Invariants_ANonIncreasingFullArrayIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, 3.5d, 1d], 3d, 1d));
    }

    [Fact]
    public void Invariants_DeclaredExtremaThatAreNotThePublishedEndsAreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, 2d, 1d], 4d, 1d));
        Assert.Throws<ArgumentException>(
            () => BuildFullArray(3, [3d, 2d, 1d], 3d, 0.5d));
    }

    [Fact]
    public void Invariants_NegativeOrUnorderedExtremaAreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => new CurveSolverDiagnostics(
                CurveDesignConvention.NormalizedMonomialV1,
                CurveSingularValueRetention.Extrema,
                5,
                3,
                1d,
                -1d,
                ImmutableArray<double>.Empty));
        Assert.Throws<ArgumentException>(
            () => new CurveSolverDiagnostics(
                CurveDesignConvention.NormalizedMonomialV1,
                CurveSingularValueRetention.Extrema,
                5,
                3,
                1d,
                2d,
                ImmutableArray<double>.Empty));
    }

    // ---------------- F137 identity through the published surfaces ----------------

    [Fact]
    public void Invariants_ASuccessfulAttemptSharesTheResultsDiagnosticsObject()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        CurveSingularValueRetention[] retentions = [CurveSingularValueRetention.Extrema, CurveSingularValueRetention.FullArray];
        foreach (CurveSingularValueRetention retention in retentions)
        {
            CurveFitAttempt attempt = _regressor.Attempt(
                observations,
                new CurveFitOptions(degree: 2) with { SingularValueRetention = retention },
                Context());

            Assert.True(attempt.Success, "the fixture fit is admitted");
            Assert.True(attempt.SolverDiagnostics == attempt.Result!.SolverDiagnostics, "F137: one immutable object, not a copy");
            Assert.True(attempt.SolverDiagnostics!.Retention == retention, "the carrier records the requested retention");
            Assert.True(
                attempt.SolverDiagnostics!.SingularValues.Length == (retention == CurveSingularValueRetention.FullArray ? 3 : 0),
                "the published shape agrees with the retention mode");
        }
    }

    // ---------------- CurveFitResult degree/coefficient agreement ----------------

    private static CurveFitResult BuildResult(int optionsDegree, int coefficientCount)
    {
        ImmutableArray<double>.Builder coefficients = ImmutableArray.CreateBuilder<double>(coefficientCount);
        ImmutableArray<double>.Builder values = ImmutableArray.CreateBuilder<double>(5);
        for (int index = 0; index < coefficientCount; index++)
        {
            coefficients.Add(0d);
        }

        for (int index = 0; index < 5; index++)
        {
            values.Add(0d);
        }

        CurveFitDiagnostics diagnostics = new(
            5,
            coefficientCount,
            coefficientCount,
            1e-15,
            false,
            0d,
            IllConditioningPolicy.Reject,
            ImmutableArray<NumericWarning>.Empty);

        return new CurveFitResult(
            new CurveFitOptions(degree: optionsDegree),
            values.ToImmutable(),
            "sample",
            "unit",
            coefficients.ToImmutable(),
            0d,
            1d,
            -1d,
            1d,
            values.ToImmutable(),
            values.ToImmutable(),
            0d,
            5 - coefficientCount,
            diagnostics,
            null,
            null);
    }

    [Fact]
    public void Invariants_AResultCannotAdvertiseADegreeItsCoefficientsDoNotCarry()
    {
        CurveFitResult quadratic = BuildResult(2, 3);
        Assert.True(2 == quadratic.Degree, "a three-coefficient result advertises degree two");
        CurveFitResult constant = BuildResult(0, 1);
        Assert.True(0 == constant.Degree, "a one-coefficient result advertises degree zero");
        Assert.Throws<ArgumentException>(
            () => BuildResult(1, 3));
        Assert.Throws<ArgumentException>(
            () => BuildResult(3, 2));
    }

    [Fact]
    public void Invariants_APublishedResultAgreesWithItsOwnOptions()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d, 4d], [1d, 2d, 1d, -2d, -7d], "sample", "unit");

        int[] degrees = [0, 2, 3];
        foreach (int degree in degrees)
        {
            NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(degree: degree), Context());
            Assert.True(fit.IsSuccess, "the fixture is admissible at this degree");
            CurveFitResult result = fit.Value;
            Assert.True(result.Options.Degree == result.Degree, "the derived degree agrees with the requested degree");
            Assert.True(result.Options.Degree + 1 == result.NormalizedCoefficients.Length, "the coefficient count agrees with the degree");
        }
    }
}
