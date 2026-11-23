using TensorSpace.Core.Data;

namespace TensorSpace.Core.Tests.Data;

public class TimeAxisTests
{
    [Fact]
    public void CreateUniform_CreatesExpectedAxis()
    {
        TimeAxis axis = TimeAxis.CreateUniform(4, 0.5, "seconds");

        Assert.Equal(TimeAxisKind.Uniform, axis.Kind);
        Assert.Equal(4, axis.Count);
        Assert.Equal(0.5, axis.SampleInterval);
        Assert.Equal("seconds", axis.SampleIntervalUnit);
    }

    [Fact]
    public void CreateUniform_RejectsInvalidArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TimeAxis.CreateUniform(0, 1, "seconds"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimeAxis.CreateUniform(1, 0, "seconds"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimeAxis.CreateUniform(1, double.NaN, "seconds"));
        Assert.Throws<ArgumentException>(() => TimeAxis.CreateUniform(1, 1, "  "));
    }

    [Fact]
    public void FromTimestamps_CopiesInputForImmutability()
    {
        DateTimeOffset[] input =
        [
            new(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
            new(2026, 01, 01, 0, 1, 0, TimeSpan.Zero),
        ];

        TimeAxis axis = TimeAxis.FromTimestamps(input);
        input[1] = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 01, 01, 0, 1, 0, TimeSpan.Zero), axis.Timestamps[1]);
    }

    [Fact]
    public void FromTimestamps_RejectsNonMonotonicInput()
    {
        DateTimeOffset[] input =
        [
            new(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
            new(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
        ];

        Assert.Throws<ArgumentException>(() => TimeAxis.FromTimestamps(input));
    }

    [Fact]
    public void TimestampedAxis_RejectsUniformOnlyAccess()
    {
        DateTimeOffset[] input =
        [
            new(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
            new(2026, 01, 01, 0, 1, 0, TimeSpan.Zero),
        ];

        TimeAxis axis = TimeAxis.FromTimestamps(input);

        Assert.Throws<InvalidOperationException>(() => _ = axis.SampleInterval);
        Assert.Throws<InvalidOperationException>(() => _ = axis.SampleIntervalUnit);
    }

    [Fact]
    public void UniformAxis_RejectsTimestampAccess()
    {
        TimeAxis axis = TimeAxis.CreateUniform(3, 1, "sample");

        Assert.Throws<InvalidOperationException>(() => _ = axis.Timestamps.Count);
    }

    [Fact]
    public void TryGetUniformSampleInterval_ReturnsFalseForTimestampedAxis()
    {
        DateTimeOffset[] input =
        [
            new(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
            new(2026, 01, 01, 0, 1, 0, TimeSpan.Zero),
        ];

        TimeAxis axis = TimeAxis.FromTimestamps(input);

        bool isUniform = axis.TryGetUniformSampleInterval(out double interval, out string? unit);

        Assert.False(isUniform);
        Assert.Equal(0, interval);
        Assert.Null(unit);
    }

    [Fact]
    public void TryGetUniformSampleInterval_ReturnsValuesForUniformAxis()
    {
        TimeAxis axis = TimeAxis.CreateUniform(3, 0.25, "days");

        bool isUniform = axis.TryGetUniformSampleInterval(out double interval, out string? unit);

        Assert.True(isUniform);
        Assert.Equal(0.25, interval);
        Assert.Equal("days", unit);
    }
}
