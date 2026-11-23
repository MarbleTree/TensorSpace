using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Spectral;

public class SpectralEstimatorTests
{
    private readonly SpectralEstimator _estimator = new();

    [Fact]
    public void Estimate_RecoversBinCenteredCosineAmplitudeAndBins()
    {
        const int sampleCount = 128;
        const int expectedBin = 8;
        const double amplitude = 3;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = amplitude * Math.Cos(2 * Math.PI * expectedBin * n / sampleCount);
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(samples);
        WindowDefinition window = WindowFunction.Create(sampleCount, WindowType.Rectangular);
        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        SpectrumResult spectrum = result.Value;
        Assert.Equal((sampleCount / 2) + 1, spectrum.Bins.Length);
        Assert.Equal(expectedBin / (double)sampleCount, spectrum.Bins[expectedBin].FrequencyCyclesPerSample, 14);
        Assert.Equal(amplitude, spectrum.Bins[expectedBin].OneSidedAmplitude, precision: 12);
        Assert.Equal((double)expectedBin / sampleCount, spectrum.Bins[expectedBin].Frequency, precision: 14);
        Assert.Equal(1d / sampleCount, spectrum.FrequencyResolution, precision: 14);
        Assert.Equal(DftScalingConvention.UnnormalizedForward, spectrum.ScalingConvention);
        Assert.Equal(192, spectrum.Bins[expectedBin].DftReal, precision: 10);
        Assert.InRange(Math.Abs(spectrum.Bins[expectedBin].DftImaginary), 0, 1e-10);
        Assert.Equal(576, spectrum.Bins[expectedBin].OneSidedPowerSpectralDensity, precision: 10);
        Assert.Equal(4.5, spectrum.Bins[expectedBin].OneSidedPowerSpectralDensity * spectrum.FrequencyResolution, precision: 12);

        for (int k = 1; k < spectrum.Bins.Length; k++)
        {
            if (k != expectedBin)
            {
                Assert.True(spectrum.Bins[k].OneSidedAmplitude < 1e-12, $"Unexpected amplitude at bin {k}: {spectrum.Bins[k].OneSidedAmplitude:R}");
            }
        }
    }

    [Fact]
    public void Estimate_ResolvesTwoBinCenteredCosines()
    {
        const int sampleCount = 256;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = (2 * Math.Cos(2 * Math.PI * 5 * n / sampleCount))
                + (0.75 * Math.Cos(2 * Math.PI * 40 * n / sampleCount));
        }

        SpectrumResult spectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value;

        Assert.Equal(2, spectrum.Bins[5].OneSidedAmplitude, precision: 12);
        Assert.Equal(0.75, spectrum.Bins[40].OneSidedAmplitude, precision: 12);
        Assert.True(spectrum.Bins[5].OneSidedAmplitude > spectrum.Bins[40].OneSidedAmplitude);
    }

    [Fact]
    public void Estimate_ConstantSignalHasOnlyDcForRectangularWindow()
    {
        const double value = 2.5;
        const int sampleCount = 16;
        double[] samples = Enumerable.Repeat(value, sampleCount).ToArray();

        SpectrumResult spectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value;

        Assert.Equal(value, spectrum.Bins[0].OneSidedAmplitude, precision: 14);
        for (int k = 1; k < spectrum.Bins.Length; k++)
        {
            Assert.True(spectrum.Bins[k].OneSidedAmplitude < 1e-13);
        }
    }

    [Fact]
    public void Estimate_ConvertsFrequencyUsingNonUnitSampleInterval()
    {
        const int sampleCount = 32;
        const int bin = 4;
        const double sampleInterval = 0.25;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = Math.Cos(2 * Math.PI * bin * n / sampleCount);
        }

        SpectrumResult spectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples, sampleInterval, "seconds"),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value;

        Assert.Equal("cycles per seconds", spectrum.FrequencyUnit);
        Assert.Equal(0.125, spectrum.FrequencyResolution, precision: 14);
        Assert.Equal(0.5, spectrum.Bins[bin].Frequency, precision: 14);
        Assert.Equal(4d / sampleCount, spectrum.Bins[bin].FrequencyCyclesPerSample, precision: 14);
    }

    [Theory]
    [InlineData(7, 2, 1d / 7, 1.25, 5.46875)]
    [InlineData(8, 4, 1d / 8, 2, 32)]
    public void Estimate_MapsOddAndEvenBinsAndNyquist(int sampleCount, int bin, double frequencyResolution, double expectedAmplitude, double expectedPsd)
    {
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = expectedAmplitude * Math.Cos(2 * Math.PI * bin * n / sampleCount);
        }

        SpectrumResult spectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value;

        Assert.Equal((sampleCount / 2) + 1, spectrum.Bins.Length);
        Assert.Equal(frequencyResolution, spectrum.FrequencyResolution, precision: 14);
        Assert.Equal((double)bin / sampleCount, spectrum.Bins[bin].FrequencyCyclesPerSample, precision: 14);
        Assert.Equal(expectedAmplitude, spectrum.Bins[bin].OneSidedAmplitude, precision: 12);
        Assert.Equal(expectedPsd, spectrum.Bins[bin].OneSidedPowerSpectralDensity, precision: 12);
    }

    [Theory]
    [InlineData(WindowType.Hann)]
    [InlineData(WindowType.Blackman)]
    public void Estimate_FailsForZeroGainAndZeroEnergySymmetricTwoSampleWindows(WindowType type)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, -1]);
        WindowDefinition window = WindowFunction.Create(2, type, WindowConvention.Symmetric);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.ZeroCoherentGain, result.ErrorCode);
        Assert.Contains(result.Warnings, warning => warning.Code == SpectrumErrorCodes.ZeroWindowEnergy);
    }

    [Fact]
    public void Estimate_UsesCoherentGainAndEnergyFromSelectedWindow()
    {
        const int sampleCount = 64;
        const int bin = 7;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = 2 * Math.Cos(2 * Math.PI * bin * n / sampleCount);
        }

        WindowDefinition hann = WindowFunction.Create(sampleCount, WindowType.Hann);
        SpectrumResult spectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples), hann, new NumericContext()).Value;

        Assert.True(Math.Abs(spectrum.Bins[bin].OneSidedAmplitude - 2) < 2e-4);
        Assert.Same(hann, spectrum.Window);
    }

    [Fact]
    public void Estimate_ReportsPhysicalPowerSpectralDensityDistinctFromAmplitude()
    {
        const int sampleCount = 32;
        const int bin = 3;
        const double amplitude = 2;
        const double sampleInterval = 0.25;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = amplitude * Math.Cos(2 * Math.PI * bin * n / sampleCount);
        }

        SpectrumBin spectrumBin = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples, sampleInterval, "seconds"),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value.Bins[bin];

        Assert.Equal(amplitude, spectrumBin.OneSidedAmplitude, precision: 12);
        Assert.Equal(16, spectrumBin.OneSidedPowerSpectralDensity, precision: 12);
        Assert.NotEqual(spectrumBin.OneSidedAmplitude, spectrumBin.OneSidedPowerSpectralDensity);
    }

    [Fact]
    public void Estimate_UsesNegativeExponentForwardDftSignConvention()
    {
        const int sampleCount = 16;
        const int bin = 3;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = Math.Sin(2 * Math.PI * bin * n / sampleCount);
        }

        SpectrumBin coefficient = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples),
            WindowFunction.Create(sampleCount, WindowType.Rectangular),
            new NumericContext()).Value.Bins[bin];

        Assert.InRange(Math.Abs(coefficient.DftReal), 0, 1e-12);
        Assert.Equal(-sampleCount / 2d, coefficient.DftImaginary, precision: 12);
    }

    [Fact]
    public void Estimate_OffBinCosineShowsExpectedLeakageAndMatchesDirectDftReference()
    {
        const int sampleCount = 128;
        const double cyclesPerSample = 8.5 / sampleCount;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = Math.Cos(2 * Math.PI * cyclesPerSample * n);
        }

        WindowDefinition rectangular = WindowFunction.Create(sampleCount, WindowType.Rectangular);
        WindowDefinition hann = WindowFunction.Create(sampleCount, WindowType.Hann);
        SpectrumResult rectangularSpectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples), rectangular, new NumericContext()).Value;
        SpectrumResult hannSpectrum = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries(samples), hann, new NumericContext()).Value;

        int referenceBin = 9;
        double expectedReal = 0;
        double expectedImaginary = 0;
        for (int n = 0; n < sampleCount; n++)
        {
            double angle = 2 * Math.PI * referenceBin * n / sampleCount;
            expectedReal += samples[n] * rectangular.Coefficients[n] * Math.Cos(angle);
            expectedImaginary -= samples[n] * rectangular.Coefficients[n] * Math.Sin(angle);
        }

        Assert.Equal(expectedReal, rectangularSpectrum.Bins[referenceBin].DftReal, precision: 10);
        Assert.Equal(expectedImaginary, rectangularSpectrum.Bins[referenceBin].DftImaginary, precision: 10);
        Assert.True(hannSpectrum.Bins[20].OneSidedAmplitude < rectangularSpectrum.Bins[20].OneSidedAmplitude / 100);
    }

    [Fact]
    public void Estimate_IsDeterministicAndDoesNotMutateInput()
    {
        double[] values = [1, -2, 0.25, 4, 3, 0, -1, 2];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        double[] original = values.ToArray();
        WindowDefinition window = WindowFunction.Create(values.Length, WindowType.Hamming, WindowConvention.Periodic);
        NumericContext context = new(seed: 55);

        SpectrumResult first = _estimator.Estimate(input, window, context).Value;
        SpectrumResult second = _estimator.Estimate(input, window, context).Value;

        Assert.Equal(original, input.Values);
        Assert.True(first.Bins.SequenceEqual(second.Bins));
        Assert.IsAssignableFrom<IImmutableList<SpectrumBin>>(first.Bins);
    }

    [Fact]
    public void Estimate_RejectsTimestampedAxisAndLengthMismatch()
    {
        WindowDefinition threeSampleWindow = WindowFunction.Create(3, WindowType.Rectangular);
        NumericResult<SpectrumResult> timestamped = _estimator.Estimate(
            SeriesFactory.CreateTimestampedSeries([1, 2, 3]),
            threeSampleWindow,
            new NumericContext());
        NumericResult<SpectrumResult> mismatch = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries([1, 2, 3, 4]),
            threeSampleWindow,
            new NumericContext());

        Assert.False(timestamped.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.InvalidAxisKind, timestamped.ErrorCode);
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.InvalidWindowLength, mismatch.ErrorCode);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Estimate_RejectsNonFiniteInputRegardlessOfContainerPolicy(double value)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, value, 2]);
        WindowDefinition window = WindowFunction.Create(3, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.NonFiniteInput, result.ErrorCode);
    }

    [Fact]
    public void Estimate_EnforcesIterationMemoryCancellationAndTimeBudgets()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3, 4]);
        WindowDefinition window = WindowFunction.Create(4, WindowType.Rectangular);

        NumericContext accepted = new(budget: new NumericBudget(20, 32, null));
        NumericContext tooFewIterations = new(budget: new NumericBudget(19, 32, null));
        NumericContext tooLittleTime = new(budget: new NumericBudget(20, 32, TimeSpan.FromTicks(1)));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.True(_estimator.Estimate(input, window, accepted).IsSuccess);
        Assert.Equal(SpectrumErrorCodes.ResourceBudgetExceeded,
            _estimator.Estimate(input, window, tooFewIterations).ErrorCode);
        Assert.Equal(SpectrumErrorCodes.TimeBudgetExceeded,
            _estimator.Estimate(input, window, tooLittleTime).ErrorCode);
        Assert.Equal(SpectrumErrorCodes.CancellationRequested,
            _estimator.Estimate(input, window, new NumericContext(cancellationToken: cancellation.Token)).ErrorCode);

        double[] largeSamples = new double[22_000];
        SampledSeries largeInput = SeriesFactory.CreateUniformSeries(largeSamples);
        WindowDefinition largeWindow = WindowFunction.Create(largeSamples.Length, WindowType.Rectangular);
        NumericContext tooLittleMemory = new(budget: new NumericBudget(500_000, 1, null));
        Assert.Equal(SpectrumErrorCodes.ResourceBudgetExceeded,
            _estimator.Estimate(largeInput, largeWindow, tooLittleMemory).ErrorCode);
    }

    [Fact]
    public void Estimate_HandlesZeroSignalWithoutNonFiniteOutputs()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([0, 0, 0, 0, 0]);
        SpectrumResult spectrum = _estimator.Estimate(
            input,
            WindowFunction.Create(5, WindowType.Rectangular),
            new NumericContext()).Value;

        Assert.All(spectrum.Bins, bin =>
        {
            Assert.True(double.IsFinite(bin.OneSidedAmplitude));
            Assert.True(double.IsFinite(bin.OneSidedPowerSpectralDensity));
            Assert.Equal(0, bin.OneSidedAmplitude);
            Assert.Equal(0, bin.OneSidedPowerSpectralDensity);
        });
    }

    [Theory]
    [InlineData(1e200, 1e-200, 1e200)]
    [InlineData(1e-200, 1e200, 1e-200)]
    public void Estimate_PsdAvoidsIntermediateOverflowAndUnderflow(double sample, double sampleInterval, double expectedPsd)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([sample], sampleInterval, "time-unit");
        WindowDefinition window = WindowFunction.Create(1, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedPsd, result.Value.Bins[0].OneSidedPowerSpectralDensity, precision: 12);
        Assert.True(double.IsFinite(result.Value.Bins[0].OneSidedPowerSpectralDensity));
    }

    [Fact]
    public void Estimate_FrequencyResolutionSupportsLargestFiniteInterval()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1], double.MaxValue, "seconds");
        WindowDefinition window = WindowFunction.Create(1, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        double expectedResolution = 1 / double.MaxValue;
        Assert.True(result.Value.FrequencyResolution > 0);
        Assert.True(double.IsFinite(result.Value.FrequencyResolution));
        Assert.True(Math.Abs(result.Value.FrequencyResolution - expectedResolution) <= expectedResolution * 1e-14);
        Assert.Equal(double.MaxValue, result.Value.Bins[0].OneSidedPowerSpectralDensity);
    }

    [Fact]
    public void Estimate_FailsWhenFrequencyResolutionIsNotRepresentable()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1], double.Epsilon, "seconds");
        WindowDefinition window = WindowFunction.Create(1, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.NumericalFailure, result.ErrorCode);
    }

    [Fact]
    public void Estimate_FailsInsteadOfReturningNonFiniteOrUnderflowedPsd()
    {
        WindowDefinition window = WindowFunction.Create(1, WindowType.Rectangular);
        NumericResult<SpectrumResult> overflow = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries([1e200], 1e200, "seconds"),
            window,
            new NumericContext());
        NumericResult<SpectrumResult> underflow = _estimator.Estimate(
            SeriesFactory.CreateUniformSeries([double.Epsilon], double.Epsilon, "seconds"),
            window,
            new NumericContext());

        Assert.False(overflow.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.NumericalFailure, overflow.ErrorCode);
        Assert.False(underflow.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.NumericalFailure, underflow.ErrorCode);
    }

    [Fact]
    public void Estimate_PreservesAmplitudeAndPsdForLargeSamplesWithSmallInterval()
    {
        const int sampleCount = 8;
        double[] samples = Enumerable.Repeat(1e200, sampleCount).ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(samples, 1e-200, "time-unit");
        WindowDefinition rectangular = WindowFunction.Create(sampleCount, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, rectangular, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(1e200, result.Value.Bins[0].OneSidedAmplitude, precision: 12);
        Assert.Equal(8e200, result.Value.Bins[0].OneSidedPowerSpectralDensity, precision: 12);
    }

    [Fact]
    public void Estimate_HandlesSmallFiniteCoherentGainAndEnergy()
    {
        const double sample = 1e200;
        SampledSeries input = SeriesFactory.CreateUniformSeries([sample, sample], 1e-200, "time-unit");
        WindowDefinition window = WindowFunction.Create(2, WindowType.Hamming, WindowConvention.Symmetric);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.True(window.CoefficientSum > 0);
        Assert.True(window.Energy > 0);
        Assert.Equal(sample, result.Value.Bins[0].OneSidedAmplitude, precision: 12);
        Assert.Equal(2e200, result.Value.Bins[0].OneSidedPowerSpectralDensity, precision: 12);
    }

    [Fact]
    public void Estimate_HandlesLargeFiniteCoherentGainAndEnergy()
    {
        const int sampleCount = 1024;
        const double sample = 1e150;
        SampledSeries input = SeriesFactory.CreateUniformSeries(
            Enumerable.Repeat(sample, sampleCount).ToArray(),
            1e-300,
            "time-unit");
        WindowDefinition window = WindowFunction.Create(sampleCount, WindowType.Rectangular);

        NumericResult<SpectrumResult> result = _estimator.Estimate(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(sample, result.Value.Bins[0].OneSidedAmplitude, precision: 12);
        Assert.True(Math.Abs(result.Value.Bins[0].OneSidedPowerSpectralDensity - sampleCount) < 1e-8);
    }
}
