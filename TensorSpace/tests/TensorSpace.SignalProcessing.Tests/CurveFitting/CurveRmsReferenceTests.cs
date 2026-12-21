using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// F128: the correctly rounded residual root-mean-square is computed from the exact integer
// sum of the binary64 residual squares, never from a running double accumulator. The fixture
// below exercises that conversion on its own, with no QR regression involved.
public class CurveRmsReferenceTests
{
    [Fact]
    public void Rms1_CorrectlyRoundedReferenceBitPattern()
    {
        double[] residuals = [0.2, 0, -0.2, -0.4, 0.4];
        ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];

        for (int index = 0; index < residuals.Length; index++)
        {
            Assert.True(FixedBinary64Math.TryAddSquare(sumSquares, residuals[index]),
                "every binary64 square accumulates exactly");
        }

        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(
            sumSquares,
            (ulong)residuals.Length,
            workspace,
            out double rms), "the exact ratio converts to the nearest double");

        Assert.Equal(0x3FD21A1851FF630AL, BitConverter.DoubleToInt64Bits(rms));
    }

    [Fact]
    public void Rms1_NaiveAccumulatorDiffersByOneUlp()
    {
        double[] residuals = [0.2, 0, -0.2, -0.4, 0.4];

        double accumulator = 0;
        for (int index = 0; index < residuals.Length; index++)
        {
            accumulator += residuals[index] * residuals[index];
        }

        double naive = Math.Sqrt(accumulator / residuals.Length);
        long naiveBits = BitConverter.DoubleToInt64Bits(naive);

        Assert.Equal(0x3FD21A1851FF630BL, naiveBits);
        Assert.Equal(1, naiveBits - 0x3FD21A1851FF630AL);
    }

    [Fact]
    public void Rms1_ZeroResidualsConvertToExactlyZero()
    {
        ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryAddSquare(sumSquares, 0d), "zero square accumulates");
        Assert.True(FixedBinary64Math.TryAddSquare(sumSquares, -0d), "negative zero square accumulates");

        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(sumSquares, 2, workspace, out double rms),
            "the zero ratio converts");
        Assert.True(rms == 0d, "the exact RMS of zero residuals is exactly zero");
    }

    [Fact]
    public void Rms1_ExtremeResidualsStayConvertible()
    {
        ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryAddSquare(sumSquares, 1.7e308), "a near-limit square accumulates exactly");
        Assert.True(FixedBinary64Math.TryAddSquare(sumSquares, -1.7e308), "its sign is discarded");

        ulong[] workspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Assert.True(FixedBinary64Math.TryRoundSquareRootRatioToDouble(sumSquares, 2, workspace, out double rms),
            "the exact mean of the two squares converts back to a finite double");
        Assert.True(double.IsFinite(rms), "the exact RMS stays finite where a naive square would overflow");
    }

    [Fact]
    public void Rms1_OverflowingSquaresAreRejectedNotTruncated()
    {
        ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.False(FixedBinary64Math.TryAddSquare(sumSquares, double.PositiveInfinity),
            "a non-finite residual has no exact square");
        Assert.False(FixedBinary64Math.TryAddSquare(sumSquares, double.NaN),
            "a missing residual has no exact square");
    }
}
