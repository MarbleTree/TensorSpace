using TensorSpace.Core.Tests.Fixtures;

namespace TensorSpace.Core.Tests.KnownAnswer;

public class SyntheticSignalFixtureTests
{
    [Fact]
    public void CosineFixture_MatchesAnalyticalValues()
    {
        const int count = 4;
        const double amplitude = 2;
        const double frequency = 0.25;
        const double phase = 0;
        const double bias = 1;

        var series = SyntheticSignalGenerator.CreateCosine(count, amplitude, frequency, phase, bias);

        double[] expected = [3, 1, -1, 1];
        Assert.Equal(expected.Length, series.Count);

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], series[i], precision: 12);
        }
    }

    [Fact]
    public void CosineFixture_IsDeterministicAcrossRuns()
    {
        var seriesA = SyntheticSignalGenerator.CreateCosine(16, 1.25, 0.1, Math.PI / 3, 0.5);
        var seriesB = SyntheticSignalGenerator.CreateCosine(16, 1.25, 0.1, Math.PI / 3, 0.5);

        Assert.Equal(seriesA.Count, seriesB.Count);
        for (int i = 0; i < seriesA.Count; i++)
        {
            Assert.Equal(seriesA[i], seriesB[i], precision: 14);
        }
    }

    [Fact]
    public void CosineFixture_ConvertsFrequencyUnitsCorrectly()
    {
        const int count = 8;
        const double amplitude = 1;
        const double phase = 0;
        const double bias = 0;

        var perSample = SyntheticSignalGenerator.CreateCosine(
            count,
            amplitude,
            frequency: 0.25,
            phase,
            bias,
            sampleInterval: 2,
            frequencyUnit: SyntheticFrequencyUnit.CyclesPerSample);

        var perTimeUnit = SyntheticSignalGenerator.CreateCosine(
            count,
            amplitude,
            frequency: 0.125,
            phase,
            bias,
            sampleInterval: 2,
            frequencyUnit: SyntheticFrequencyUnit.CyclesPerTimeUnit);

        for (int i = 0; i < count; i++)
        {
            Assert.Equal(perSample[i], perTimeUnit[i], precision: 14);
        }
    }

    [Fact]
    public void CosineFixture_AllowsNyquistBoundary()
    {
        var series = SyntheticSignalGenerator.CreateCosine(6, amplitude: 1, frequency: 0.5, phase: 0);

        double[] expected = [1, -1, 1, -1, 1, -1];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], series[i], precision: 12);
        }
    }

    [Fact]
    public void CosineFixture_ZeroAmplitudeProducesBiasOnly()
    {
        var series = SyntheticSignalGenerator.CreateCosine(5, amplitude: 0, frequency: 0.25, phase: Math.PI / 4, bias: 3.5);

        for (int i = 0; i < series.Count; i++)
        {
            Assert.Equal(3.5, series[i], precision: 14);
        }
    }

    [Fact]
    public void CosineFixture_RejectsInvalidParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticSignalGenerator.CreateCosine(0, 1, 0.1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticSignalGenerator.CreateCosine(2, 1, -0.1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticSignalGenerator.CreateCosine(2, 1, 0.51, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticSignalGenerator.CreateCosine(2, 1, 0.1, 0, sampleInterval: 0));
        Assert.Throws<ArgumentException>(() => SyntheticSignalGenerator.CreateCosine(2, 1, 0.1, 0, sampleIntervalUnit: " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticSignalGenerator.CreateCosine(2, 1, 0.1, 0, frequencyUnit: (SyntheticFrequencyUnit)999));
    }
}
