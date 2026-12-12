using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierSymmetryTests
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

    [Fact]
    public void RealInputProducesConjugateSymmetricCoefficients()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.RealSinusoid(length, 1);
            for (int index = 0; index < length; index++)
            {
                Assert.Equal(0d, input[index].Imaginary);
            }

            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = Forward(input, normalization);
                double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
                int pairChecks = 0;
                for (int bin = 1; bin <= (length - 1) / 2; bin++)
                {
                    Complex left = result.Coefficient[bin];
                    Complex mirror = result.Coefficient[length - bin];
                    Assert.True(double.Abs(left.Real - mirror.Real) <= bound);
                    Assert.True(double.Abs(left.Imaginary + mirror.Imaginary) <= bound);
                    pairChecks++;
                }

                Assert.Equal((length - 1) / 2, pairChecks);
                Assert.True(double.Abs(result.Coefficient[0].Imaginary) <= bound);
                if (length % 2 == 0)
                {
                    Assert.True(double.Abs(result.Coefficient[length / 2].Imaginary) <= bound);
                }
            }
        }
    }

    [Fact]
    public void SelfPairedBinCountIsFloorHalfNPlusOne()
    {
        foreach (int length in new int[] {   1, 2, 3, 4, 5, 6, 7, 8, 9, 16, 17  })
        {
            int ordinaryPairs = (length - 1) / 2;
            int selfPaired = length % 2 == 0 ? 2 : 1;
            Assert.Equal(length / 2 + 1, ordinaryPairs + selfPaired);
        }
    }

    [Fact]
    public void ComplexInputDoesNotClaimConjugateSymmetry()
    {
        foreach (int length in new int[] {   4, 6, 8, 9  })
        {
            Complex[] input = FourierReference.Deterministic(length, length + 37);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            double bound = FourierReference.AbsoluteErrorBound(length, result.InternalTransformLength, result.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            bool asymmetric = false;
            for (int bin = 1; bin <= (length - 1) / 2; bin++)
            {
                Complex left = result.Coefficient[bin];
                Complex mirror = result.Coefficient[length - bin];
                if (double.Abs(left.Real - mirror.Real) > bound || double.Abs(left.Imaginary + mirror.Imaginary) > bound)
                {
                    asymmetric = true;
                }
            }

            Assert.True(asymmetric);
        }
    }

    [Fact]
    public void ConjugatingTheInputMirrorsTheCoefficientOrdering()
    {
        foreach (int length in new int[] {   4, 5, 6, 8, 9  })
        {
            Complex[] input = FourierReference.Deterministic(length, length + 11);
            Complex[] conjugated = new Complex[length];
            for (int index = 0; index < length; index++)
            {
                conjugated[index] = new Complex(input[index].Real, -input[index].Imaginary);
            }

            FourierTransformResult original = Forward(input, FourierNormalization.None);
            FourierTransformResult conjugate = Forward(conjugated, FourierNormalization.None);
            double bound = FourierReference.AbsoluteErrorBound(length, original.InternalTransformLength, original.ScaleFactor, FourierReference.MaxComponentMagnitude(input));
            for (int bin = 0; bin < length; bin++)
            {
                int mirror = (length - bin) % length;
                Complex expected = new Complex(conjugate.Coefficient[mirror].Real, -conjugate.Coefficient[mirror].Imaginary);
                Assert.True(double.Abs(original.Coefficient[bin].Real - expected.Real) <= bound);
                Assert.True(double.Abs(original.Coefficient[bin].Imaginary - expected.Imaginary) <= bound);
            }
        }
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }
}
