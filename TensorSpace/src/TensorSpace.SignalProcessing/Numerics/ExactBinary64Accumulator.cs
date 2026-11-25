using System.Numerics;

namespace TensorSpace.SignalProcessing.Numerics;

internal sealed class ExactBinary64Accumulator
{
    internal const int LimbCount = 34;

    private readonly ulong[] _magnitude = new ulong[LimbCount];
    private int _sign;

    internal int Sign => _sign;

    internal int TermCount { get; private set; }

    internal ReadOnlySpan<ulong> Magnitude => _magnitude;

    internal void Reset()
    {
        Array.Clear(_magnitude);
        _sign = 0;
        TermCount = 0;
    }

    internal bool TryAdd(double value)
    {
        if (TermCount == int.MaxValue || !Update(value, subtract: false))
        {
            return false;
        }

        TermCount++;
        return true;
    }

    internal bool TryRemove(double value)
    {
        if (TermCount == 0 || !Update(value, subtract: true))
        {
            return false;
        }

        TermCount--;
        return true;
    }

    private bool Update(double value, bool subtract)
    {
        if (!double.IsFinite(value))
        {
            return false;
        }

        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        ulong exponent = (bits >> 52) & 0x7ff;
        ulong significand = bits & 0x000f_ffff_ffff_ffff;
        int shift;
        if (exponent == 0)
        {
            shift = 0;
        }
        else
        {
            significand |= 1UL << 52;
            shift = (int)exponent - 1;
        }

        if (significand == 0)
        {
            return true;
        }

        Span<ulong> term = stackalloc ulong[LimbCount];
        term.Clear();
        int limbIndex = shift / 64;
        int bitOffset = shift % 64;
        term[limbIndex] = significand << bitOffset;
        if (bitOffset != 0)
        {
            term[limbIndex + 1] = significand >> (64 - bitOffset);
        }

        int termSign = (bits >> 63) == 0 ? 1 : -1;
        if (subtract)
        {
            termSign = -termSign;
        }

        if (_sign == 0)
        {
            term.CopyTo(_magnitude);
            _sign = termSign;
            return true;
        }

        if (_sign == termSign)
        {
            return AddMagnitude(term);
        }

        int comparison = CompareMagnitude(_magnitude, term);
        if (comparison == 0)
        {
            Array.Clear(_magnitude);
            _sign = 0;
            return true;
        }

        if (comparison > 0)
        {
            return SubtractMagnitudeInPlace(_magnitude, term);
        }

        Span<ulong> difference = stackalloc ulong[LimbCount];
        if (!SubtractMagnitude(term, _magnitude, difference))
        {
            return false;
        }

        difference.CopyTo(_magnitude);
        _sign = termSign;
        return true;
    }

    private bool AddMagnitude(ReadOnlySpan<ulong> term)
    {
        ulong carry = 0;
        for (int i = 0; i < LimbCount; i++)
        {
            ulong current = _magnitude[i];
            ulong partial = current + term[i];
            bool firstCarry = partial < current;
            ulong sum = partial + carry;
            bool secondCarry = sum < partial;
            _magnitude[i] = sum;
            carry = firstCarry || secondCarry ? 1UL : 0UL;
        }

        return carry == 0;
    }

    private static bool SubtractMagnitudeInPlace(Span<ulong> minuend, ReadOnlySpan<ulong> subtrahend)
    {
        ulong borrow = 0;
        for (int i = 0; i < LimbCount; i++)
        {
            ulong current = minuend[i];
            ulong partial = current - subtrahend[i];
            bool firstBorrow = current < subtrahend[i];
            ulong difference = partial - borrow;
            bool secondBorrow = partial < borrow;
            minuend[i] = difference;
            borrow = firstBorrow || secondBorrow ? 1UL : 0UL;
        }

        return borrow == 0;
    }

    private static bool SubtractMagnitude(
        ReadOnlySpan<ulong> minuend,
        ReadOnlySpan<ulong> subtrahend,
        Span<ulong> destination)
    {
        ulong borrow = 0;
        for (int i = 0; i < LimbCount; i++)
        {
            ulong current = minuend[i];
            ulong partial = current - subtrahend[i];
            bool firstBorrow = current < subtrahend[i];
            ulong difference = partial - borrow;
            bool secondBorrow = partial < borrow;
            destination[i] = difference;
            borrow = firstBorrow || secondBorrow ? 1UL : 0UL;
        }

        return borrow == 0;
    }

    private static int CompareMagnitude(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right)
    {
        for (int i = LimbCount - 1; i >= 0; i--)
        {
            if (left[i] != right[i])
            {
                return left[i] > right[i] ? 1 : -1;
            }
        }

        return 0;
    }
}

internal static class CorrectlyRoundedMeanConverter
{
    private const ulong SignMask = 1UL << 63;
    private const ulong FractionMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong CarryBit = 1UL << 53;

    internal static bool TryConvert(
        ReadOnlySpan<ulong> magnitude,
        int sign,
        int divisor,
        out double result)
    {
        result = 0;
        if (magnitude.Length != ExactBinary64Accumulator.LimbCount
            || (sign is < -1 or > 1)
            || divisor <= 0)
        {
            return false;
        }

        if (sign == 0)
        {
            return IsZero(magnitude) && SetResult(0, out result);
        }

        if (IsZero(magnitude))
        {
            return false;
        }

        Span<ulong> quotient = stackalloc ulong[ExactBinary64Accumulator.LimbCount];
        quotient.Clear();
        uint remainder = DivideByUInt32(magnitude, (uint)divisor, quotient);
        int quotientBitLength = GetBitLength(quotient);
        int shift = Math.Max(0, quotientBitLength - 53);
        ulong significand;

        if (shift == 0)
        {
            significand = quotient[0];
            ulong twiceRemainder = (ulong)remainder * 2;
            if (twiceRemainder > (uint)divisor
                || (twiceRemainder == (uint)divisor && (significand & 1) != 0))
            {
                significand++;
            }

            return EncodeIntegerUnits(significand, sign, out result);
        }

        significand = ShiftRightToUInt64(quotient, shift);
        bool halfBitSet = GetBit(quotient, shift - 1);
        bool lowerBitsSet = AnyBitsBelow(quotient, shift - 1);
        bool roundUp = halfBitSet
            && (lowerBitsSet || remainder != 0 || (significand & 1) != 0);
        if (roundUp)
        {
            significand++;
        }

        if (significand == CarryBit)
        {
            significand >>= 1;
            shift++;
        }

        if (significand < HiddenBit || significand >= CarryBit)
        {
            return false;
        }

        ulong exponent = (ulong)(shift + 1);
        if (exponent >= 0x7ff)
        {
            return false;
        }

        ulong bits = (exponent << 52) | (significand & FractionMask);
        if (sign < 0)
        {
            bits |= SignMask;
        }

        return SetResult(bits, out result);
    }

    private static uint DivideByUInt32(ReadOnlySpan<ulong> dividend, uint divisor, Span<ulong> quotient)
    {
        UInt128 remainder = 0;
        for (int i = dividend.Length - 1; i >= 0; i--)
        {
            UInt128 current = (remainder << 64) | dividend[i];
            quotient[i] = (ulong)(current / divisor);
            remainder = current % divisor;
        }

        return (uint)remainder;
    }

    private static int GetBitLength(ReadOnlySpan<ulong> value)
    {
        for (int i = value.Length - 1; i >= 0; i--)
        {
            if (value[i] != 0)
            {
                return (i * 64) + (64 - BitOperations.LeadingZeroCount(value[i]));
            }
        }

        return 0;
    }

    private static ulong ShiftRightToUInt64(ReadOnlySpan<ulong> value, int shift)
    {
        int limbIndex = shift / 64;
        int bitOffset = shift % 64;
        ulong result = value[limbIndex] >> bitOffset;
        if (bitOffset != 0 && limbIndex + 1 < value.Length)
        {
            result |= value[limbIndex + 1] << (64 - bitOffset);
        }

        return result;
    }

    private static bool GetBit(ReadOnlySpan<ulong> value, int bitIndex)
    {
        return (value[bitIndex / 64] & (1UL << (bitIndex % 64))) != 0;
    }

    private static bool AnyBitsBelow(ReadOnlySpan<ulong> value, int exclusiveBitIndex)
    {
        int completeLimbCount = exclusiveBitIndex / 64;
        for (int i = 0; i < completeLimbCount; i++)
        {
            if (value[i] != 0)
            {
                return true;
            }
        }

        int remainingBits = exclusiveBitIndex % 64;
        return remainingBits != 0
            && (value[completeLimbCount] & ((1UL << remainingBits) - 1)) != 0;
    }

    private static bool EncodeIntegerUnits(ulong units, int sign, out double result)
    {
        result = 0;
        ulong bits;
        if (units < HiddenBit)
        {
            bits = units;
        }
        else if (units < CarryBit)
        {
            bits = (1UL << 52) | (units - HiddenBit);
        }
        else if (units == CarryBit)
        {
            bits = 2UL << 52;
        }
        else
        {
            return false;
        }

        if (sign < 0)
        {
            bits |= SignMask;
        }

        return SetResult(bits, out result);
    }

    private static bool IsZero(ReadOnlySpan<ulong> value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SetResult(ulong bits, out double result)
    {
        result = BitConverter.Int64BitsToDouble(unchecked((long)bits));
        return double.IsFinite(result);
    }
}
