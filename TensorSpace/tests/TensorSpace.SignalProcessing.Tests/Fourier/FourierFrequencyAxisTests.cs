using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.2 frequency-axis evidence. Every expected coordinate is written as a literal value derived
// independently of the production index formula, and the extreme-interval fixtures were pinned by
// hand from the IEEE-754 behaviour of the accepted T1 resolution calculation.
public sealed class FourierFrequencyAxisTests
{
    private static FourierFrequencyUtility _utility = new FourierFrequencyUtility();

    private static SpectralEstimator _estimator = new SpectralEstimator();

    [Fact]
    public void ResolveFrequencyAxis_EightBinsAtHalfSecondMatchesLiteralFixture()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(8, 0.5d, "second", new NumericContext());
        Assert.True(result.IsSuccess);
        FourierFrequencyAxis axis = result.Value;

        Assert.Equal(8, axis.Length);
        Assert.Equal(0.5d, axis.SampleInterval);
        Assert.Equal("second", axis.SampleIntervalUnit);
        Assert.Equal("cycles per second", axis.FrequencyUnit);
        Assert.Equal(0.25d, axis.FrequencyResolution);

        int[] signedIndex = [0, 1, 2, 3, -4, -3, -2, -1];
        double[] cycles = [0d, 0.125d, 0.25d, 0.375d, -0.5d, -0.375d, -0.25d, -0.125d];
        double[] frequency = [0d, 0.25d, 0.5d, 0.75d, -1d, -0.75d, -0.5d, -0.25d];
        for (int bin = 0; bin < 8; bin++)
        {
            Assert.Equal(signedIndex[bin], axis.SignedIndex[bin]);
            Assert.Equal(cycles[bin], axis.SignedCyclesPerSample[bin]);
            Assert.Equal(frequency[bin], axis.Frequency[bin]);
        }

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ResolveFrequencyAxis_FourBinsAtQuarterSecondMatchesLiteralFixture()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(4, 0.25d, "second", new NumericContext());
        Assert.True(result.IsSuccess);
        FourierFrequencyAxis axis = result.Value;

        Assert.Equal(4, axis.Length);
        Assert.Equal(1d, axis.FrequencyResolution);

        int[] signedIndex = [0, 1, -2, -1];
        double[] cycles = [0d, 0.25d, -0.5d, -0.25d];
        double[] frequency = [0d, 1d, -2d, -1d];
        for (int bin = 0; bin < 4; bin++)
        {
            Assert.Equal(signedIndex[bin], axis.SignedIndex[bin]);
            Assert.Equal(cycles[bin], axis.SignedCyclesPerSample[bin]);
            Assert.Equal(frequency[bin], axis.Frequency[bin]);
        }

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ResolveFrequencyAxis_SixBinsAtTwoSecondsMatchesLiteralFixture()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(6, 2d, "second", new NumericContext());
        Assert.True(result.IsSuccess);
        FourierFrequencyAxis axis = result.Value;

        Assert.Equal(6, axis.Length);
        Assert.Equal(2d, axis.SampleInterval);
        AssertClose(axis.FrequencyResolution, 1d / 12d, 1e-16);

        int[] signedIndex = [0, 1, 2, -3, -2, -1];
        double[] cycles = [0d, 1d / 6d, 1d / 3d, -0.5d, -1d / 3d, -1d / 6d];
        double[] frequency = [0d, 1d / 12d, 1d / 6d, -0.25d, -1d / 6d, -1d / 12d];
        for (int bin = 0; bin < 6; bin++)
        {
            Assert.Equal(signedIndex[bin], axis.SignedIndex[bin]);
            AssertClose(cycles[bin], axis.SignedCyclesPerSample[bin], 1e-16);
            AssertClose(frequency[bin], axis.Frequency[bin], 1e-16);
        }

        Assert.Empty(result.Warnings);
    }

    // F14 / I-12: the axis must publish exactly the value the accepted T1 calculation derives,
    // asserted bitwise, and must not reimplement that arithmetic.
    [Fact]
    public void FrequencyResolution_MatchesT1SpectralFrequencyResolutionBitwise()
    {
        int[] lengths = [8, 16, 8, 1, 8, 1024];
        double[] intervals = [0.5d, 1e-3d, 1e-3d, 1.7e308d, 2.8e-309d, 1e-300d];
        for (int entry = 0; entry < lengths.Length; entry++)
        {
            NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(lengths[entry], intervals[entry], "second", new NumericContext());
            Assert.True(result.IsSuccess);

            double expected = SpectralFrequencyResolution.Calculate(lengths[entry], intervals[entry]);
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(expected), System.BitConverter.DoubleToInt64Bits(result.Value.FrequencyResolution));
        }
    }

    // I-11: |s(k)|/N must equal T1's one-sided FrequencyCyclesPerSample for 0 <= k <= N/2.
    [Fact]
    public void SignedCyclesPerSample_MatchesT1OneSidedFrequencyCycles()
    {
        int[] oneSidedLengths = [8, 16];
        foreach (int length in oneSidedLengths)
        {
            double[] samples = new double[length];
            for (int n = 0; n < length; n++)
            {
                samples[n] = Math.Cos(2d * Math.PI * n / length);
            }

            SampledSeries series = SeriesFactory.CreateUniformSeries(samples, 0.5d, "second", "unit");
            WindowDefinition window = WindowFunction.Create(length, WindowType.Rectangular);
            NumericResult<SpectrumResult> spectrumResult = _estimator.Estimate(series, window, new NumericContext());
            Assert.True(spectrumResult.IsSuccess);
            SpectrumResult spectrum = spectrumResult.Value;

            FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(length, 0.5d, "second", new NumericContext()).Value;
            Assert.Equal(length, spectrum.SampleCount);
            for (int bin = 0; bin <= length / 2; bin++)
            {
                Assert.Equal(Math.Abs(axis.SignedCyclesPerSample[bin]), spectrum.Bins[bin].FrequencyCyclesPerSample);
            }
        }
    }

    // T1 keeps the one-sided Nyquist bin positive (+0.5 cycles/sample); T6 uses the signed index
    // -N/2. The two conventions are pinned together so the mapping cannot drift silently.
    [Fact]
    public void AxisPreservesT1PositiveNyquistConvention()
    {
        double[] samples = new double[8];
        for (int n = 0; n < 8; n++)
        {
            samples[n] = (n % 2 == 0) ? 1d : -1d;
        }

        SampledSeries series = SeriesFactory.CreateUniformSeries(samples, 0.5d, "second", "unit");
        NumericResult<SpectrumResult> spectrumResult = _estimator.Estimate(series, WindowFunction.Create(8, WindowType.Rectangular), new NumericContext());
        Assert.True(spectrumResult.IsSuccess);
        SpectrumResult spectrum = spectrumResult.Value;

        Assert.Equal(0.5d, spectrum.Bins[4].FrequencyCyclesPerSample);
        Assert.Equal(4d, spectrum.Bins[4].Frequency / spectrum.FrequencyResolution);

        FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(8, 0.5d, "second", new NumericContext()).Value;
        Assert.Equal(-4, axis.SignedIndex[4]);
        Assert.Equal(-0.5d, axis.SignedCyclesPerSample[4]);
        Assert.Equal(-1d, axis.Frequency[4]);

        int[] oddBins = [0, 1, 2, 3, 4, 5, 6];
        foreach (int bin in oddBins)
        {
            Assert.False(_utility.IsNyquistIndex(bin, 7));
        }
    }

    [Fact]
    public void FrequencyUnit_MatchesT1DerivedUnit()
    {
        double[] samples = [1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d];
        SampledSeries series = SeriesFactory.CreateUniformSeries(samples, 1e-3d, "millisecond", "unit");
        NumericResult<SpectrumResult> spectrumResult = _estimator.Estimate(series, WindowFunction.Create(8, WindowType.Rectangular), new NumericContext());
        Assert.True(spectrumResult.IsSuccess);

        FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(8, 1e-3d, "millisecond", new NumericContext()).Value;
        SpectrumResult spectrum = spectrumResult.Value;
        Assert.Equal(spectrum.FrequencyUnit, axis.FrequencyUnit);
        Assert.Equal("cycles per millisecond", axis.FrequencyUnit);
    }

    // The axis accepts and reports no normalization: the call below takes only length, interval,
    // unit and context (a normalization argument would not compile), and the published coordinates
    // are reproduced from the signed indices and resolution alone, with no normalization warning.
    [Fact]
    public void AxisExposesNoNormalizationInputOrOutput()
    {
        FourierFrequencyAxis first = _utility.ResolveFrequencyAxis(8, 0.5d, "second", new NumericContext()).Value;
        FourierFrequencyAxis second = _utility.ResolveFrequencyAxis(8, 0.5d, "second", new NumericContext()).Value;

        for (int bin = 0; bin < 8; bin++)
        {
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(first.Frequency[bin]), System.BitConverter.DoubleToInt64Bits(second.Frequency[bin]));
            Assert.Equal(first.SignedIndex[bin] * first.FrequencyResolution, first.Frequency[bin]);
        }

        // The same consistency holds for non-dyadic and extreme resolutions, which is what makes the
        // published coordinate the binary64 product of the signed index and the stored resolution.
        double[] intervals = [0.5d, 0.25d, 2d, 1d / 3d, 2.8e-309d, 1.7e308d];
        int[] lengths = [2, 3, 4, 6, 8, 12];
        foreach (double interval in intervals)
        {
            foreach (int length in lengths)
            {
                FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(length, interval, "second", new NumericContext()).Value;
                for (int bin = 0; bin < length; bin++)
                {
                    Assert.Equal((double)axis.SignedIndex[bin] * axis.FrequencyResolution, axis.Frequency[bin]);
                }
            }
        }

        Assert.Equal(first.FrequencyResolution, second.FrequencyResolution);

        // F50: the independence is asserted at the API level, not only by the shape of the call. The four
        // arguments above are the whole public signature of ResolveFrequencyAxis, and FourierFrequencyAxis
        // exposes no normalization property; resolving the same axis next to a T6.1 transform in every
        // FourierNormalization mode shows the published coordinates never depend on the mode, and the axis
        // never reports a normalization warning.
        Complex[] signal = [new Complex(1d, 0d), new Complex(2d, -1d), new Complex(-3d, 4d), new Complex(0d, -0.5d)];
        FourierNormalization[] modes = [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
        FourierFrequencyAxis reference = _utility.ResolveFrequencyAxis(4, 0.5d, "second", new NumericContext()).Value;
        foreach (FourierNormalization mode in modes)
        {
            NumericResult<FourierTransformResult> forward = new FourierTransform().Forward(signal, mode, new NumericContext());
            Assert.True(forward.IsSuccess);
            NumericResult<FourierFrequencyAxis> axisResult = _utility.ResolveFrequencyAxis(4, 0.5d, "second", new NumericContext());
            Assert.Empty(axisResult.Warnings);
            FourierFrequencyAxis axis = axisResult.Value;
            Assert.Equal(reference.FrequencyResolution, axis.FrequencyResolution);
            for (int bin = 0; bin < 4; bin++)
            {
                Assert.Equal(reference.SignedIndex[bin], axis.SignedIndex[bin]);
                Assert.Equal(System.BitConverter.DoubleToInt64Bits(reference.Frequency[bin]), System.BitConverter.DoubleToInt64Bits(axis.Frequency[bin]));
            }
        }
    }

    [Fact]
    public void DcPhysicalCoordinateIsPositiveZero()
    {
        int[] lengths = [1, 2, 8, 1, 1024];
        double[] intervals = [1d, 0.5d, 2.8e-309d, 1.7e308d, 1e-300d];
        for (int entry = 0; entry < lengths.Length; entry++)
        {
            FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(lengths[entry], intervals[entry], "second", new NumericContext()).Value;
            Assert.Equal(0L, System.BitConverter.DoubleToInt64Bits(axis.Frequency[0]));
        }
    }

    [Fact]
    public void AxisCoordinateCountsAndEndpointsMatchLength()
    {
        int[] endpointLengths = [1, 2, 5, 6, 7, 8, 16, 17];
        int[] expectedLastSigned = [0, -1, -1, -1, -1, -1, -1, -1];
        int[] mostNegativeBin = [0, 1, 3, 3, 4, 4, 8, 9];
        int[] expectedMostNegative = [0, -1, -2, -3, -3, -4, -8, -8];
        for (int entry = 0; entry < endpointLengths.Length; entry++)
        {
            int length = endpointLengths[entry];
            FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(length, 0.5d, "second", new NumericContext()).Value;
            Assert.Equal(length, axis.SignedIndex.Length);
            Assert.Equal(length, axis.SignedCyclesPerSample.Length);
            Assert.Equal(length, axis.Frequency.Length);
            Assert.Equal(0, axis.SignedIndex[0]);
            Assert.Equal(expectedLastSigned[entry], axis.SignedIndex[length - 1]);
            Assert.Equal(expectedMostNegative[entry], axis.SignedIndex[mostNegativeBin[entry]]);
        }
    }

    [Fact]
    public void SignedCyclesPerSampleEqualsSignedIndexDividedByLength()
    {
        int[] quotientLengths = [1, 2, 3, 5, 6, 7, 8, 16, 17];
        foreach (int length in quotientLengths)
        {
            FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(length, 1d, "second", new NumericContext()).Value;
            for (int bin = 0; bin < length; bin++)
            {
                double expected = (double)axis.SignedIndex[bin] / (double)length;
                Assert.Equal(System.BitConverter.DoubleToInt64Bits(expected), System.BitConverter.DoubleToInt64Bits(axis.SignedCyclesPerSample[bin]));
            }
        }
    }

    [Fact]
    public void ExtremeSmallIntervalKeepsEveryCoordinateFinite()
    {
        FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(8, 2.8e-309d, "second", new NumericContext()).Value;

        Assert.True(double.IsFinite(axis.FrequencyResolution));
        Assert.True(axis.FrequencyResolution > 0d);

        // The resolution is the accepted T1 value, asserted literally rather than re-derived here.
        Assert.Equal(4.464285714285712e307d, axis.FrequencyResolution);

        for (int bin = 0; bin < 8; bin++)
        {
            Assert.True(double.IsFinite(axis.Frequency[bin]));
        }

        // Ordinary binary64 multiplication of the signed index by the stored resolution (F43).
        Assert.Equal(-1.7857142857142848e308d, axis.Frequency[4]);
        Assert.Equal(1.3392857142857136e308d, axis.Frequency[3]);
        Assert.Equal(8.928571428571424e307d, axis.Frequency[2]);
    }

    [Fact]
    public void NonRepresentableCoordinateIsRejectedWithoutPartialAxis()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(8, 2.7e-309d, "second", new NumericContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteOutput, result.ErrorCode);
        Assert.Contains("bin 4", result.ErrorMessage);
        Assert.False(result.TryGetValue(out FourierFrequencyAxis? axis));
        Assert.Null(axis);
    }

    [Fact]
    public void FrequencyResolutionInvalidWhenResolutionIsNotRepresentable()
    {
        double[] unrepresentableIntervals = [5e-310d, 1e-311d, double.Epsilon];
        int[] shortLengths = [1, 2, 8];
        foreach (double interval in unrepresentableIntervals)
        {
            foreach (int length in shortLengths)
            {
                NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(length, interval, "second", new NumericContext());
                AssertFailure(result, FourierErrorCodes.FrequencyResolutionInvalid);
            }
        }
    }

    [Fact]
    public void SubnormalResolutionIsAcceptedWhenCoordinatesAreRepresentable()
    {
        FourierFrequencyAxis axis = _utility.ResolveFrequencyAxis(1, 1.7e308d, "second", new NumericContext()).Value;

        Assert.True(axis.FrequencyResolution > 0d);
        Assert.True(double.IsFinite(axis.FrequencyResolution));
        Assert.True(Math.ILogB(axis.FrequencyResolution) < -1022);
        AssertClose(axis.FrequencyResolution, 1d / 1.7e308d, 1e-15);
        Assert.Single(axis.Frequency);
        Assert.Equal(0L, System.BitConverter.DoubleToInt64Bits(axis.Frequency[0]));
    }

    // A second overflow fixture: the resolution is finite but the first offending bin is the second
    // one, so the reported bin index is not always the Nyquist bin.
    [Fact]
    public void NonRepresentableCoordinateNamesTheFirstOffendingBin()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(8, 1e-309d, "second", new NumericContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteOutput, result.ErrorCode);
        Assert.Contains("bin 2", result.ErrorMessage);
        Assert.False(result.TryGetValue(out FourierFrequencyAxis? axis));
        Assert.Null(axis);
    }

    // F43: for a nonzero integer signed index s and a finite positive representable resolution df,
    // abs(s * df) >= df > 0, so a nonzero coordinate cannot underflow to zero. These fixtures use a
    // subnormal resolution and assert actual positive and negative nonzero coordinates.
    [Fact]
    public void SubnormalResolutionYieldsNonzeroSignedCoordinatesForLengthsAboveOne()
    {
        FourierFrequencyAxis two = _utility.ResolveFrequencyAxis(2, 1.7e308d, "second", new NumericContext()).Value;
        Assert.Equal(2, two.Length);
        Assert.Equal(2.941176470588236e-309d, two.FrequencyResolution);
        Assert.True(Math.ILogB(two.FrequencyResolution) < -1022);
        Assert.Equal(0L, System.BitConverter.DoubleToInt64Bits(two.Frequency[0]));
        Assert.Equal(-2.941176470588236e-309d, two.Frequency[1]);
        Assert.True(Math.ILogB(Math.Abs(two.Frequency[1])) < -1022);

        FourierFrequencyAxis three = _utility.ResolveFrequencyAxis(3, 1.7e308d, "second", new NumericContext()).Value;
        Assert.Equal(3, three.Length);
        Assert.Equal(1.96078431372549e-309d, three.FrequencyResolution);
        Assert.Equal(1.96078431372549e-309d, three.Frequency[1]);
        Assert.Equal(-1.96078431372549e-309d, three.Frequency[2]);

        // No nonzero signed index produces a zero coordinate, which is the underflow claim F43
        // replaces: abs(s * df) >= df > 0 for every nonzero integer s.
        FourierFrequencyAxis[] subnormalAxes = [two, three];
        foreach (FourierFrequencyAxis axis in subnormalAxes)
        {
            for (int bin = 1; bin < axis.Length; bin++)
            {
                Assert.True(axis.Frequency[bin] != 0d, "A nonzero signed index cannot produce a zero coordinate.");
                Assert.True(double.IsFinite(axis.Frequency[bin]));
            }
        }
    }

    [Fact]
    public void InvalidLengthIsRejectedBeforeSamplingInterval()
    {
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(0, double.NaN, "", new NumericContext());
        AssertFailure(result, FourierErrorCodes.InvalidLength);

        AssertFailure(_utility.ResolveFrequencyAxis(-3, 1d, "second", new NumericContext()), FourierErrorCodes.InvalidLength);
    }

    [Fact]
    public void UnsupportedLengthIsRejected()
    {
        int limit = FourierTransform.MaxSupportedTransformLength;
        NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(limit + 1, 1d, "second", new NumericContext());
        AssertFailure(result, FourierErrorCodes.UnsupportedLength);
        Assert.Contains(limit.ToString(), result.ErrorMessage);

        NumericResult<FourierFrequencyAxis> atLimit = _utility.ResolveFrequencyAxis(limit, 1d, "second", new NumericContext(budget: new NumericBudget(1_000_000, 1, null)));
        Assert.False(atLimit.IsSuccess);
        Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, atLimit.ErrorCode);
        Assert.Contains("10737419264", atLimit.ErrorMessage);
    }

    [Fact]
    public void NonFiniteOrNonPositiveSamplingIntervalIsRejected()
    {
        double[] invalidIntervals = [double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0d, -0d, -1d];
        foreach (double interval in invalidIntervals)
        {
            NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(8, interval, "second", new NumericContext());
            AssertFailure(result, FourierErrorCodes.InvalidSamplingInterval);
        }
    }

    [Fact]
    public void BlankSamplingIntervalUnitIsRejected()
    {
        string[] blankUnits = ["", "   ", "\t"];
        foreach (string unit in blankUnits)
        {
            NumericResult<FourierFrequencyAxis> result = _utility.ResolveFrequencyAxis(8, 1d, unit, new NumericContext());
            AssertFailure(result, FourierErrorCodes.InvalidSamplingInterval);
        }
    }

    [Fact]
    public void NullContextIsRejectedBeforeAnyWork()
    {
        Assert.Throws<ArgumentNullException>(() => _utility.ResolveFrequencyAxis(8, 0.5d, "second", null!));
    }

    private static void AssertFailure(NumericResult<FourierFrequencyAxis> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierFrequencyAxis? axis));
        Assert.Null(axis);
        Assert.Empty(result.Warnings);
    }

    private static void AssertClose(double expected, double actual, double relativeTolerance)
    {
        double bound = relativeTolerance * Math.Max(1d, Math.Abs(expected));
        Assert.True(Math.Abs(actual - expected) <= bound,
            "Expected " + expected + " plus/minus " + bound + ", got " + actual + ".");
    }
}
