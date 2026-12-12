using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierReferenceTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static FourierTransformResult Forward(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(input, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierTransformResult Inverse(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Inverse(input, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [Fact]
    public void ForwardMatchesIndependentReferenceAcrossRadixTwoBluesteinAndMixedLengths()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 16, 17, 31, 32, 33, 64, 100, 127, 128, 129, 255, 256, 1000];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length * 31 + 7);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }
    }

    [Fact]
    public void InverseMatchesIndependentReferenceAcrossRadixTwoBluesteinAndMixedLengths()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 16, 17, 31, 32, 33, 64, 100, 127, 128, 129, 255, 256, 1000];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length * 17 + 3);
            FourierTransformResult result = Inverse(input, FourierNormalization.None);
            Complex[] expected = FourierReference.InverseDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }
    }

    [Fact]
    public void ZeroSignalProducesZeroCoefficientsForEveryNormalization()
    {
        foreach (FourierNormalization normalization in EnumValues())
        {
            foreach (int length in new int[] {   1, 4, 6, 7, 16  })
            {
                Complex[] input = new Complex[length];
                FourierTransformResult result = Forward(input, normalization);
                foreach (Complex coefficient in result.Coefficient)
                {
                    Assert.Equal(0d, coefficient.Real);
                    Assert.Equal(0d, coefficient.Imaginary);
                }
            }
        }
    }

    [Fact]
    public void ConstantSignalPopulatesOnlyTheDcBin()
    {
        foreach (int length in new int[] {   4, 6, 8, 9  })
        {
            Complex[] input = FourierReference.Constant(length, 3d);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            Assert.Equal((double)length * 3d, expected[0].Real);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
            for (int bin = 1; bin < length; bin++)
            {
                Assert.True(double.Abs(result.Coefficient[bin].Real) <= bound);
                Assert.True(double.Abs(result.Coefficient[bin].Imaginary) <= bound);
            }
        }
    }

    [Fact]
    public void ImpulseAndShiftedImpulseProduceUniformMagnitudeCoefficients()
    {
        foreach (int length in new int[] {   4, 5, 6, 8, 9  })
        {
            foreach (int position in new int[] {   0, 1, length / 2, length - 1  })
            {
                Complex[] input = FourierReference.Impulse(length, position);
                FourierTransformResult result = Forward(input, FourierNormalization.None);
                for (int bin = 0; bin < length; bin++)
                {
                    double magnitude = Complex.Abs(result.Coefficient[bin]);
                    Assert.True(double.Abs(magnitude - 1d) <= 1e-12);
                }

                Complex[] expected = FourierReference.ForwardDft(input);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
                Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
            }
        }
    }

    [Fact]
    public void ShiftedImpulseMatchesTheCircularShiftPhaseRelationship()
    {
        foreach (int length in new int[] {   6, 8, 9  })
        {
            Complex[] impulseAtZero = FourierReference.Impulse(length, 0);
            FourierTransformResult unshifted = Forward(impulseAtZero, FourierNormalization.None);
            Complex[] shifted = FourierReference.Impulse(length, 2);
            FourierTransformResult shiftedResult = Forward(shifted, FourierNormalization.None);
            for (int bin = 0; bin < length; bin++)
            {
                double angle = -2d * Math.PI * (double)(((long)bin * 2) % length) / (double)length;
                Complex rotation = new Complex(Math.Cos(angle), Math.Sin(angle));
                Complex expected = new Complex(unshifted.Coefficient[bin].Real * rotation.Real - unshifted.Coefficient[bin].Imaginary * rotation.Imaginary,
                    unshifted.Coefficient[bin].Real * rotation.Imaginary + unshifted.Coefficient[bin].Imaginary * rotation.Real);
                double error = double.Abs(shiftedResult.Coefficient[bin].Real - expected.Real)
                    + double.Abs(shiftedResult.Coefficient[bin].Imaginary - expected.Imaginary);
                Assert.True(error <= 1e-12);
            }
        }
    }

    [Fact]
    public void ComplexExponentialConcentratesInItsOwnBin()
    {
        foreach (int length in new int[] {   4, 6, 8, 9  })
        {
            foreach (int frequency in new int[] {   1, 2, length / 2, length - 1  })
            {
                Complex[] input = FourierReference.ComplexExponential(length, frequency);
                FourierTransformResult result = Forward(input, FourierNormalization.None);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
                for (int bin = 0; bin < length; bin++)
                {
                    double expectedReal = bin == frequency ? length : 0d;
                    Assert.True(double.Abs(result.Coefficient[bin].Real - expectedReal) <= bound);
                    Assert.True(double.Abs(result.Coefficient[bin].Imaginary) <= bound);
                }
            }
        }
    }

    [Fact]
    public void RealSinusoidSplitsIntoAConjugatePair()
    {
        foreach (int length in new int[] {   6, 8, 9  })
        {
            foreach (int frequency in new int[] {   1, 2  })
            {
                Complex[] input = FourierReference.RealSinusoid(length, frequency);
                FourierTransformResult result = Forward(input, FourierNormalization.None);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
                for (int bin = 0; bin < length; bin++)
                {
                    double expectedReal = bin == frequency || bin == length - frequency ? length / 2d : 0d;
                    Assert.True(double.Abs(result.Coefficient[bin].Real - expectedReal) <= bound);
                    Assert.True(double.Abs(result.Coefficient[bin].Imaginary) <= bound);
                }
            }
        }
    }

    [Fact]
    public void NyquistOscillationPopulatesTheNyquistBinForEvenLengths()
    {
        foreach (int length in new int[] {   4, 6, 8, 16  })
        {
            Complex[] input = FourierReference.NyquistOscillation(length);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(double.Abs(result.Coefficient[length / 2].Real - length) <= bound);
            for (int bin = 0; bin < length; bin++)
            {
                if (bin == length / 2)
                {
                    continue;
                }

                Assert.True(double.Abs(result.Coefficient[bin].Real) <= bound);
                Assert.True(double.Abs(result.Coefficient[bin].Imaginary) <= bound);
            }
        }
    }

    [Fact]
    public void MultipleFrequencyComponentsMatchTheIndependentReference()
    {
        foreach (int length in new int[] {   8, 12, 16, 27  })
        {
            int[] frequency = [1, 3, length - 3];
            double[] weight = [1d, -0.5d, 0.25d];
            Complex[] input = FourierReference.MultipleComponents(length, frequency, weight);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }
    }

    [Fact]
    public void CancellationSensitiveInputStaysInsideTheNumericalModel()
    {
        foreach (int length in new int[] {   8, 16, 32  })
        {
            Complex[] input = new Complex[length];
            for (int index = 0; index < length; index++)
            {
                double magnitude = index % 2 == 0 ? 1e12 : -1e12;
                input[index] = new Complex(magnitude + 1d, magnitude - 1d);
            }

            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }
    }

    [Fact]
    public void PrimeAndCompositeLengthsMatchTheIndependentReference()
    {
        int[] primes = [3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89, 97];
        int[] composites = [6, 9, 10, 12, 14, 15, 21, 25, 27, 30, 33, 35, 45, 49, 63, 75, 99, 100];
        foreach (int length in primes)
        {
            Complex[] input = FourierReference.Deterministic(length, length);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }

        foreach (int length in composites)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 1000);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, expected) <= bound);
        }
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }
}
