using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierParsevalTests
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

    // Parseval scaling for a transform: ||Y||^2 = (alpha^2 * N) * ||x||^2.
    private static double ExpectedSquaredNormFactor(FourierNormalization normalization, FourierDirection direction, int length)
    {
        double scale = SpecifiedScaleFactor(normalization, direction, length);
        return scale * scale;
    }

    // The specified binary64 scale factor for each mode and direction (T6-FOURIER-CONTRACTS.md section 6).
    private static double SpecifiedScaleFactor(FourierNormalization normalization, FourierDirection direction, int length)
    {
        double inverseLength = 1d / (double)length;
        if (normalization == FourierNormalization.None)
        {
            return 1d;
        }

        if (normalization == FourierNormalization.Orthonormal)
        {
            return 1d / Math.Sqrt((double)length);
        }

        if (normalization == FourierNormalization.Backward)
        {
            return direction == FourierDirection.Forward ? 1d : inverseLength;
        }

        return direction == FourierDirection.Forward ? inverseLength : 1d;
    }

    [Fact]
    public void ParsevalIdentityHoldsForEveryNormalizationMode()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 61);
            double inputNorm = FourierReference.SquaredNorm(input);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = Forward(input, normalization);
                double factor = ExpectedSquaredNormFactor(normalization, FourierDirection.Forward, length);
                double expected = factor * (double)length * inputNorm;
                double actual = FourierReference.SquaredNorm(result.Coefficient);
                double tolerance = FourierReference.RelativeErrorBound(length, result.InternalTransformLength) * (expected + inputNorm * (double)length);
                Assert.True(double.Abs(actual - expected) <= tolerance);
            }
        }
    }

    [Fact]
    public void OrthonormalNormalizationPreservesTheSquaredNormExactlyInScale()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 100, 128, 255, 256];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 13);
            FourierTransformResult result = Forward(input, FourierNormalization.Orthonormal);
            double inputNorm = FourierReference.SquaredNorm(input);
            double actual = FourierReference.SquaredNorm(result.Coefficient);
            double tolerance = FourierReference.RelativeErrorBound(length, result.InternalTransformLength) * (inputNorm + actual);
            Assert.True(double.Abs(actual - inputNorm) <= tolerance);
        }
    }

    [Fact]
    public void ParsevalIdentityHoldsForInverseTransforms()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 31, 32, 33, 64, 128];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 29);
            foreach (FourierNormalization normalization in EnumValues())
            {
                FourierTransformResult result = Inverse(input, normalization);
                double inputNorm = FourierReference.SquaredNorm(input);
                double factor = ExpectedSquaredNormFactor(normalization, FourierDirection.Inverse, length);
                double expected = factor * (double)length * inputNorm;
                double actual = FourierReference.SquaredNorm(result.Coefficient);
                double tolerance = FourierReference.RelativeErrorBound(length, result.InternalTransformLength) * (expected + inputNorm * (double)length);
                Assert.True(double.Abs(actual - expected) <= tolerance);
            }
        }
    }

    [Fact]
    public void ParsevalIdentityHoldsForBluesteinLengths()
    {
        int[] lengths = [1023, 1025, 46341];
        foreach (int length in lengths)
        {
            Complex[] input = FourierReference.Deterministic(length, length + 3);
            FourierTransformResult result = Forward(input, FourierNormalization.Orthonormal);
            double inputNorm = FourierReference.SquaredNorm(input);
            double actual = FourierReference.SquaredNorm(result.Coefficient);
            double tolerance = FourierReference.RelativeErrorBound(length, result.InternalTransformLength) * (inputNorm + actual);
            Assert.True(double.Abs(actual - inputNorm) <= tolerance);
        }
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }
}
