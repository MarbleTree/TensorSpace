using System.Numerics;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Tests.Numerics;

public sealed class FixedBinary64MathSpectralHelperTests
{
    [Fact]
    public void TrySetBinary64Units_MatchesIndependentUnitsAcrossBinary64Range()
    {
        foreach (double value in new[]
        {
            0d,
            -0d,
            double.Epsilon,
            Math.BitIncrement(double.Epsilon),
            Math.ScaleB(1.5, -500),
            1d,
            Math.ScaleB(1.75, 700),
            double.MaxValue,
        })
        {
            ulong[] destination = Enumerable.Repeat(ulong.MaxValue, FixedBinary64Math.SumLimbCount).ToArray();

            Assert.True(FixedBinary64Math.TrySetBinary64Units(destination, value));
            Assert.Equal(ToUnits(value), FromLimbs(destination));
        }
    }

    [Fact]
    public void TrySetBinary64Units_RejectsInvalidInputsWithoutChangingDestination()
    {
        foreach (double value in new[] { -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            ulong[] destination = Enumerable.Repeat(0x1234UL, FixedBinary64Math.SumLimbCount).ToArray();
            ulong[] original = (ulong[])destination.Clone();

            Assert.False(FixedBinary64Math.TrySetBinary64Units(destination, value));
            Assert.Equal(original, destination);
        }

        ulong[] undersized = Enumerable.Repeat(0x5678UL, FixedBinary64Math.SumLimbCount - 1).ToArray();
        ulong[] undersizedOriginal = (ulong[])undersized.Clone();
        Assert.False(FixedBinary64Math.TrySetBinary64Units(undersized, 1));
        Assert.Equal(undersizedOriginal, undersized);
    }

    [Fact]
    public void TryAddProduct_MatchesIndependentProductsForZerosSubnormalsAndExtremeScales()
    {
        (double Left, double Right)[] cases =
        [
            (0d, double.MaxValue),
            (-0d, double.MaxValue),
            (double.Epsilon, double.MaxValue),
            (double.MaxValue, double.MaxValue),
            (Math.ScaleB(1.5, -500), Math.ScaleB(1.25, 300)),
            (Math.ScaleB(1.75, 700), Math.ScaleB(1.25, -600)),
        ];

        foreach ((double left, double right) in cases)
        {
            ulong[] destination = new ulong[FixedBinary64Math.MomentLimbCount];
            Assert.True(FixedBinary64Math.TryAddProduct(destination, left, right));
            Assert.Equal(ToUnits(left) * ToUnits(right), FromLimbs(destination));
        }
    }

    [Fact]
    public void TryAddProduct_PropagatesCarryAndDoesNotPromiseTransactionalCapacityFailure()
    {
        ulong[] sum = new ulong[FixedBinary64Math.MomentLimbCount];
        sum[0] = ulong.MaxValue;

        Assert.True(FixedBinary64Math.TryAddProduct(sum, double.Epsilon, double.Epsilon));
        Assert.Equal(0UL, sum[0]);
        Assert.Equal(1UL, sum[1]);

        Array.Fill(sum, ulong.MaxValue);
        Assert.False(FixedBinary64Math.TryAddProduct(sum, double.Epsilon, double.Epsilon));
        Assert.All(sum, limb => Assert.Equal(0UL, limb));
    }

    [Fact]
    public void TryAddProduct_RejectsInvalidOperandsAndDestinationSizes()
    {
        ulong[] destination = Enumerable.Repeat(0x9abcUL, FixedBinary64Math.MomentLimbCount).ToArray();
        ulong[] original = (ulong[])destination.Clone();
        Assert.False(FixedBinary64Math.TryAddProduct(destination, -1, 1));
        Assert.False(FixedBinary64Math.TryAddProduct(destination, double.NaN, 1));
        Assert.False(FixedBinary64Math.TryAddProduct(destination, 1, double.PositiveInfinity));
        Assert.Equal(original, destination);

        ulong[] undersized = Enumerable.Repeat(0xdef0UL, FixedBinary64Math.MomentLimbCount - 1).ToArray();
        ulong[] undersizedOriginal = (ulong[])undersized.Clone();
        Assert.False(FixedBinary64Math.TryAddProduct(undersized, 1, 1));
        Assert.Equal(undersizedOriginal, undersized);
    }

    private static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        if (exponent != 0)
        {
            significand |= 1UL << 52;
        }

        int shift = exponent == 0 ? 0 : exponent - 1;
        return (BigInteger)significand << shift;
    }

    private static BigInteger FromLimbs(ReadOnlySpan<ulong> limbs)
    {
        BigInteger result = BigInteger.Zero;
        for (int index = limbs.Length - 1; index >= 0; index--)
        {
            result = (result << 64) | limbs[index];
        }

        return result;
    }
}
