using TensorSpace.Core.Data;

namespace TensorSpace.Core.Tests.Fixtures;

internal enum SyntheticFrequencyUnit
{
    CyclesPerSample = 0,
    CyclesPerTimeUnit = 1,
}

internal static class SyntheticSignalGenerator
{
    public static SampledSeries CreateCosine(
        int count,
        double amplitude,
        double frequency,
        double phase,
        double bias = 0,
        double sampleInterval = 1,
        string sampleIntervalUnit = "sample",
        SyntheticFrequencyUnit frequencyUnit = SyntheticFrequencyUnit.CyclesPerSample,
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

        if (!Enum.IsDefined(frequencyUnit))
        {
            throw new ArgumentOutOfRangeException(nameof(frequencyUnit), frequencyUnit, "Unsupported frequency unit.");
        }

        if (double.IsNaN(frequency) || double.IsInfinity(frequency))
        {
            throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Frequency must be finite.");
        }

        if (frequency < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Frequency must be zero or greater.");
        }

        if (double.IsNaN(phase) || double.IsInfinity(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "Phase must be finite.");
        }

        if (double.IsNaN(bias) || double.IsInfinity(bias))
        {
            throw new ArgumentOutOfRangeException(nameof(bias), bias, "Bias must be finite.");
        }

        if (sampleInterval <= 0 || double.IsNaN(sampleInterval) || double.IsInfinity(sampleInterval))
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(sampleIntervalUnit))
        {
            throw new ArgumentException("Sample interval unit is required.", nameof(sampleIntervalUnit));
        }

        double frequencyCyclesPerSample = frequencyUnit switch
        {
            SyntheticFrequencyUnit.CyclesPerSample => frequency,
            SyntheticFrequencyUnit.CyclesPerTimeUnit => frequency * sampleInterval,
            _ => throw new ArgumentOutOfRangeException(nameof(frequencyUnit), frequencyUnit, "Unsupported frequency unit."),
        };

        if (frequencyCyclesPerSample > 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Frequency exceeds Nyquist boundary (0.5 cycles/sample).");
        }

        double[] values = new double[count];
        for (int i = 0; i < count; i++)
        {
            double angle = 2 * Math.PI * frequencyCyclesPerSample * i + phase;
            values[i] = bias + (amplitude * Math.Cos(angle));
        }

        TimeAxis axis = TimeAxis.CreateUniform(count, sampleInterval, sampleIntervalUnit);
        return new SampledSeries(values, axis, valueUnit, MissingValuePolicy.RejectMissing, InfiniteValuePolicy.RejectInfinity);
    }
}
