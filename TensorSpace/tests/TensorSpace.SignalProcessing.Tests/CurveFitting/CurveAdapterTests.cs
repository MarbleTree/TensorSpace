using System.Collections.Immutable;

using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7-TEST-PLAN.md section 2.4: the origin-zero uniform adapter is a conversion, not a
// reinterpretation. Coordinates are x[i] = i * interval; no origin is inferred.
public class CurveAdapterTests
{
    private readonly CurveRegressor _regressor = new();

    [Fact]
    public void AdapterProducesOriginZeroCoordinates()
    {
        SampledSeries series = SeriesFactory.CreateUniformSeries([3d, 5d, 7d, 9d], 0.5, "second", "millimetre");
        ObservationSet observations = ObservationSet.FromSampledSeries(series);

        Assert.Equal(4, observations.Count);
        Assert.Equal("second", observations.IndependentUnit);
        Assert.Equal("millimetre", observations.DependentUnit);
        Assert.True(observations.TryGetIndependentAt(0, out double first), "origin-zero first coordinate");
        Assert.True(first == 0d, "the adapter never infers an origin");
        Assert.True(observations.TryGetIndependentAt(1, out double second), "second coordinate");
        Assert.Equal(0.5, second);
        Assert.True(observations.TryGetIndependentAt(3, out double last), "last coordinate");
        Assert.Equal(1.5, last);
    }

    [Fact]
    public void AdapterFitMatchesTheSampledSeries()
    {
        SampledSeries series = SeriesFactory.CreateUniformSeries([3d, 5d, 7d, 9d, 11d], 1, "sample", "unit");
        ObservationSet observations = ObservationSet.FromSampledSeries(series);

        NumericResult<CurveFitResult> fit = _regressor.Fit(observations, new CurveFitOptions(), Context());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorMessage);
        Assert.True(Math.Abs(fit.Value.FittedValues[4] - 11d) <= 2.8421709430404007e-14 * Math.Max(1d, 11d),
            "the fitted value at the last sample matches the series response within tau");
        Assert.True(fit.Value.ResidualRootMeanSquare <= 2.8421709430404007e-14 * Math.Max(1d, 11d),
            "an exact linear series has residuals that vanish within tau");
    }

    [Fact]
    public void AdapterSharesTheSeriesDependentArray()
    {
        SampledSeries series = SeriesFactory.CreateUniformSeries([3d, 5d, 7d], 1, "sample", "unit");
        ObservationSet observations = ObservationSet.FromSampledSeries(series);

        Assert.Equal(series.Count, observations.Count);
        for (int index = 0; index < series.Count; index++)
        {
            Assert.Equal(series.Values[index], observations.DependentValues[index]);
        }
    }

    [Fact]
    public void AdapterRejectsANonUniformAxis()
    {
        SampledSeries series = SeriesFactory.CreateTimestampedSeries([3d, 5d, 7d]);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ObservationSet.FromSampledSeries(series));
    }

    [Fact]
    public void AdapterRejectsNonRepresentableCoordinates()
    {
        TimeAxis axis = TimeAxis.CreateUniform(3, 1e308, "second");
        SampledSeries series = new SampledSeries([3d, 5d, 7d], axis, "unit", MissingValuePolicy.AllowMissing, InfiniteValuePolicy.AllowInfinity);

        Assert.Throws<ArithmeticException>(
            () => ObservationSet.FromSampledSeries(series));
    }

    [Fact]
    public void RetainedSourceRoundTripsThroughTheResult()
    {
        ObservationSet observations = new([0d, 1d, 2d, 3d], [3d, 5d, 7d, 9d], "sample", "unit");

        CurveFitResult retained = _regressor.Fit(observations, new CurveFitOptions(retainSource: true), Context()).Value;
        CurveFitResult discarded = _regressor.Fit(observations, new CurveFitOptions(), Context()).Value;

        Assert.True(retained.Source is not null, "RetainSource keeps the observation set alive");
        Assert.True(retained.Source.Count == observations.Count, "the retained source is the supplied set");
        Assert.True(discarded.Source is null, "the default policy publishes no source reference");
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }
}
