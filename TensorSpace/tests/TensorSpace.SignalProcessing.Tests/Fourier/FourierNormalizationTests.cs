using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierNormalizationTests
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

    // The specified binary64 computation for each mode (T6-FOURIER-CONTRACTS.md section 6).
    private static double SpecifiedScaleFactor(FourierNormalization normalization, FourierDirection direction, int length)
    {
        double inverseLength = 1d / (double)length;
        double orthonormal = 1d / Math.Sqrt((double)length);
        if (normalization == FourierNormalization.None)
        {
            return 1d;
        }

        if (normalization == FourierNormalization.Backward)
        {
            return direction == FourierDirection.Forward ? 1d : inverseLength;
        }

        if (normalization == FourierNormalization.Forward)
        {
            return direction == FourierDirection.Forward ? inverseLength : 1d;
        }

        return orthonormal;
    }

    [Fact]
    public void ScaleFactorMatchesTheSpecifiedBinary64ComputationForEveryModeAndLength()
    {
        int[] lengths = [1, 2, 3, 4, 6, 8, 9, 10, 16, 31, 32, 63, 64, 128, 256, 512, 1000, 1024];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 5);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult forward = Forward(input, normalization);
                FourierTransformResult inverse = Inverse(input, normalization);
                Assert.Equal(SpecifiedScaleFactor(normalization, FourierDirection.Forward, length), forward.ScaleFactor);
                Assert.Equal(SpecifiedScaleFactor(normalization, FourierDirection.Inverse, length), inverse.ScaleFactor);
            }
        }
    }

    [Fact]
    public void LengthOneIsTheExactIdentityForEveryNormalization()
    {
        foreach (FourierNormalization normalization in EnumValues())
        {
            Complex[] input = [new Complex(2.5d, -1.25d)];
            FourierTransformResult forward = Forward(input, normalization);
            FourierTransformResult inverse = Inverse(input, normalization);
            Assert.Equal(1d, forward.ScaleFactor);
            Assert.Equal(1d, inverse.ScaleFactor);
            Assert.Equal(input[0].Real, forward.Coefficient[0].Real);
            Assert.Equal(input[0].Imaginary, forward.Coefficient[0].Imaginary);
            Assert.Equal(input[0].Real, inverse.Coefficient[0].Real);
            Assert.Equal(input[0].Imaginary, inverse.Coefficient[0].Imaginary);
        }
    }

    [Fact]
    public void PowerOfTwoExponentsWithOddAndEvenExponentsUseTheSameDyadicRules()
    {
        foreach (int exponent in new int[] {   1, 2, 3, 4, 5, 6, 7, 8, 9, 10  })
        {
            int length = 1 << exponent;
            Complex[] input = FourierReference.Deterministic(length, exponent);
            FourierTransformResult forward = Forward(input, FourierNormalization.Forward);
            Assert.Equal(SpecifiedScaleFactor(FourierNormalization.Forward, FourierDirection.Forward, length), forward.ScaleFactor);
            Assert.Equal(1d, forward.ScaleFactor * (double)length);
            FourierTransformResult inverse = Inverse(input, FourierNormalization.Backward);
            Assert.Equal(SpecifiedScaleFactor(FourierNormalization.Backward, FourierDirection.Inverse, length), inverse.ScaleFactor);
            FourierTransformResult orthonormal = Forward(input, FourierNormalization.Orthonormal);
            double scale = orthonormal.ScaleFactor;
            Assert.True(double.Abs(scale * scale * (double)length - 1d) <= 4d * FourierReference.UnitEpsilon);
        }
    }

    [Fact]
    public void NonPowerOfTwoLengthsRecordTheirOwnApproximateFactors()
    {
        foreach (int length in new int[] {   3, 5, 6, 7, 10, 12, 1000, 1023  })
        {
            Complex[] input = FourierReference.Deterministic(length, length + 17);
            FourierTransformResult forward = Forward(input, FourierNormalization.Forward);
            Assert.Equal(1d / (double)length, forward.ScaleFactor);
            Assert.True(forward.ScaleFactor * (double)length != 0d);
            Assert.True(double.Abs(forward.ScaleFactor * (double)length - 1d) <= 4d * FourierReference.UnitEpsilon);
        }
    }

    [Fact]
    public void NormalizationIsExactlyTheDeclaredScalingOfTheUnnormalizedTransform()
    {
        foreach (int length in new int[] {   4, 6, 7, 8, 9, 12  })
        {
            Complex[] input = FourierReference.Deterministic(length, length + 23);
            FourierTransformResult unnormalized = Forward(input, FourierNormalization.None);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult normalized = Forward(input, normalization);
                double factor = normalized.ScaleFactor;
                double magnitude = FourierReference.MaxComponentMagnitude(input);
                double bound = FourierReference.AbsoluteErrorBound(length, normalized.InternalTransformLength, 1d, magnitude) * factor;
                for (int bin = 0; bin < length; bin++)
                {
                    double expectedReal = unnormalized.Coefficient[bin].Real * factor;
                    double expectedImaginary = unnormalized.Coefficient[bin].Imaginary * factor;
                    Assert.True(double.Abs(normalized.Coefficient[bin].Real - expectedReal) <= bound);
                    Assert.True(double.Abs(normalized.Coefficient[bin].Imaginary - expectedImaginary) <= bound);
                }
            }
        }
    }

    [Fact]
    public void ForwardAndInverseScalesAreIndependentOfBackendPath()
    {
        foreach (int length in new int[] {   1023, 1024, 1025  })
        {
            Complex[] input = FourierReference.Deterministic(length, length);
            FourierTransformResult forward = Forward(input, FourierNormalization.Backward);
            Assert.Equal(SpecifiedScaleFactor(FourierNormalization.Backward, FourierDirection.Forward, length), forward.ScaleFactor);
            FourierTransformResult inverse = Inverse(input, FourierNormalization.Backward);
            Assert.Equal(SpecifiedScaleFactor(FourierNormalization.Backward, FourierDirection.Inverse, length), inverse.ScaleFactor);
            FourierBackendPath expectedPath = (length & (length - 1)) == 0 ? FourierBackendPath.Radix2 : FourierBackendPath.Bluestein;
            Assert.Equal(expectedPath, forward.BackendPath);
            Assert.Equal(expectedPath, inverse.BackendPath);
        }
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }
}
