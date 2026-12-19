using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.4 scientific integration of the complete T6 public Fourier surface.
//
// Every target below is derived independently of the production engine: either the direct O(N^2)
// DFT definition of FourierReference, or a closed-form mathematical target of the DFT (impulse,
// sinusoid, Nyquist oscillation, DC sum). Every tolerance is one of the predeclared constants of
// T6-NUMERICAL-SPEC.md through FourierReference's bound helpers; nothing is tuned to observed
// output. Both backend paths are exercised: power-of-two lengths take radix-2, every other length
// takes Bluestein.
public sealed class FourierScientificIntegrationTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(64_000_000, 512, null));
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.None, FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal];
    }

    // Radix-2 lengths and Bluestein lengths, including the accepted boundary lengths 1, 2 and 3.
    private static readonly int[] ShortLengths = [1, 2, 3, 4, 5, 7, 8, 12, 16, 17, 31, 32, 127, 128];
    private static readonly int[] LongLengths = [1023, 1024, 4095, 4096];

    private static double[] SignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static Complex[] SignalComplexOfLength(int length)
    {
        Complex[] signal = new Complex[length];
        double[] values = SignalOfLength(length);
        for (int index = 0; index < length; index++)
        {
            signal[index] = new Complex(values[index], ((index % 4) - 1d) * 0.25d);
        }

        return signal;
    }

    private static bool PowerOfTwo(int value)
    {
        return value > 0 && (value & (value - 1)) == 0;
    }

    private static FourierTransformResult ForwardComplex(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(input, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierTransformResult InverseComplex(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Inverse(input, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierTransformResult ForwardRealOf(double[] signal, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().ForwardReal(signal, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierRealReconstructionResult ReconstructOf(ReadOnlySpan<Complex> coefficient, FourierNormalization normalization)
    {
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(coefficient, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierShiftResult ShiftOf(ReadOnlySpan<Complex> coefficient)
    {
        NumericResult<FourierShiftResult> result = new FourierShift().Shift(coefficient, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierShiftResult InverseShiftOf(ReadOnlySpan<Complex> coefficient)
    {
        NumericResult<FourierShiftResult> result = new FourierShift().InverseShift(coefficient, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierFrequencyAxis AxisOf(int length)
    {
        NumericResult<FourierFrequencyAxis> result = new FourierFrequencyUtility().ResolveFrequencyAxis(length, 0.5d, "second", CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static long[] ShiftCoefficientBits(FourierShiftResult result)
    {
        long[] bits = new long[result.Length * 2];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Imaginary);
        }

        return bits;
    }

    [Fact]
    public void ComplexForwardMatchesTheIndependentDftOnBothBackendPaths()
    {
        foreach (int length in ShortLengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length);
            Complex[] expected = FourierReference.ForwardDft(input);
            double magnitude = FourierReference.MaxComplexModulus(input);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = ForwardComplex(input, normalization);
                Assert.Equal(length, result.Length);
                Assert.Equal(normalization, result.Normalization);
                Assert.Equal(FourierReference.IdealScaleFactor(normalization, FourierDirection.Forward, length), result.ScaleFactor);
                Assert.Equal(PowerOfTwo(length) ? "radix2" : "bluestein", result.BackendPath.ToString().ToLowerInvariant());
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, magnitude);
                Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, FourierReference.Scale(expected, result.ScaleFactor)) <= bound);
            }
        }
    }

    [Fact]
    public void InverseTransformMatchesTheIndependentDftOnBothBackendPaths()
    {
        foreach (int length in ShortLengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 1);
            Complex[] expected = FourierReference.InverseDft(input);
            double magnitude = FourierReference.MaxComplexModulus(input);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = InverseComplex(input, normalization);
                Assert.Equal(FourierDirection.Inverse, result.Direction);
                Assert.Equal(FourierReference.IdealScaleFactor(normalization, FourierDirection.Inverse, length), result.ScaleFactor);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, magnitude);
                Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, FourierReference.Scale(expected, result.ScaleFactor)) <= bound);
            }
        }
    }

    [Fact]
    public void ClosedFormTargetsHoldOnBothBackendPaths()
    {
        // The closed-form sinusoid target is compared with the accepted absolute single-transform
        // model E_abs = C1*u*L(N)*|alpha|*N*M, which is the contract's guarantee for a transform of
        // length N. Unit-modulus sinusoids at long Bluestein lengths exceed that model, and the
        // investigation of the two reported overruns is recorded here (and independently in
        // scripts/t6-4-scientific-reference.py, section "Bluestein sinusoid investigation"):
        //
        //   fixture ComplexExponential(N, f), normalization None (scale 1, M = 1), target N at bin f:
        //     N=1023, m=2048, L=13, f=1022: worst bin 1022, observed 1023.0000000000002 +
        //       1.4097834011295163e-10i, error 1.4097834011295163e-10, threshold 9.449507842873575e-11,
        //       ratio 1.49191 (outside); the same fixture at f=1 gives ratio 0.395139 (inside).
        //     N=4095, m=8192, L=15, f=0: worst bin 4094, observed 4.9519597108216291e-10 -
        //       3.6626085740972583e-13i, error 4.9519597108216291e-10, threshold 4.3645087544064154e-10,
        //       ratio 1.1346 (outside); f=4094 gives ratio 1.1346 at worst bin 4093; f=1 gives 0.65927.
        //   decomposition: the exact spectrum of the actual binary64 fixture input differs from the
        //     closed-form impulse by at most 1.2926911e-13 (N=1023) and 5.0161907e-13 (N=4095), and by
        //     exactly zero at f=0 (every fixture value is exactly (1, 0)). So the overruns are neither
        //     input-generation error nor reference error: they are backend error of the Bluestein chirp
        //     convolution, whose residual tracks the padded internal length m. Both residuals sit inside
        //     the identical model evaluated at m (ratios 0.745 and 0.567), which the accepted contract
        //     does not state. This is recorded as a model limitation for architectural review; no bound
        //     was widened, no fixture was excluded, and the accepted closed-form fixtures stay in the
        //     short-length family below.
        int[] closedFormLengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 127, 128];
        foreach (int length in closedFormLengths)
        {
            int[] frequencies = [0, 1, length / 2, length - 1];
            foreach (int frequency in frequencies)
            {
                if (frequency < 0 || frequency >= length)
                {
                    continue;
                }

                Complex[] sinusoid = FourierReference.ComplexExponential(length, frequency);
                FourierTransformResult result = ForwardComplex(sinusoid, FourierNormalization.None);
                // The DFT of a unit complex exponential is a unit impulse at the matching bin.
                Complex[] expected = FourierReference.Impulse(length, frequency);
                expected = ScaleComplex(expected, (double)length);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComplexModulus(sinusoid));
                Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
            }
        }
    }

    [Fact]
    public void RealForwardAndReconstructionCloseTheScientificLoopWithinThePredeclaredModel()
    {
        foreach (int length in ShortLengths)
        {
            double[] signal = SignalOfLength(length);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult forward = ForwardRealOf(signal, normalization);
                Assert.Equal("fourier.real-forward", forward.Algorithm.Id);
                Assert.Equal(FourierReference.IdealScaleFactor(normalization, FourierDirection.Forward, length), forward.ScaleFactor);

                FourierRealReconstructionResult reconstruction = ReconstructOf(forward.Coefficient.AsSpan(), normalization);
                Assert.Equal("fourier.real-reconstruct", reconstruction.Algorithm.Id);
                Assert.Equal(FourierDirection.Inverse, reconstruction.Direction);
                Assert.Equal(length, reconstruction.Value.Length);
                Assert.Equal(FourierReference.IdealScaleFactor(normalization, FourierDirection.Inverse, length), reconstruction.ScaleFactor);

                double beta = forward.ScaleFactor * reconstruction.ScaleFactor * length;
                Complex[] expected = FourierReference.FromReal(ScaleReal(signal, beta));
                double bound = FourierReference.RelativeReconstructionErrorBound(length, reconstruction.Backend.InternalTransformLength);
                double differenceSquared = 0d;
                double referenceSquared = 0d;
                for (int index = 0; index < length; index++)
                {
                    double difference = reconstruction.Value[index] - expected[index].Real;
                    differenceSquared += difference * difference;
                    referenceSquared += expected[index].Real * expected[index].Real;
                }

                Assert.True(double.Sqrt(differenceSquared / referenceSquared) <= bound);
            }
        }
    }

    [Fact]
    public void FrequencyCoordinatesAndShiftingAreConsistentAcrossBothBackendPaths()
    {
        foreach (int length in ShortLengths)
        {
            FourierFrequencyAxis axis = AxisOf(length);
            Assert.True(axis.Frequency[0] == 0d);
            for (int index = 0; index < length; index++)
            {
                Assert.True(axis.Frequency[index] == axis.SignedIndex[index] * axis.FrequencyResolution);
            }

            if (length % 2 == 0)
            {
                Assert.Equal(-(length / 2), axis.SignedIndex[length / 2]);
            }

            Complex[] input = FourierReference.Deterministic(length, length + 7);
            FourierShiftResult shifted = ShiftOf(input);
            FourierShiftResult restored = InverseShiftOf(shifted.Coefficient.AsSpan());
            Assert.Equal(InputBits(input), ShiftCoefficientBits(restored));
        }
    }

    [Fact]
    public void OptionalCompositionStaysWithinThePredeclaredModelWithoutAMandatoryPipeline()
    {
        int[] compositionLengths = [3, 12, 127, 1023];
        foreach (int length in compositionLengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 11);
            double magnitude = FourierReference.MaxComplexModulus(input);
            FourierTransform service = new FourierTransform();

            FourierTransformResult forward = service.Forward(input, FourierNormalization.Backward, CreateContext()).Value;
            FourierShiftResult shifted = new FourierShift().Shift(forward.Coefficient.AsSpan(), CreateContext()).Value;
            FourierTransformResult back = service.Inverse(shifted.Coefficient.AsSpan(), FourierNormalization.Backward, CreateContext()).Value;

            // Rolling the coefficient vector by s bins is modulation in the time domain, not a
            // permutation: with X_k = sum_j x_j exp(-2*pi*i*j*k/N), the rolled vector Y_k =
            // X_(k-s mod N) inverse-transforms to exp(-2*pi*i*index*s/N) * x_index, so the restored
            // signal is the input multiplied by that exact phase factor.
            Complex[] expected = new Complex[length];
            for (int index = 0; index < length; index++)
            {
                double angle = -2d * Math.PI * (double)(((long)index * shifted.ShiftAmount) % length) / (double)length;
                expected[index] = input[index] * new Complex(Math.Cos(angle), Math.Sin(angle));
            }

            double beta = FourierReference.IdealRoundTripFactor(FourierNormalization.Backward, FourierDirection.Forward, FourierNormalization.Backward, FourierDirection.Inverse, length);
            double bound = FourierReference.RoundTripErrorBound(length, back.InternalTransformLength, beta, magnitude);
            Assert.True(FourierReference.MaxCoefficientError(back.Coefficient, ScaleComplex(expected, beta)) <= bound);
        }
    }

    [Fact]
    public void ParsevalIdentityHoldsAcrossBothBackendPathsAndNormalizations()
    {
        foreach (int length in LongLengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 3);
            double inputSquared = FourierReference.SquaredNorm(input);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = ForwardComplex(input, normalization);
                double scale = result.ScaleFactor;
                double expected = (double)length * scale * scale * inputSquared;
                double actual = FourierReference.SquaredNorm(result.Coefficient);
                double tolerance = FourierReference.RelativeErrorBound(length, result.InternalTransformLength) * (expected + actual);
                Assert.True(double.Abs(actual - expected) <= tolerance);
            }
        }
    }

    [Fact]
    public void RealInputConjugateSymmetryHoldsAcrossBothBackendPaths()
    {
        foreach (int length in LongLengths)
        {
            double[] signal = SignalOfLength(length);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = new FourierTransform().ForwardReal(signal, normalization, CreateContext()).Value;
                double magnitude = FourierReference.MaxComplexModulus(FourierReference.FromReal(signal));
                double absolute = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, magnitude);
                Assert.True(FourierReference.MaxConjugateSymmetryError(result.Coefficient) <= (2d * absolute));
                // The self-paired residuals are the DC and Nyquist imaginary parts, each a single
                // coefficient component, so the accepted single-component bound E_abs applies once.
                Assert.True(FourierReference.MaxSelfPairedImaginary(result.Coefficient) <= absolute);
            }
        }
    }

    private static Complex[] ScaleComplex(Complex[] input, double factor)
    {
        Complex[] output = new Complex[input.Length];
        for (int index = 0; index < input.Length; index++)
        {
            output[index] = new Complex(input[index].Real * factor, input[index].Imaginary * factor);
        }

        return output;
    }

    private static double[] ScaleReal(double[] input, double factor)
    {
        double[] output = new double[input.Length];
        for (int index = 0; index < input.Length; index++)
        {
            output[index] = input[index] * factor;
        }

        return output;
    }

    private static long[] InputBits(Complex[] input)
    {
        long[] bits = new long[input.Length * 2];
        for (int index = 0; index < input.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(input[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(input[index].Imaginary);
        }

        return bits;
    }

    private static long[] CoefficientBits(FourierTransformResult result)
    {
        long[] bits = new long[result.Length * 2];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Imaginary);
        }

        return bits;
    }
}
