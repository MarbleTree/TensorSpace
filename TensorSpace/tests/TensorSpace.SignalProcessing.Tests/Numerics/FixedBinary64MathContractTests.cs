using System.Numerics;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Tests.Numerics;

public sealed class FixedBinary64MathContractTests
{
    [Fact]
    public void TryMultiply_TrimsZeroHighLimbsAndClearsUnusedDestination()
    {
        ulong[] product = [ulong.MaxValue, ulong.MaxValue, ulong.MaxValue];

        Assert.True(FixedBinary64Math.TryMultiply([3, 0, 0], [5, 0], product));

        Assert.Equal(new ulong[] { 15, 0, 0 }, product);
    }

    [Fact]
    public void TryMultiply_RejectsAliasingAndReportsCapacityOverflow()
    {
        ulong[] aliased = [3, 4];
        ulong[] original = (ulong[])aliased.Clone();
        Assert.False(FixedBinary64Math.TryMultiply(aliased, [2], aliased));
        Assert.Equal(original, aliased);

        ulong[] tooSmall = [ulong.MaxValue];
        Assert.False(FixedBinary64Math.TryMultiply([ulong.MaxValue, 1], [2], tooSmall));
        Assert.Equal(ulong.MaxValue - 1, tooSmall[0]);
    }

    [Fact]
    public void TryMultiplyByUInt64_TrimsZeroHighLimbsAndRejectsAliasing()
    {
        ulong[] product = [0, 0];
        Assert.True(FixedBinary64Math.TryMultiplyByUInt64([ulong.MaxValue, 1, 0], 2, product));
        Assert.Equal(new ulong[] { ulong.MaxValue - 1, 3 }, product);

        ulong[] aliased = [4, 5];
        ulong[] original = (ulong[])aliased.Clone();
        Assert.False(FixedBinary64Math.TryMultiplyByUInt64(aliased, 2, aliased));
        Assert.Equal(original, aliased);
    }

    [Fact]
    public void TrySubtract_AllowsExactInPlaceOutputsAndRejectsPartialOverlapAtomically()
    {
        ulong[] inPlace = [10, 20, 99];
        Assert.True(FixedBinary64Math.TrySubtract(inPlace.AsSpan(0, 2), [2, 3], inPlace.AsSpan(0, 2)));
        Assert.Equal(new ulong[] { 8, 17, 99 }, inPlace);

        ulong[] overlapping = [10, 20, 30];
        ulong[] original = (ulong[])overlapping.Clone();
        Assert.False(FixedBinary64Math.TrySubtract(overlapping.AsSpan(0, 2), [1, 2], overlapping.AsSpan(1, 2)));
        Assert.Equal(original, overlapping);

        ulong[] underflowDestination = [7, 8];
        Assert.False(FixedBinary64Math.TrySubtract([1, 0], [2, 0], underflowDestination));
        Assert.Equal(new ulong[] { 7, 8 }, underflowDestination);
    }

    [Fact]
    public void CompareMagnitude_IgnoresZeroHighLimbs()
    {
        Assert.Equal(0, FixedBinary64Math.CompareMagnitude([1, 0, 0], [1]));
        Assert.Equal(1, FixedBinary64Math.CompareMagnitude([0, 1], [ulong.MaxValue]));
        Assert.Equal(-1, FixedBinary64Math.CompareMagnitude([ulong.MaxValue], [0, 1]));
    }

    [Fact]
    public void TryAddSquare_PreservesSubnormalAndExtremeShiftedTerms()
    {
        ulong[] sum = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryAddSquare(sum, double.Epsilon));
        Assert.Equal(1UL, sum[0]);

        Assert.True(FixedBinary64Math.TryAddSquare(sum, double.MaxValue));
        Assert.Equal(SquareUnits(double.Epsilon) + SquareUnits(double.MaxValue), ToBigInteger(sum));

        ulong[] wrongCapacity = [123];
        Assert.False(FixedBinary64Math.TryAddSquare(wrongCapacity, 1d));
        Assert.Equal(123UL, wrongCapacity[0]);
    }

    [Fact]
    public void TryRoundRationalToDouble_EnforcesTheProvenScaleRange()
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryRoundRationalToDouble(
            [1], 1, FixedBinary64Math.MaximumRationalUnitScaleDown, workspace, out double underflow));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(underflow));

        Array.Fill(workspace, 0x1234UL);
        ulong[] originalWorkspace = (ulong[])workspace.Clone();
        Assert.False(FixedBinary64Math.TryRoundRationalToDouble(
            [1], 1, FixedBinary64Math.MaximumRationalUnitScaleDown + 1, workspace, out double failureValue));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(failureValue));
        Assert.Equal(originalWorkspace, workspace);

        Array.Fill(workspace, 1UL);
        originalWorkspace = (ulong[])workspace.Clone();
        Assert.False(FixedBinary64Math.TryRoundRationalToDouble(
            workspace, 1, 0, workspace, out _));
        Assert.Equal(originalWorkspace, workspace);
        Assert.False(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            workspace, 1, workspace, out _));
        Assert.Equal(originalWorkspace, workspace);
    }

    [Fact]
    public void TryRoundSignedRationalToDouble_MatchesIndependentLargeIntegerReferences()
    {
        BigInteger largeDenominator = (BigInteger.One << 4_256) + (BigInteger.One << 2_047) + 37;
        BigInteger largeNumerator = (largeDenominator * 3) / 4;
        (BigInteger Numerator, BigInteger Denominator, int Sign)[] fixtures =
        [
            (BigInteger.One, new BigInteger(3), 1),
            (BigInteger.One, new BigInteger(3), -1),
            (largeNumerator, largeDenominator, 1),
            (largeDenominator - 1, largeDenominator, -1),
            ((BigInteger.One << 53) + 1, BigInteger.One << 53, 1),
            ((BigInteger.One << 54) + 3, BigInteger.One << 54, 1),
            (BigInteger.One, BigInteger.One << 1_075, -1),
            (new BigInteger(3), BigInteger.One << 1_076, 1)
        ];

        foreach ((BigInteger numerator, BigInteger denominator, int sign) in fixtures)
        {
            AssertRationalMatchesReference(numerator, denominator, sign);
        }

        Random random = new(0x5EED);
        for (int i = 0; i < 32; i++)
        {
            BigInteger denominator = RandomMagnitude(random, 4_100 + (i * 5));
            BigInteger numerator = RandomMagnitude(random, 4_000 + (i * 7));
            int sign = (i & 1) == 0 ? 1 : -1;
            AssertRationalMatchesReference(numerator, denominator, sign);
        }
    }

    [Fact]
    public void TryRoundSignedRationalToDouble_HandlesExactMidpointsAndOverflowThreshold()
    {
        BigInteger overflowMidpoint = ((BigInteger.One << 54) - 1) << 970;

        AssertRationalMatchesReference((BigInteger.One << 53) + 1, BigInteger.One << 53, 1);
        AssertRationalMatchesReference((BigInteger.One << 54) + 3, BigInteger.One << 54, 1);
        AssertRationalMatchesReference((overflowMidpoint << 1) - 1, 2, 1);
        AssertRationalMatchesReference(overflowMidpoint, 1, 1);
        AssertRationalMatchesReference((overflowMidpoint << 1) + 1, 2, -1);
    }

    [Fact]
    public void TryRoundSignedRationalToDouble_ValidatesSignDenominatorAndWorkspaceBeforeUse()
    {
        ulong[] numerator = new ulong[FixedBinary64Math.MomentLimbCount];
        numerator[0] = 3;
        ulong[] denominator = [5];
        ulong[] tooSmall = Enumerable.Repeat(17UL, FixedBinary64Math.MomentLimbCount).ToArray();
        ulong[] originalSmall = (ulong[])tooSmall.Clone();

        Assert.False(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numerator, 1, denominator, tooSmall, out double smallWorkspaceResult, out bool smallWorkspaceUnderflow));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(smallWorkspaceResult));
        Assert.False(smallWorkspaceUnderflow);
        Assert.Equal(originalSmall, tooSmall);

        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.False(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numerator, 1, [0], workspace, out _, out _));
        Assert.False(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numerator, 2, denominator, workspace, out _, out _));
        Assert.False(FixedBinary64Math.TryRoundSignedRationalToDouble(
            numerator, 0, denominator, workspace, out _, out _));
        Assert.True(FixedBinary64Math.TryRoundSignedRationalToDouble(
            new ulong[1], 0, denominator, workspace, out double exactZero, out bool exactZeroUnderflow));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(exactZero));
        Assert.False(exactZeroUnderflow);

        ulong[] aliasedWorkspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        aliasedWorkspace[0] = 1;
        ulong[] originalAliased = (ulong[])aliasedWorkspace.Clone();
        Assert.False(FixedBinary64Math.TryRoundSignedRationalToDouble(
            aliasedWorkspace.AsSpan(0, 1), 1, denominator, aliasedWorkspace, out _, out _));
        Assert.Equal(originalAliased, aliasedWorkspace);
    }

    [Fact]
    public void TryAddCenteredAbsoluteDeviation_RejectsWorkspaceAliasingBeforeMutation()
    {
        ulong[] total = new ulong[FixedBinary64Math.SumLimbCount];
        ulong[] termAndSum = new ulong[FixedBinary64Math.SumLimbCount];
        termAndSum[0] = 9;
        ulong[] original = (ulong[])termAndSum.Clone();

        Assert.False(FixedBinary64Math.TryAddCenteredAbsoluteDeviation(
            total, termAndSum, termAndSum, exactSumSign: 1, value: 1d, count: 2));

        Assert.Equal(original, termAndSum);
        Assert.All(total, limb => Assert.Equal(0UL, limb));
    }

    private static BigInteger SquareUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        int shift = 0;
        if (exponent != 0)
        {
            significand |= 1UL << 52;
            shift = exponent - 1;
        }

        BigInteger units = (BigInteger)significand << shift;
        return units * units;
    }

    private static BigInteger ToBigInteger(ReadOnlySpan<ulong> limbs)
    {
        BigInteger result = BigInteger.Zero;
        for (int i = limbs.Length - 1; i >= 0; i--)
        {
            result = (result << 64) | limbs[i];
        }

        return result;
    }

    private static void AssertRationalMatchesReference(BigInteger numerator, BigInteger denominator, int sign)
    {
        ulong[] numeratorLimbs = ToLimbs(numerator);
        ulong[] denominatorLimbs = ToLimbs(denominator);
        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        bool converted = FixedBinary64Math.TryRoundSignedRationalToDouble(
            numeratorLimbs,
            sign,
            denominatorLimbs,
            workspace,
            out double actual,
            out bool nonzeroUnderflow);
        long? expectedBits = RoundRationalReference(numerator, denominator, sign);

        Assert.Equal(expectedBits.HasValue, converted);
        if (expectedBits.HasValue)
        {
            Assert.Equal(expectedBits.Value, BitConverter.DoubleToInt64Bits(actual));
            Assert.Equal(numerator != BigInteger.Zero && (unchecked((ulong)expectedBits.Value) & 0x7fff_ffff_ffff_ffff) == 0, nonzeroUnderflow);
        }
        else
        {
            Assert.Equal(0L, BitConverter.DoubleToInt64Bits(actual));
            Assert.False(nonzeroUnderflow);
        }
    }

    private static ulong[] ToLimbs(BigInteger value)
    {
        if (value.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        ulong[] limbs = new ulong[FixedBinary64Math.MomentLimbCount];
        for (int i = 0; i < limbs.Length; i++)
        {
            limbs[i] = (ulong)(value & ulong.MaxValue);
            value >>= 64;
        }

        if (!value.IsZero)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return limbs;
    }

    private static BigInteger RandomMagnitude(Random random, int bitCount)
    {
        byte[] bytes = new byte[(bitCount + 7) / 8];
        random.NextBytes(bytes);
        BigInteger value = new(bytes, isUnsigned: true, isBigEndian: true);
        value &= (BigInteger.One << bitCount) - 1;
        value |= BigInteger.One << (bitCount - 1);
        return value;
    }

    private static long? RoundRationalReference(BigInteger numerator, BigInteger denominator, int sign)
    {
        if (denominator <= BigInteger.Zero || numerator < BigInteger.Zero || sign is < -1 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator));
        }

        if (numerator.IsZero)
        {
            return sign == 0 ? 0 : null;
        }

        if (sign == 0)
        {
            return null;
        }

        ulong lower = 0;
        ulong upper = 0x7fef_ffff_ffff_ffff;
        BigInteger scaledNumerator = numerator << 1_074;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            if (UnitsFromBits(candidate) * denominator <= scaledNumerator)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        BigInteger lowerUnits = UnitsFromBits(lower);
        BigInteger upperUnits = lower == 0x7fef_ffff_ffff_ffff
            ? BigInteger.One << 2_098
            : UnitsFromBits(lower + 1);
        int midpointComparison = (numerator << 1_075).CompareTo(denominator * (lowerUnits + upperUnits));
        if (lower == 0x7fef_ffff_ffff_ffff && midpointComparison >= 0)
        {
            return null;
        }

        ulong rounded = midpointComparison > 0 || (midpointComparison == 0 && (lower & 1) != 0)
            ? lower + 1
            : lower;
        if (rounded > 0x7fef_ffff_ffff_ffff)
        {
            return null;
        }

        if (sign < 0)
        {
            rounded |= 1UL << 63;
        }

        return unchecked((long)rounded);
    }

    private static BigInteger UnitsFromBits(ulong bits)
    {
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        if (exponent == 0)
        {
            return significand;
        }

        significand |= 1UL << 52;
        return (BigInteger)significand << (exponent - 1);
    }
}
