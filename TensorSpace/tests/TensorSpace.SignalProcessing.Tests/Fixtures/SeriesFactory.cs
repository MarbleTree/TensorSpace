using TensorSpace.Core.Data;

namespace TensorSpace.SignalProcessing.Tests.Fixtures;

internal static class SeriesFactory
{
    public static SampledSeries CreateUniformSeries(double[] values, double sampleInterval = 1, string sampleIntervalUnit = "sample", string valueUnit = "unit")
    {
        TimeAxis axis = TimeAxis.CreateUniform(values.Length, sampleInterval, sampleIntervalUnit);
        return new SampledSeries(values, axis, valueUnit, MissingValuePolicy.AllowMissing, InfiniteValuePolicy.AllowInfinity);
    }

    public static SampledSeries CreateTimestampedSeries(double[] values)
    {
        DateTimeOffset[] timestamps = new DateTimeOffset[values.Length];
        DateTimeOffset start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < values.Length; i++)
        {
            timestamps[i] = start.AddMinutes(i + (i / 2));
        }

        TimeAxis axis = TimeAxis.FromTimestamps(timestamps);
        return new SampledSeries(values, axis, "unit", MissingValuePolicy.AllowMissing, InfiniteValuePolicy.AllowInfinity);
    }

    public static double[] CreateLinearSeries(int count, double intercept, double slope)
    {
        double[] values = new double[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = intercept + (slope * i);
        }

        return values;
    }
}
