using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierRoundTripTests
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

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }

    [Fact]
    public void LengthOneRoundTripIsTheExactIdentityForEveryNormalizationPair()
    {
        foreach (FourierNormalization forwardMode in EnumValues())
        {
            foreach (FourierNormalization inverseMode in EnumValues())
            {
                Complex[] input = [new Complex(-7.25d, 4.5d)];
                FourierTransformResult forward = Forward(input, forwardMode);
                FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), inverseMode);
                Assert.Equal(input[0].Real, roundTrip.Coefficient[0].Real);
                Assert.Equal(input[0].Imaginary, roundTrip.Coefficient[0].Imaginary);

                FourierTransformResult inverseFirst = Inverse(input, inverseMode);
                FourierTransformResult inverseRoundTrip = Forward(inverseFirst.Coefficient.ToArray(), forwardMode);
                Assert.Equal(input[0].Real, inverseRoundTrip.Coefficient[0].Real);
                Assert.Equal(input[0].Imaginary, inverseRoundTrip.Coefficient[0].Imaginary);
            }
        }
    }

    [Fact]
    public void ForwardThenInverseRoundTripStaysInsideThePredeclaredModel()
    {
        int[] lengths = [2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 41);
            foreach (FourierNormalization forwardMode in EnumValues())
            {
                foreach (FourierNormalization inverseMode in EnumValues())
                {
                    FourierTransformResult forward = Forward(input, forwardMode);
                    FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), inverseMode);
                    double beta = forward.ScaleFactor * roundTrip.ScaleFactor * (double)length;
                    double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComponentMagnitude(input));
                    Complex[] expected = FourierReference.Scale(input, beta);
                    Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);
                }
            }
        }
    }

    [Fact]
    public void InverseThenForwardRoundTripStaysInsideThePredeclaredModel()
    {
        int[] lengths = [2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 89);
            foreach (FourierNormalization inverseMode in EnumValues())
            {
                foreach (FourierNormalization forwardMode in EnumValues())
                {
                    FourierTransformResult inverse = Inverse(input, inverseMode);
                    FourierTransformResult roundTrip = Forward(inverse.Coefficient.ToArray(), forwardMode);
                    double beta = inverse.ScaleFactor * roundTrip.ScaleFactor * (double)length;
                    double bound = FourierReference.RoundTripErrorBound(length, inverse.InternalTransformLength, beta, FourierReference.MaxComponentMagnitude(input));
                    Complex[] expected = FourierReference.Scale(input, beta);
                    Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);
                }
            }
        }
    }

    [Fact]
    public void RoundTripRatioAgainstTheIndependentReferenceStaysInsideTheRelativeModel()
    {
        int[] lengths = [2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 53);
            FourierTransformResult forward = Forward(input, FourierNormalization.Orthonormal);
            FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), FourierNormalization.Orthonormal);
            double relativeBound = FourierReference.RelativeErrorBound(length, forward.InternalTransformLength);
            double inputNorm = double.Sqrt(FourierReference.SquaredNorm(input));
            double roundTripNorm = double.Sqrt(FourierReference.SquaredNorm(roundTrip.Coefficient));
            Assert.True(double.Abs(roundTripNorm - inputNorm) <= relativeBound * inputNorm);
        }
    }

    [Fact]
    public void RoundTripIsNotRequiredToBeExactBeyondLengthOne()
    {
        int[] lengths = [2, 4, 8, 16, 32, 64, 128, 256, 512, 1024];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 97);
            FourierTransformResult forward = Forward(input, FourierNormalization.None);
            FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), FourierNormalization.Backward);
            double beta = forward.ScaleFactor * roundTrip.ScaleFactor * (double)length;
            double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComponentMagnitude(input));
            Complex[] expected = FourierReference.Scale(input, beta);
            double error = FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected);
            Assert.True(error <= bound);
        }
    }

    [Fact]
    public void RoundTripAcrossBluesteinLengthsStaysInsideThePredeclaredModel()
    {
        int[] lengths = [1023, 1025, 1000, 46341];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 7);
            FourierTransformResult forward = Forward(input, FourierNormalization.Orthonormal);
            FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), FourierNormalization.Orthonormal);
            double beta = forward.ScaleFactor * roundTrip.ScaleFactor * (double)length;
            double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComponentMagnitude(input));
            Complex[] expected = FourierReference.Scale(input, beta);
            Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);
        }
    }
}
