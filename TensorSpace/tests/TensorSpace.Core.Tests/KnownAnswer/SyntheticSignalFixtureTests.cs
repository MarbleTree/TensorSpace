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
}
