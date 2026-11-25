using System.Numerics;
using TensorSpace.SignalProcessing.Smoothing;

namespace TensorSpace.SignalProcessing.Tests.Smoothing;

internal static class ExactSmaReference
{
    private const ulong SignMask = 1UL << 63;
    private const ulong FractionMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong CarryBit = 1UL << 53;

    internal static BigInteger DecodeUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong fraction = bits & FractionMask;
        if (exponent == 0x7ff)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "The exact reference accepts only finite values.");
        }

        BigInteger significand;
        int shift;
        if (exponent == 0)
        {
            significand = fraction;
            shift = 0;
        }
        else
        {
            significand = HiddenBit | fraction;
            shift = exponent - 1;
        }

        BigInteger units = significand << shift;
        return (bits & SignMask) == 0 ? units : -units;
    }

    internal static double Mean(IReadOnlyList<double> values, int start, int count)
    {
        if (count == 1)
        {
            return values[start];
        }

        BigInteger sum = BigInteger.Zero;
        for (int i = start; i < start + count; i++)
        {
            sum += DecodeUnits(values[i]);
        }

        if (sum.IsZero)
        {
            return 0d;
        }

        int sign = sum.Sign;
        BigInteger absoluteSum = BigInteger.Abs(sum);
        BigInteger wholePart = BigInteger.Divide(absoluteSum, count);
        int shift = Math.Max(0, checked((int)wholePart.GetBitLength()) - 53);
        BigInteger divisor = (BigInteger)count << shift;
        BigInteger roundedSignificand = BigInteger.DivRem(absoluteSum, divisor, out BigInteger remainder);
        int halfComparison = (remainder << 1).CompareTo(divisor);
        if (halfComparison > 0 || (halfComparison == 0 && !roundedSignificand.IsEven))
        {
            roundedSignificand++;
        }

        if (shift == 0)
        {
            return EncodeIntegerUnits(roundedSignificand, sign);
        }

        if (roundedSignificand == CarryBit)
        {
            roundedSignificand >>= 1;
            shift++;
        }

        if (roundedSignificand < HiddenBit || roundedSignificand >= CarryBit || shift + 1 >= 0x7ff)
        {
            throw new ArithmeticException("The exact reference mean is outside the finite binary64 range.");
        }

        ulong bits = ((ulong)(shift + 1) << 52) | ((ulong)roundedSignificand & FractionMask);
        if (sign < 0)
        {
            bits |= SignMask;
        }

        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }

    internal static BigInteger DecodeAccumulator(ExactBinary64Accumulator accumulator)
    {
        BigInteger magnitude = BigInteger.Zero;
        for (int i = accumulator.Magnitude.Length - 1; i >= 0; i--)
        {
            magnitude = (magnitude << 64) | accumulator.Magnitude[i];
        }

        return accumulator.Sign < 0 ? -magnitude : magnitude;
    }

    private static double EncodeIntegerUnits(BigInteger units, int sign)
    {
        if (units < BigInteger.Zero || units > CarryBit)
        {
            throw new ArithmeticException("The exact reference integer-unit result is out of range.");
        }

        ulong magnitude = (ulong)units;
        ulong bits;
        if (magnitude < HiddenBit)
        {
            bits = magnitude;
        }
        else if (magnitude < CarryBit)
        {
            bits = (1UL << 52) | (magnitude - HiddenBit);
        }
        else
        {
            bits = 2UL << 52;
        }

        if (sign < 0)
        {
            bits |= SignMask;
        }

        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }
}
