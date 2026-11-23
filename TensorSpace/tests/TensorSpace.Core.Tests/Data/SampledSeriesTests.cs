using TensorSpace.Core.Data;

namespace TensorSpace.Core.Tests.Data;

public class SampledSeriesTests
{
    [Fact]
    public void Constructor_CopiesValuesForImmutability()
    {
        double[] values = [1, 2, 3];
        TimeAxis axis = TimeAxis.CreateUniform(3, 1, "sample");

        SampledSeries series = new(values, axis, "unit");
        values[0] = 999;

        Assert.Equal(1, series[0]);
    }

    [Fact]
    public void Constructor_RejectsNaNByDefault()
    {
        double[] values = [1, double.NaN];
        TimeAxis axis = TimeAxis.CreateUniform(2, 1, "sample");

        Assert.Throws<ArgumentException>(() => new SampledSeries(values, axis, "unit"));
    }

    [Fact]
    public void Constructor_AllowsMissingNaN_WhenMissingPolicyAllows()
    {
        double[] values = [1, double.NaN];
        TimeAxis axis = TimeAxis.CreateUniform(2, 1, "sample");

        SampledSeries series = new(values, axis, "unit", MissingValuePolicy.AllowMissing, InfiniteValuePolicy.RejectInfinity);

        Assert.True(double.IsNaN(series[1]));
    }

    [Fact]
    public void Constructor_RejectsInfinity_WhenInfinityPolicyRejects()
    {
        double[] values = [1, double.PositiveInfinity];
        TimeAxis axis = TimeAxis.CreateUniform(2, 1, "sample");

        Assert.Throws<ArgumentException>(() => new SampledSeries(values, axis, "unit", MissingValuePolicy.AllowMissing, InfiniteValuePolicy.RejectInfinity));
    }

    [Fact]
    public void Constructor_AllowsInfinity_WhenInfinityPolicyAllows()
    {
        double[] values = [1, double.NegativeInfinity];
        TimeAxis axis = TimeAxis.CreateUniform(2, 1, "sample");

        SampledSeries series = new(values, axis, "unit", MissingValuePolicy.RejectMissing, InfiniteValuePolicy.AllowInfinity);

        Assert.Equal(double.NegativeInfinity, series[1]);
    }

    [Fact]
    public void Constructor_RejectsWhenAxisCountDoesNotMatchValues()
    {
        double[] values = [1, 2];
        TimeAxis axis = TimeAxis.CreateUniform(3, 1, "sample");

        Assert.Throws<ArgumentException>(() => new SampledSeries(values, axis, "unit"));
    }

    [Fact]
    public void Constructor_RejectsEmptyValues()
    {
        double[] values = [];
        TimeAxis axis = TimeAxis.CreateUniform(1, 1, "sample");

        Assert.Throws<ArgumentException>(() => new SampledSeries(values, axis, "unit"));
    }

    [Fact]
    public void Constructor_RejectsMissingUnit()
    {
        double[] values = [1];
        TimeAxis axis = TimeAxis.CreateUniform(1, 1, "sample");

        Assert.Throws<ArgumentException>(() => new SampledSeries(values, axis, " "));
    }

    [Fact]
    public void Constructor_RejectsInvalidEnumValues()
    {
        double[] values = [1];
        TimeAxis axis = TimeAxis.CreateUniform(1, 1, "sample");

        Assert.Throws<ArgumentOutOfRangeException>(() => new SampledSeries(values, axis, "unit", (MissingValuePolicy)999, InfiniteValuePolicy.RejectInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SampledSeries(values, axis, "unit", MissingValuePolicy.RejectMissing, (InfiniteValuePolicy)999));
    }
}
