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
}
