using System.Numerics;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Tests.Numerics;

public sealed class FixedBinary64MathLiteralRoundingTests
{
    [Fact]
    public void FixedWidthRationalConverterMatchesLiteralSubnormalAndNormalBits()
    {
        AssertRational(BigInteger.Zero, 1, 0x0000_0000_0000_0000UL);
        AssertRational(BigInteger.One, 2, 0x0000_0000_0000_0000UL);
        AssertRational(BigInteger.One, 1, 0x0000_0000_0000_0001UL);
        AssertRational(3, 2, 0x0000_0000_0000_0002UL);
        AssertRational(5, 2, 0x0000_0000_0000_0002UL);
        AssertRational(4_999, 2_000, 0x0000_0000_0000_0002UL);
        AssertRational(5_001, 2_000, 0x0000_0000_0000_0003UL);

        BigInteger normalTransition = BigInteger.One << 52;
        AssertRational((2 * normalTransition) - 1, 2, 0x0010_0000_0000_0000UL);
        AssertRational((4 * normalTransition) - 3, 4, 0x000f_ffff_ffff_ffffUL);
        AssertRational((4 * normalTransition) - 1, 4, 0x0010_0000_0000_0000UL);

        AssertAdjacentNormalMidpoint(0x3ff0_0000_0000_0000UL, 0x3ff0_0000_0000_0000UL);
        AssertAdjacentNormalMidpoint(0x3ff0_0000_0000_0001UL, 0x3ff0_0000_0000_0002UL);
        AssertAdjacentNormalMidpoint(0x3fff_ffff_ffff_ffffUL, 0x4000_0000_0000_0000UL);
    }

    [Fact]
    public void FixedWidthRationalConverterMatchesLiteralMaximumAndOverflowThresholdBits()
    {
        BigInteger maximumFiniteUnits = UnitsFromBits(0x7fef_ffff_ffff_ffffUL);
        BigInteger overflowUpperUnits = BigInteger.One << 2_098;
        BigInteger overflowMidpoint = (maximumFiniteUnits + overflowUpperUnits) / 2;

        AssertRational(maximumFiniteUnits, 1, 0x7fef_ffff_ffff_ffffUL);
        AssertRational(overflowMidpoint - 1, 1, 0x7fef_ffff_ffff_ffffUL);
        AssertRationalFailureAt(overflowMidpoint);
        AssertRationalFailureAt(overflowMidpoint + 1);

        BigInteger largeDenominator = (BigInteger.One << 127) + 0x5a5a;
        BigInteger largeNumerator = (BigInteger.One << 1_074) * largeDenominator;
        AssertRational(largeNumerator, (UInt128)largeDenominator, 0x3ff0_0000_0000_0000UL);
    }

    [Fact]
    public void SignedMultiLimbRationalConverterMatchesLiteralBitsAndUnderflowSign()
    {
        BigInteger denominator = (BigInteger.One << 130) + 3;
        BigInteger numerator = denominator;
        ulong[] numeratorLimbs = ToLimbs(numerator);
        ulong[] denominatorLimbs = ToLimbs(denominator);
        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];

        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numeratorLimbs, 1, denominatorLimbs, workspace, out double positive, out bool positiveUnderflow));
        Assert.Equal(0x3ff0_0000_0000_0000L, BitConverter.DoubleToInt64Bits(positive));
        Assert.False(positiveUnderflow);

        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numeratorLimbs, -1, denominatorLimbs, workspace, out double negative, out bool negativeUnderflow));
        Assert.Equal(unchecked((long)0xbff0_0000_0000_0000UL), BitConverter.DoubleToInt64Bits(negative));
        Assert.False(negativeUnderflow);

        AssertSignedRationalLiteral(BigInteger.One, 1, BigInteger.One << 1_074, 0x0000_0000_0000_0001UL, false);
        AssertSignedRationalLiteral(BigInteger.One, 1, BigInteger.One << 1_075, 0x0000_0000_0000_0000UL, true);
        AssertSignedRationalLiteral(BigInteger.One, -1, BigInteger.One << 1_075, 0x8000_0000_0000_0000UL, true);
        AssertSignedRationalLiteral(new BigInteger(3), 1, BigInteger.One << 1_075, 0x0000_0000_0000_0002UL, false);
        AssertSignedRationalLiteral(new BigInteger(5), 1, BigInteger.One << 1_075, 0x0000_0000_0000_0002UL, false);
        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            [1], 1, ToLimbs(BigInteger.One << 1_075), workspace, out double positiveUnderflowValue, out bool positiveDidUnderflow));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(positiveUnderflowValue));
        Assert.True(positiveDidUnderflow);
        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            [1], -1, ToLimbs(BigInteger.One << 1_075), workspace, out double negativeUnderflowValue, out bool negativeDidUnderflow));
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(negativeUnderflowValue));
        Assert.True(negativeDidUnderflow);
    }

    [Fact]
    public void ExactSquareRootRationalConverterMatchesLiteralMidpointAndBoundaryBits()
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        AssertSquareRoot(0, 1, 0x0000_0000_0000_0000UL);
        AssertSquareRoot(1, 1, 0x0000_0000_0000_0001UL);
        AssertSquareRoot(2, 1, 0x0000_0000_0000_0001UL);
        AssertSquareRoot(3, 1, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(8, 4, 0x0000_0000_0000_0001UL);
        AssertSquareRoot(9, 4, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(10, 4, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(6, 1, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(7, 1, 0x0000_0000_0000_0003UL);
        AssertSquareRoot(24, 4, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(25, 4, 0x0000_0000_0000_0002UL);
        AssertSquareRoot(26, 4, 0x0000_0000_0000_0003UL);

        BigInteger transition = BigInteger.One << 52;
        BigInteger transitionMidpointNumerator = (2 * transition) - 1;
        BigInteger transitionSquare = transitionMidpointNumerator * transitionMidpointNumerator;
        AssertSquareRoot(transitionSquare - 1, 4, 0x000f_ffff_ffff_ffffUL);
        AssertSquareRoot(transitionSquare, 4, 0x0010_0000_0000_0000UL);
        AssertSquareRoot(transitionSquare + 1, 4, 0x0010_0000_0000_0000UL);

        AssertSquareRootMidpoint(0x3ff0_0000_0000_0000UL, 0x3ff0_0000_0000_0000UL);
        AssertSquareRootMidpoint(0x3ff0_0000_0000_0001UL, 0x3ff0_0000_0000_0002UL);
        AssertSquareRootMidpoint(0x3fff_ffff_ffff_ffffUL, 0x4000_0000_0000_0000UL);

        BigInteger maximumFiniteUnits = UnitsFromBits(0x7fef_ffff_ffff_ffffUL);
        AssertSquareRoot(maximumFiniteUnits * maximumFiniteUnits, 1, 0x7fef_ffff_ffff_ffffUL);
        BigInteger overflowUpperUnits = BigInteger.One << 2_098;
        BigInteger overflowMidpoint = (maximumFiniteUnits + overflowUpperUnits) / 2;
        BigInteger overflowRadicand = overflowMidpoint * overflowMidpoint;
        AssertSquareRoot(overflowRadicand - 1, 1, 0x7fef_ffff_ffff_ffffUL);
        AssertSquareRootFailureAt(overflowRadicand);
        AssertSquareRootFailureAt(overflowRadicand + 1);
    }

    private static void AssertRational(BigInteger numerator, UInt128 denominator, ulong expectedBits)
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs(numerator), denominator, 0, workspace, out double actual));
        Assert.Equal(unchecked((long)expectedBits), BitConverter.DoubleToInt64Bits(actual));
    }

    private static void AssertRationalFailureAt(BigInteger numerator)
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.False(FixedBinary64Math.TryRoundRationalToDouble(ToLimbs(numerator), 1, 0, workspace, out _));
    }

    private static void AssertAdjacentNormalMidpoint(ulong lowerBits, ulong expectedBits)
    {
        BigInteger midpoint = (UnitsFromBits(lowerBits) + UnitsFromBits(lowerBits + 1)) / 2;
        AssertRational(midpoint, 1, expectedBits);
        AssertRational((2 * midpoint) - 1, 2, lowerBits);
        AssertRational((2 * midpoint) + 1, 2, lowerBits + 1);
    }

    private static void AssertSquareRoot(BigInteger numerator, ulong denominator, ulong expectedBits)
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(ToLimbs(numerator), denominator, workspace, out double actual));
        Assert.Equal(unchecked((long)expectedBits), BitConverter.DoubleToInt64Bits(actual));
    }

    private static void AssertSquareRootFailureAt(BigInteger numerator)
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.False(FixedBinary64Math.TryRoundSquareRootRatioToDouble(ToLimbs(numerator), 1, workspace, out _));
    }

    private static void AssertSignedRationalLiteral(
        BigInteger numerator,
        int sign,
        BigInteger denominator,
        ulong expectedBits,
        bool expectedUnderflow)
    {
        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            ToLimbs(numerator), sign, ToLimbs(denominator), workspace, out double actual, out bool underflow));
        Assert.Equal(unchecked((long)expectedBits), BitConverter.DoubleToInt64Bits(actual));
        Assert.Equal(expectedUnderflow, underflow);
    }

    private static void AssertSquareRootMidpoint(ulong lowerBits, ulong expectedBits)
    {
        BigInteger lowerUnits = UnitsFromBits(lowerBits);
        BigInteger upperUnits = UnitsFromBits(lowerBits + 1);
        BigInteger midpointNumerator = lowerUnits + upperUnits;
        BigInteger midpointSquare = midpointNumerator * midpointNumerator;
        AssertSquareRoot(midpointSquare - 1, 4, lowerBits);
        AssertSquareRoot(midpointSquare, 4, expectedBits);
        AssertSquareRoot(midpointSquare + 1, 4, lowerBits + 1);
    }

    private static BigInteger UnitsFromBits(ulong bits)
    {
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        int shift = 0;
        if (exponent != 0)
        {
            significand |= 1UL << 52;
            shift = exponent - 1;
        }

        return (BigInteger)significand << shift;
    }

    private static ulong[] ToLimbs(BigInteger value)
    {
        if (value.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        ulong[] limbs = new ulong[FixedBinary64Math.MomentLimbCount];
        for (int i = 0; i < limbs.Length && !value.IsZero; i++)
        {
            limbs[i] = (ulong)(value & ulong.MaxValue);
            value >>= 64;
        }

        Assert.True(value.IsZero);
        return limbs;
    }
}
