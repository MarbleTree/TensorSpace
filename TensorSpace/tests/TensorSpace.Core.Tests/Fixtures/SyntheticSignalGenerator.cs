using TensorSpace.Core.Data;

namespace TensorSpace.Core.Tests.Fixtures;

internal static class SyntheticSignalGenerator
{
    public static SampledSeries CreateCosine(
        int count,
        double amplitude,
        double frequencyCyclesPerSample,
        double phase,
        double bias = 0,
        double sampleInterval = 1,
        string sampleIntervalUnit = "sample",
        string valueUnit = "unit")
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count must be greater than zero.");
        }

        if (double.IsNaN(amplitude) || double.IsInfinity(amplitude))
        {
            throw new ArgumentOutOfRangeException(nameof(amplitude), amplitude, "Amplitude must be finite.");
        }

        if (double.IsNaN(frequencyCyclesPerSample) || double.IsInfinity(frequencyCyclesPerSample))
        {
            throw new ArgumentOutOfRangeException(nameof(frequencyCyclesPerSample), frequencyCyclesPerSample, "Frequency must be finite.");
        }

        if (double.IsNaN(phase) || double.IsInfinity(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "Phase must be finite.");
        }

        if (double.IsNaN(bias) || double.IsInfinity(bias))
        {
            throw new ArgumentOutOfRangeException(nameof(bias), bias, "Bias must be finite.");
        }

        double[] values = new double[count];
        for (int i = 0; i < count; i++)
        {
            double angle = 2 * Math.PI * frequencyCyclesPerSample * i + phase;
            values[i] = bias + (amplitude * Math.Cos(angle));
        }

        TimeAxis axis = TimeAxis.CreateUniform(count, sampleInterval, sampleIntervalUnit);
        return new SampledSeries(values, axis, valueUnit, MissingValuePolicy.RejectNonFinite);
    }
}
