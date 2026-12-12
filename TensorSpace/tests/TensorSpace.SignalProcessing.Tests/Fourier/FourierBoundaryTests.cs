using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierBoundaryTests
{
    private static NumericContext CreateContext(int maxIterations = 8_000_000, int maxMemoryMegabytes = 512)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, null));
    }

    private static FourierTransformResult Forward(ReadOnlySpan<Complex> input, FourierNormalization normalization, int maxIterations = 8_000_000)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(input, normalization, CreateContext(maxIterations));
        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
        return result.Value;
    }

    [Fact]
    public void PathSelectionChangesExactlyAtThePowerOfTwoBoundary()
    {
        foreach (int length in new int[] {   1023, 1024, 1025  })
        {
            Complex[] input = FourierReference.Deterministic(length, length);
            FourierTransformResult result = Forward(input, FourierNormalization.None);
            bool powerOfTwo = (length & (length - 1)) == 0;
            Assert.Equal(powerOfTwo ? FourierBackendPath.Radix2 : FourierBackendPath.Bluestein, result.BackendPath);
            long requiredInternal = powerOfTwo ? length : PowerOfTwoAtOrAbove((2L * length) - 1L);
            Assert.Equal((int)requiredInternal, result.InternalTransformLength);
        }
    }

    [Fact]
    public void VendorChirpThresholdBoundaryIsOrdinaryProvenanceRatherThanAWarning()
    {
        foreach (int length in new int[] {   46_341, 46_343  })
        {
            Complex[] input = FourierReference.Deterministic(length, length);
            FourierTransformResult result = Forward(input, FourierNormalization.Orthonormal, maxIterations: 20_000_000);
            Assert.Equal(FourierBackendPath.Bluestein, result.BackendPath);
            Assert.Equal(131_072, result.InternalTransformLength);
        }
    }

    [Fact]
    public void LengthOneUsesTheRadixTwoPathWithInternalLengthOne()
    {
        FourierTransformResult result = Forward([new Complex(3d, -4d)], FourierNormalization.Orthonormal);
        Assert.Equal(1, result.Length);
        Assert.Equal(FourierBackendPath.Radix2, result.BackendPath);
        Assert.Equal(1, result.InternalTransformLength);
        Assert.Equal(1d, result.ScaleFactor);
    }

    [Fact]
    public void SupportedLengthLimitSatisfiesTheBluesteinInternalLengthConstraint()
    {
        int limit = FourierTransform.MaxSupportedTransformLength;
        Assert.Equal(536_870_912, limit);
        long twoNMinusOne = (2L * limit) - 1L;
        Assert.Equal(1_073_741_823L, twoNMinusOne);
        Assert.True(twoNMinusOne <= (1L << 30));
        long aboveLimit = (2L * (limit + 1L)) - 1L;
        Assert.Equal(1_073_741_825L, aboveLimit);
        Assert.True(aboveLimit > (1L << 30));
        long requiredInternal = 1L << CeilingLog2(aboveLimit);
        Assert.Equal(2_147_483_648L, requiredInternal);
        Assert.True(requiredInternal > (1L << 30));
        Assert.True(requiredInternal > int.MaxValue);
    }

    [Fact]
    public void LengthLimitIsAnArithmeticEligibilityLimitNotAMemoryGuarantee()
    {
        int limit = FourierTransform.MaxSupportedTransformLength;
        long ownedBytes = (16L * 2L * limit) + 1024L;
        Assert.True(ownedBytes > (1L << 30));
        Assert.True(limit > 0);
        Assert.True((limit & (limit - 1)) == 0);
    }

    [Fact]
    public void WorkAndMemoryEstimatesMatchTheDocumentedFormulas()
    {
        foreach (int length in new int[] {   8, 1024, 65_536  })
        {
            int levels = CeilingLog2(length);
            long work = (long)length * (levels + 6L);
            long memory = (16L * 2L * length) + 1024L;
            Complex[] input = FourierReference.Deterministic(length, length);
            NumericContext exact = new(budget: new NumericBudget((int)work, (int)((memory + (1024L * 1024L) - 1L) / (1024L * 1024L)), null));
            Assert.True(new FourierTransform().Forward(input, FourierNormalization.None, exact).IsSuccess);
            NumericContext shortWork = new(budget: new NumericBudget((int)work - 1, (int)((memory + (1024L * 1024L) - 1L) / (1024L * 1024L)), null));
            Assert.False(new FourierTransform().Forward(input, FourierNormalization.None, shortWork).IsSuccess);
        }
    }

    private static long PowerOfTwoAtOrAbove(long value)
    {
        if (value <= 1)
        {
            return 1L;
        }

        return 1L << CeilingLog2(value);
    }

    private static int CeilingLog2(long value)
    {
        if (value <= 1)
        {
            return 0;
        }

        long remaining = value - 1;
        int log = 0;
        while (remaining != 0)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }
}
