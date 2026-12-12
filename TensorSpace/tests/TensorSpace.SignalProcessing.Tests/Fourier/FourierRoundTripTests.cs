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
                    double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComplexModulus(input));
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
                    double bound = FourierReference.RoundTripErrorBound(length, inverse.InternalTransformLength, beta, FourierReference.MaxComplexModulus(input));
                    Complex[] expected = FourierReference.Scale(input, beta);
                    Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);
                }
            }
        }
    }

    // This fact compares the input norm with the reconstructed norm, so it is a norm-preservation
    // (Parseval-style) check, not an independent reconstruction-error check (F35).
    [Fact]
    public void RoundTripPreservesTheInputNormWithinTheRelativeModel()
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
            double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComplexModulus(input));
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
            double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComplexModulus(input));
            Complex[] expected = FourierReference.Scale(input, beta);
            Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);
        }
    }

    // F35: the expected coefficient target is derived from the requested normalization modes alone
    // (Backward/Forward/Orthonormal pairs give beta = 1, None pairs give beta = N, mixed pairs are
    // derived from the modes), never from production ScaleFactor metadata.
    [Fact]
    public void IndependentMathematicalRoundTripTargetStaysInsideThePredeclaredModel()
    {
        int[] lengths = [2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 61);
            foreach (FourierNormalization firstMode in EnumValues())
            {
                foreach (FourierNormalization secondMode in EnumValues())
                {
                    FourierTransformResult forward = Forward(input, firstMode);
                    FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), secondMode);
                    double beta = FourierReference.IdealRoundTripFactor(firstMode, FourierDirection.Forward, secondMode, FourierDirection.Inverse, length);
                    Complex[] expected = FourierReference.Scale(input, beta);
                    double bound = FourierReference.RoundTripErrorBound(length, forward.InternalTransformLength, beta, FourierReference.MaxComplexModulus(input));
                    Assert.True(FourierReference.MaxCoefficientError(roundTrip.Coefficient, expected) <= bound);

                    FourierTransformResult inverseFirst = Inverse(input, firstMode);
                    FourierTransformResult inverseRoundTrip = Forward(inverseFirst.Coefficient.ToArray(), secondMode);
                    double inverseBeta = FourierReference.IdealRoundTripFactor(firstMode, FourierDirection.Inverse, secondMode, FourierDirection.Forward, length);
                    Complex[] inverseExpected = FourierReference.Scale(input, inverseBeta);
                    double inverseBound = FourierReference.RoundTripErrorBound(length, inverseFirst.InternalTransformLength, inverseBeta, FourierReference.MaxComplexModulus(input));
                    Assert.True(FourierReference.MaxCoefficientError(inverseRoundTrip.Coefficient, inverseExpected) <= inverseBound);
                }
            }
        }
    }

    // F35: genuine relative reconstruction error ||computed - expected||_2 / ||expected||_2 against
    // the independent mathematical target, with a separately predeclared constant.
    [Fact]
    public void RelativeReconstructionErrorAgainstTheIndependentTargetStaysInsideThePredeclaredModel()
    {
        int[] lengths = [2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 71);
            foreach (FourierNormalization firstMode in EnumValues())
            {
                foreach (FourierNormalization secondMode in EnumValues())
                {
                    FourierTransformResult forward = Forward(input, firstMode);
                    FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), secondMode);
                    double beta = FourierReference.IdealRoundTripFactor(firstMode, FourierDirection.Forward, secondMode, FourierDirection.Inverse, length);
                    Complex[] expected = FourierReference.Scale(input, beta);
                    double relativeBound = FourierReference.RelativeReconstructionErrorBound(length, forward.InternalTransformLength);
                    double relativeError = FourierReference.RelativeReconstructionError(roundTrip.Coefficient, expected);
                    Assert.True(relativeError <= relativeBound);
                }
            }
        }
    }

    // F35: the zero-reference case of the relative reconstruction measure is explicit.
    [Fact]
    public void RelativeReconstructionErrorIsZeroForTheZeroSignal()
    {
        foreach (int length in new int[] { 1, 2, 5, 8, 16 })
        {
            Complex[] input = new Complex[length];
            FourierTransformResult forward = Forward(input, FourierNormalization.Orthonormal);
            FourierTransformResult roundTrip = Inverse(forward.Coefficient.ToArray(), FourierNormalization.Orthonormal);
            double beta = FourierReference.IdealRoundTripFactor(FourierNormalization.Orthonormal, FourierDirection.Forward, FourierNormalization.Orthonormal, FourierDirection.Inverse, length);
            Complex[] expected = FourierReference.Scale(input, beta);
            Assert.Equal(0d, FourierReference.RelativeReconstructionError(roundTrip.Coefficient, expected));
        }
    }
}
