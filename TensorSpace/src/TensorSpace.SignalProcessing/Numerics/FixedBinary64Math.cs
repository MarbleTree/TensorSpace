using System.Numerics;

namespace TensorSpace.SignalProcessing.Numerics;

internal static class FixedBinary64Math
{
    internal const int MomentLimbCount = 67;
    internal const int SumLimbCount = ExactBinary64Accumulator.LimbCount;
    internal const int MaximumRationalUnitScaleDown = 2_097;
    internal const int RationalConversionWorkspaceLimbCount = MomentLimbCount + 1;

    private const ulong SignificandMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong MaximumFiniteBits = 0x7fef_ffff_ffff_ffff;

    internal static bool TryAddSquare(Span<ulong> sumSquares, double value)
    {
        if (sumSquares.Length != MomentLimbCount || !double.IsFinite(value))
        {
            return false;
        }

        GetComponents(value, out ulong significand, out int shift, out _);
        UInt128 square = (UInt128)significand * significand;
        Span<ulong> words = stackalloc ulong[2];
        words[0] = (ulong)square;
        words[1] = (ulong)(square >> 64);
        return AddShiftedWords(sumSquares, words, shift * 2);
    }

    internal static bool TryAddProduct(Span<ulong> sum, double left, double right)
    {
        if (sum.Length != MomentLimbCount
            || !double.IsFinite(left)
            || !double.IsFinite(right)
            || left < 0
            || right < 0)
        {
            return false;
        }

        GetComponents(left, out ulong leftSignificand, out int leftShift, out _);
        GetComponents(right, out ulong rightSignificand, out int rightShift, out _);
        UInt128 product = (UInt128)leftSignificand * rightSignificand;
        Span<ulong> words = stackalloc ulong[2];
        words[0] = (ulong)product;
        words[1] = (ulong)(product >> 64);
        return AddShiftedWords(sum, words, leftShift + rightShift);
    }

    internal static bool TrySetBinary64Units(Span<ulong> destination, double value)
    {
        if (destination.Length != SumLimbCount || !double.IsFinite(value) || value < 0)
        {
            return false;
        }

        GetComponents(value, out ulong significand, out int shift, out _);
        Span<ulong> words = stackalloc ulong[1];
        words[0] = significand;
        return SetShiftedWords(destination, words, shift);
    }

    // T2.6.2 (Q3): exact absolute-value accumulation about zero. The decoded
    // magnitude significand * 2^shift is |value| expressed in 2^-1074 units, so
    // a SumLimbCount accumulator holds M = sum(|v[i]|) exactly and the mean is
    // (M / N) * 2^-1074. This is deliberately distinct from the centered
    // deviation accumulator below, which is about the arithmetic mean.
    internal static bool TryAddAbsoluteValue(Span<ulong> total, double value)
    {
        if (total.Length != SumLimbCount || !double.IsFinite(value))
        {
            return false;
        }

        GetComponents(value, out ulong significand, out int shift, out _);
        if (significand == 0)
        {
            return true;
        }

        Span<ulong> words = stackalloc ulong[1];
        words[0] = significand;
        return AddShiftedWords(total, words, shift);
    }

    internal static bool TryAddCenteredAbsoluteDeviation(
        Span<ulong> total,
        Span<ulong> term,
        ReadOnlySpan<ulong> exactSum,
        int exactSumSign,
        double value,
        int count)
    {
        if (total.Length != SumLimbCount
            || term.Length != SumLimbCount
            || exactSum.Length != SumLimbCount
            || total.Overlaps(term)
            || term.Overlaps(exactSum)
            || total.Overlaps(exactSum)
            || count <= 0
            || !double.IsFinite(value)
            || exactSumSign is < -1 or > 1)
        {
            return false;
        }

        term.Clear();
        GetComponents(value, out ulong significand, out int shift, out int valueSign);
        UInt128 scaledSignificand = (UInt128)significand * (uint)count;
        Span<ulong> words = stackalloc ulong[2];
        words[0] = (ulong)scaledSignificand;
        words[1] = (ulong)(scaledSignificand >> 64);
        if (!SetShiftedWords(term, words, shift))
        {
            return false;
        }

        if (valueSign == 0)
        {
            if (exactSumSign == 0)
            {
                return true;
            }

            if (!CopyMagnitude(exactSum, term))
            {
                return false;
            }
        }
        else if (exactSumSign == 0 || valueSign != exactSumSign)
        {
            if (!AddMagnitude(term, exactSum))
            {
                return false;
            }
        }
        else
        {
            int comparison = CompareMagnitude(term, exactSum);
            if (comparison >= 0)
            {
                if (!SubtractMagnitudeInPlace(term, exactSum))
                {
                    return false;
                }
            }
            else
            {
                if (!SubtractMagnitude(exactSum, term, term))
                {
                    return false;
                }
            }
        }

        return AddMagnitude(total, term);
    }

    internal static bool TryMultiply(
        ReadOnlySpan<ulong> left,
        ReadOnlySpan<ulong> right,
        Span<ulong> product)
    {
        if (product.Length == 0 || left.Length == 0 || right.Length == 0
            || left.Overlaps(product) || right.Overlaps(product))
        {
            return false;
        }

        int leftLength = GetEffectiveLength(left);
        int rightLength = GetEffectiveLength(right);
        product.Clear();
        if (leftLength == 0 || rightLength == 0)
        {
            return true;
        }

        for (int i = 0; i < leftLength; i++)
        {
            UInt128 carry = 0;
            for (int j = 0; j < rightLength; j++)
            {
                int index = i + j;
                if (index >= product.Length)
                {
                    return false;
                }

                UInt128 current = (UInt128)left[i] * right[j] + product[index] + carry;
                product[index] = (ulong)current;
                carry = current >> 64;
            }

            int carryIndex = i + rightLength;
            while (carry != 0)
            {
                if (carryIndex >= product.Length)
                {
                    return false;
                }

                UInt128 current = (UInt128)product[carryIndex] + carry;
                product[carryIndex] = (ulong)current;
                carry = current >> 64;
                carryIndex++;
            }
        }

        return true;
    }

    internal static bool TryMultiplyByUInt64(
        ReadOnlySpan<ulong> value,
        ulong multiplier,
        Span<ulong> product)
    {
        if (value.Length == 0 || product.Length == 0 || value.Overlaps(product))
        {
            return false;
        }

        int valueLength = GetEffectiveLength(value);
        if (multiplier != 0 && valueLength > product.Length)
        {
            return false;
        }

        product.Clear();
        if (multiplier == 0 || valueLength == 0)
        {
            return true;
        }

        UInt128 carry = 0;
        for (int i = 0; i < valueLength; i++)
        {
            UInt128 current = (UInt128)value[i] * multiplier + carry;
            product[i] = (ulong)current;
            carry = current >> 64;
        }

        if (carry != 0)
        {
            if (valueLength >= product.Length)
            {
                return false;
            }

            product[valueLength] = (ulong)carry;
        }

        return true;
    }

    internal static bool TrySubtract(
        ReadOnlySpan<ulong> minuend,
        ReadOnlySpan<ulong> subtrahend,
        Span<ulong> difference)
    {
        if (minuend.Length != subtrahend.Length || difference.Length < minuend.Length
            || HasPartialOverlap(minuend, difference)
            || HasPartialOverlap(subtrahend, difference)
            || CompareMagnitude(minuend, subtrahend) < 0)
        {
            return false;
        }

        ulong borrow = 0;
        for (int i = 0; i < minuend.Length; i++)
        {
            ulong current = minuend[i];
            ulong partial = current - subtrahend[i];
            bool firstBorrow = current < subtrahend[i];
            ulong result = partial - borrow;
            bool secondBorrow = partial < borrow;
            difference[i] = result;
            borrow = firstBorrow || secondBorrow ? 1UL : 0UL;
        }

        return borrow == 0;
    }

    internal static int CompareMagnitude(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right)
    {
        int length = Math.Max(left.Length, right.Length);
        for (int i = length - 1; i >= 0; i--)
        {
            ulong leftLimb = i < left.Length ? left[i] : 0;
            ulong rightLimb = i < right.Length ? right[i] : 0;
            if (leftLimb != rightLimb)
            {
                return leftLimb > rightLimb ? 1 : -1;
            }
        }

        return 0;
    }

    internal static bool IsZero(ReadOnlySpan<ulong> value)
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

    internal static bool TryRoundRationalToDouble(
        ReadOnlySpan<ulong> numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace,
        out double result)
    {
        result = 0;
        if (denominator == 0
            || unitScaleDown < 0
            || unitScaleDown > MaximumRationalUnitScaleDown
            || numerator.Length > MomentLimbCount
            || workspace.Length < MomentLimbCount
            || numerator.Overlaps(workspace))
        {
            return false;
        }

        if (IsZero(numerator))
        {
            return true;
        }

        ulong lower = FindRationalFloor(numerator, denominator, unitScaleDown, workspace);
        if (lower == MaximumFiniteBits)
        {
            int overflowMidpointComparison = CompareRationalWithOverflowMidpoint(numerator, denominator, unitScaleDown, workspace);
            if (overflowMidpointComparison >= 0)
            {
                return false;
            }

            result = BitConverter.Int64BitsToDouble(unchecked((long)MaximumFiniteBits));
            return true;
        }

        int midpointComparison = CompareRationalWithUpperMidpoint(lower, numerator, denominator, unitScaleDown, workspace);
        bool roundsUp = midpointComparison > 0 || (midpointComparison == 0 && (lower & 1) != 0);
        ulong rounded = roundsUp ? lower + 1 : lower;
        result = BitConverter.Int64BitsToDouble(unchecked((long)rounded));
        return double.IsFinite(result);
    }

    internal static bool TryRoundSignedRationalToDouble(
        ReadOnlySpan<ulong> numeratorMagnitude,
        int sign,
        ReadOnlySpan<ulong> denominator,
        Span<ulong> workspace,
        out double result,
        out bool nonzeroUnderflow)
    {
        result = 0;
        nonzeroUnderflow = false;
        if (sign is < -1 or > 1
            || numeratorMagnitude.Length == 0
            || numeratorMagnitude.Length > MomentLimbCount
            || denominator.Length == 0
            || denominator.Length > MomentLimbCount
            || workspace.Length < RationalConversionWorkspaceLimbCount
            || IsZero(denominator)
            || numeratorMagnitude.Overlaps(workspace)
            || denominator.Overlaps(workspace))
        {
            return false;
        }

        bool numeratorIsZero = IsZero(numeratorMagnitude);
        if (sign == 0)
        {
            return numeratorIsZero;
        }

        if (numeratorIsZero)
        {
            return false;
        }

        Span<ulong> productWorkspace = workspace[..RationalConversionWorkspaceLimbCount];
        if (!TryFindSignedRationalFloor(numeratorMagnitude, denominator, productWorkspace, out ulong lower))
        {
            return false;
        }

        ulong rounded;
        if (lower == MaximumFiniteBits)
        {
            if (!TryCompareRationalWithMidpoint(
                    numeratorMagnitude,
                    denominator,
                    MaximumFiniteBits,
                    overflow: true,
                    productWorkspace,
                    out int overflowComparison)
                || overflowComparison >= 0)
            {
                return false;
            }

            rounded = MaximumFiniteBits;
        }
        else
        {
            if (!TryCompareRationalWithMidpoint(
                    numeratorMagnitude,
                    denominator,
                    lower,
                    overflow: false,
                    productWorkspace,
                    out int midpointComparison))
            {
                return false;
            }

            bool roundsUp = midpointComparison > 0 || (midpointComparison == 0 && (lower & 1) != 0);
            rounded = roundsUp ? lower + 1 : lower;
        }

        nonzeroUnderflow = rounded == 0;
        ulong resultBits = rounded | (sign < 0 ? 1UL << 63 : 0);
        result = BitConverter.Int64BitsToDouble(unchecked((long)resultBits));
        return double.IsFinite(result);
    }

    internal static bool TryRoundSquareRootRatioToDouble(
        ReadOnlySpan<ulong> numerator,
        ulong denominator,
        Span<ulong> workspace,
        out double result)
    {
        result = 0;
        if (denominator == 0
            || numerator.Length > MomentLimbCount
            || workspace.Length < MomentLimbCount
            || numerator.Overlaps(workspace))
        {
            return false;
        }

        if (IsZero(numerator))
        {
            return true;
        }

        ulong lower = FindSquareRootFloor(numerator, denominator, workspace);
        int midpointComparison = CompareSquareRootWithUpperMidpoint(lower, numerator, denominator, workspace);
        bool roundsUp = midpointComparison > 0 || (midpointComparison == 0 && (lower & 1) != 0);

        if (lower == MaximumFiniteBits)
        {
            midpointComparison = CompareSquareRootWithOverflowMidpoint(numerator, denominator, workspace);
            if (midpointComparison >= 0)
            {
                return false;
            }

            result = BitConverter.Int64BitsToDouble(unchecked((long)MaximumFiniteBits));
            return true;
        }

        ulong rounded = roundsUp ? lower + 1 : lower;
        result = BitConverter.Int64BitsToDouble(unchecked((long)rounded));
        return double.IsFinite(result);
    }

    private static ulong FindRationalFloor(
        ReadOnlySpan<ulong> numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            if (CompareRationalCandidate(candidate, numerator, denominator, unitScaleDown, workspace) <= 0)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        return lower;
    }

    private static bool TryFindSignedRationalFloor(
        ReadOnlySpan<ulong> numerator,
        ReadOnlySpan<ulong> denominator,
        Span<ulong> workspace,
        out ulong floor)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            if (!TryCompareRationalWithBinary64(numerator, denominator, candidate, workspace, out int comparison))
            {
                floor = 0;
                return false;
            }

            if (comparison >= 0)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        floor = lower;
        return true;
    }

    private static bool TryCompareRationalWithBinary64(
        ReadOnlySpan<ulong> numerator,
        ReadOnlySpan<ulong> denominator,
        ulong bits,
        Span<ulong> workspace,
        out int comparison)
    {
        GetComponents(BitConverter.Int64BitsToDouble(unchecked((long)bits)), out ulong significand, out int shift, out _);
        return TryCompareRationalWithDyadic(
            numerator,
            denominator,
            significand,
            shift - 1_074,
            workspace,
            out comparison);
    }

    private static bool TryCompareRationalWithMidpoint(
        ReadOnlySpan<ulong> numerator,
        ReadOnlySpan<ulong> denominator,
        ulong lowerBits,
        bool overflow,
        Span<ulong> workspace,
        out int comparison)
    {
        GetMidpointComponents(lowerBits, out ulong significand, out int shift, overflow);
        return TryCompareRationalWithDyadic(
            numerator,
            denominator,
            significand,
            shift - 1_075,
            workspace,
            out comparison);
    }

    private static bool TryCompareRationalWithDyadic(
        ReadOnlySpan<ulong> numerator,
        ReadOnlySpan<ulong> denominator,
        ulong significand,
        int binaryExponent,
        Span<ulong> workspace,
        out int comparison)
    {
        if (significand == 0)
        {
            workspace.Clear();
            comparison = IsZero(numerator) ? 0 : 1;
            return true;
        }

        if (!TryMultiplyByUInt64(denominator, significand, workspace))
        {
            comparison = 0;
            return false;
        }

        comparison = binaryExponent >= 0
            ? CompareShiftedMagnitude(numerator, 0, workspace, binaryExponent)
            : CompareShiftedMagnitude(numerator, -binaryExponent, workspace, 0);
        return true;
    }

    private static int CompareShiftedMagnitude(
        ReadOnlySpan<ulong> left,
        int leftShift,
        ReadOnlySpan<ulong> right,
        int rightShift)
    {
        int leftBitLength = GetBitLength(left) + leftShift;
        int rightBitLength = GetBitLength(right) + rightShift;
        if (leftBitLength != rightBitLength)
        {
            return leftBitLength > rightBitLength ? 1 : -1;
        }

        int wordCount = (leftBitLength + 63) / 64;
        for (int index = wordCount - 1; index >= 0; index--)
        {
            ulong leftWord = GetShiftedWord(left, leftShift, index);
            ulong rightWord = GetShiftedWord(right, rightShift, index);
            if (leftWord != rightWord)
            {
                return leftWord > rightWord ? 1 : -1;
            }
        }

        return 0;
    }

    private static ulong GetShiftedWord(ReadOnlySpan<ulong> value, int shift, int destinationIndex)
    {
        int wordOffset = shift / 64;
        int bitOffset = shift % 64;
        int sourceIndex = destinationIndex - wordOffset;
        ulong word = sourceIndex >= 0 && sourceIndex < value.Length
            ? value[sourceIndex] << bitOffset
            : 0;
        if (bitOffset != 0 && sourceIndex > 0 && sourceIndex - 1 < value.Length)
        {
            word |= value[sourceIndex - 1] >> (64 - bitOffset);
        }

        return word;
    }

    private static ulong FindSquareRootFloor(ReadOnlySpan<ulong> numerator, ulong denominator, Span<ulong> workspace)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            if (CompareSquareCandidate(candidate, numerator, denominator, workspace) <= 0)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        return lower;
    }

    private static int CompareRationalCandidate(
        ulong bits,
        ReadOnlySpan<ulong> numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace)
    {
        GetComponents(BitConverter.Int64BitsToDouble(unchecked((long)bits)), out ulong significand, out int shift, out _);
        Span<ulong> words = stackalloc ulong[3];
        MultiplyUInt128ByUInt64(denominator, significand, words);
        if (!SetShiftedWords(workspace, words, unitScaleDown + shift))
        {
            return 1;
        }

        return CompareMagnitude(workspace, numerator);
    }

    private static int CompareRationalWithUpperMidpoint(
        ulong lowerBits,
        ReadOnlySpan<ulong> numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace)
    {
        GetMidpointComponents(lowerBits, out ulong significand, out int shift);
        Span<ulong> words = stackalloc ulong[3];
        MultiplyUInt128ByUInt64(denominator, significand, words);
        int midpointShift = unitScaleDown + shift - 1;
        if (midpointShift >= 0)
        {
            if (!SetShiftedWords(workspace, words, midpointShift))
            {
                return -1;
            }

            return CompareMagnitude(numerator, workspace);
        }

        if (!SetShiftedWords(workspace, words, shift))
        {
            return -1;
        }

        return CompareMagnitude(numerator, workspace, 1);
    }

    private static int CompareRationalWithOverflowMidpoint(
        ReadOnlySpan<ulong> numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace)
    {
        GetMidpointComponents(MaximumFiniteBits, out ulong significand, out int shift, overflow: true);
        Span<ulong> words = stackalloc ulong[3];
        MultiplyUInt128ByUInt64(denominator, significand, words);
        int midpointShift = unitScaleDown + shift - 1;
        if (midpointShift >= 0)
        {
            if (!SetShiftedWords(workspace, words, midpointShift))
            {
                return -1;
            }

            return CompareMagnitude(numerator, workspace);
        }

        if (!SetShiftedWords(workspace, words, shift))
        {
            return -1;
        }

        return CompareMagnitude(numerator, workspace, 1);
    }

    private static int CompareSquareCandidate(
        ulong bits,
        ReadOnlySpan<ulong> numerator,
        ulong denominator,
        Span<ulong> workspace)
    {
        GetComponents(BitConverter.Int64BitsToDouble(unchecked((long)bits)), out ulong significand, out int shift, out _);
        if (!SetSquareTimesDenominator(workspace, significand, shift, denominator))
        {
            return 1;
        }

        return CompareMagnitude(workspace, numerator);
    }

    private static int CompareSquareRootWithUpperMidpoint(
        ulong lowerBits,
        ReadOnlySpan<ulong> numerator,
        ulong denominator,
        Span<ulong> workspace)
    {
        GetMidpointComponents(lowerBits, out ulong significand, out int shift);
        bool quarteredShift = shift >= 1;
        if (!SetSquareTimesDenominator(workspace, significand, shift, denominator, midpoint: quarteredShift))
        {
            return -1;
        }

        return quarteredShift
            ? CompareMagnitude(numerator, workspace)
            : CompareMagnitude(numerator, workspace, 2);
    }

    private static int CompareSquareRootWithOverflowMidpoint(
        ReadOnlySpan<ulong> numerator,
        ulong denominator,
        Span<ulong> workspace)
    {
        GetMidpointComponents(MaximumFiniteBits, out ulong significand, out int shift, overflow: true);
        if (!SetSquareTimesDenominator(workspace, significand, shift, denominator, midpoint: true))
        {
            return -1;
        }

        return CompareMagnitude(numerator, workspace);
    }

    private static bool SetSquareTimesDenominator(
        Span<ulong> destination,
        ulong significand,
        int shift,
        ulong denominator,
        bool midpoint = false)
    {
        UInt128 square = (UInt128)significand * significand;
        Span<ulong> words = stackalloc ulong[3];
        MultiplyUInt128ByUInt64(square, denominator, words);
        return SetShiftedWords(destination, words, (shift * 2) - (midpoint ? 2 : 0));
    }

    private static void MultiplyUInt128ByUInt64(UInt128 value, ulong multiplier, Span<ulong> product)
    {
        ulong low = (ulong)value;
        ulong high = (ulong)(value >> 64);
        UInt128 lowProduct = (UInt128)low * multiplier;
        UInt128 highProduct = (UInt128)high * multiplier;
        ulong middle = (ulong)(lowProduct >> 64) + (ulong)highProduct;
        ulong carry = middle < (ulong)(lowProduct >> 64) ? 1UL : 0UL;
        product[0] = (ulong)lowProduct;
        product[1] = middle;
        product[2] = (ulong)(highProduct >> 64) + carry;
    }

    private static void GetMidpointComponents(ulong lowerBits, out ulong significand, out int shift, bool overflow = false)
    {
        GetComponents(BitConverter.Int64BitsToDouble(unchecked((long)lowerBits)), out ulong lowerSignificand, out int lowerShift, out _);
        ulong upperBits = overflow ? 0x7ff0_0000_0000_0000 : lowerBits + 1;
        ulong upperSignificand;
        int upperShift;
        if (overflow)
        {
            upperSignificand = HiddenBit;
            upperShift = 2_046;
        }
        else
        {
            GetComponents(BitConverter.Int64BitsToDouble(unchecked((long)upperBits)), out upperSignificand, out upperShift, out _);
        }

        shift = Math.Min(lowerShift, upperShift);
        significand = (lowerSignificand << (lowerShift - shift)) + (upperSignificand << (upperShift - shift));
    }

    private static void GetComponents(double value, out ulong significand, out int shift, out int sign)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        ulong exponent = (bits >> 52) & 0x7ff;
        significand = bits & SignificandMask;
        if (exponent == 0)
        {
            shift = 0;
        }
        else
        {
            significand |= HiddenBit;
            shift = (int)exponent - 1;
        }

        sign = significand == 0 ? 0 : (bits >> 63) == 0 ? 1 : -1;
    }

    private static bool SetShiftedWords(Span<ulong> destination, ReadOnlySpan<ulong> words, int shift)
    {
        destination.Clear();
        if (shift < 0)
        {
            return false;
        }

        int wordOffset = shift / 64;
        int bitOffset = shift % 64;
        for (int i = 0; i < words.Length; i++)
        {
            ulong word = words[i];
            if (word == 0)
            {
                continue;
            }

            int index = wordOffset + i;
            if (index >= destination.Length)
            {
                return false;
            }

            destination[index] |= word << bitOffset;
            if (bitOffset != 0)
            {
                ulong high = word >> (64 - bitOffset);
                if (high != 0)
                {
                    if (index + 1 >= destination.Length)
                    {
                        return false;
                    }

                    destination[index + 1] |= high;
                }
            }
        }

        return true;
    }

    internal static bool TryShiftLeft(
        ReadOnlySpan<ulong> source,
        int shift,
        Span<ulong> destination)
    {
        if (source.Length == 0
            || source.Length > SumLimbCount
            || shift < 0
            || shift > 2_148
            || destination.Length < MomentLimbCount
            || source.Overlaps(destination))
        {
            return false;
        }

        int bitLength = GetBitLength(source);
        if (bitLength != 0 && bitLength + shift > destination.Length * 64)
        {
            return false;
        }

        destination.Clear();
        int wordOffset = shift / 64;
        int bitOffset = shift % 64;
        for (int i = 0; i < source.Length; i++)
        {
            ulong word = source[i];
            if (word == 0)
            {
                continue;
            }

            int index = wordOffset + i;
            destination[index] |= word << bitOffset;
            if (bitOffset != 0)
            {
                ulong spill = word >> (64 - bitOffset);
                if (spill != 0)
                {
                    destination[index + 1] |= spill;
                }
            }
        }

        return true;
    }

    private static bool AddShiftedWords(Span<ulong> destination, ReadOnlySpan<ulong> words, int shift)
    {
        if (shift < 0)
        {
            return false;
        }

        int wordOffset = shift / 64;
        int bitOffset = shift % 64;
        int wordCount = words.Length + (bitOffset == 0 ? 0 : 1);
        ulong carry = 0;
        for (int i = 0; i < wordCount; i++)
        {
            ulong addend = 0;
            int source = i;
            if (source < words.Length)
            {
                addend |= words[source] << bitOffset;
            }

            if (bitOffset != 0 && source > 0 && source - 1 < words.Length)
            {
                addend |= words[source - 1] >> (64 - bitOffset);
            }

            int index = wordOffset + i;
            if (index >= destination.Length)
            {
                return addend == 0 && carry == 0;
            }

            ulong current = destination[index];
            ulong partial = current + addend;
            bool firstCarry = partial < current;
            ulong sum = partial + carry;
            bool secondCarry = sum < partial;
            destination[index] = sum;
            carry = firstCarry || secondCarry ? 1UL : 0UL;
        }

        int carryIndex = wordOffset + wordCount;
        while (carry != 0)
        {
            if (carryIndex >= destination.Length)
            {
                return false;
            }

            ulong current = destination[carryIndex];
            destination[carryIndex] = current + 1;
            carry = destination[carryIndex] == 0 ? 1UL : 0UL;
            carryIndex++;
        }

        return true;
    }

    private static bool AddMagnitude(Span<ulong> destination, ReadOnlySpan<ulong> addend)
    {
        ulong carry = 0;
        for (int i = 0; i < destination.Length; i++)
        {
            ulong value = i < addend.Length ? addend[i] : 0;
            ulong current = destination[i];
            ulong partial = current + value;
            bool firstCarry = partial < current;
            ulong sum = partial + carry;
            bool secondCarry = sum < partial;
            destination[i] = sum;
            carry = firstCarry || secondCarry ? 1UL : 0UL;
        }

        return carry == 0;
    }

    private static bool SubtractMagnitudeInPlace(Span<ulong> destination, ReadOnlySpan<ulong> subtrahend)
    {
        ulong borrow = 0;
        for (int i = 0; i < destination.Length; i++)
        {
            ulong value = i < subtrahend.Length ? subtrahend[i] : 0;
            ulong current = destination[i];
            ulong partial = current - value;
            bool firstBorrow = current < value;
            ulong difference = partial - borrow;
            bool secondBorrow = partial < borrow;
            destination[i] = difference;
            borrow = firstBorrow || secondBorrow ? 1UL : 0UL;
        }

        return borrow == 0;
    }

    private static bool SubtractMagnitude(
        ReadOnlySpan<ulong> minuend,
        ReadOnlySpan<ulong> subtrahend,
        Span<ulong> difference)
    {
        ulong borrow = 0;
        for (int i = 0; i < difference.Length; i++)
        {
            ulong left = i < minuend.Length ? minuend[i] : 0;
            ulong right = i < subtrahend.Length ? subtrahend[i] : 0;
            ulong partial = left - right;
            bool firstBorrow = left < right;
            ulong result = partial - borrow;
            bool secondBorrow = partial < borrow;
            difference[i] = result;
            borrow = firstBorrow || secondBorrow ? 1UL : 0UL;
        }

        return borrow == 0;
    }

    private static bool CopyMagnitude(ReadOnlySpan<ulong> source, Span<ulong> destination)
    {
        destination.Clear();
        if (source.Length > destination.Length)
        {
            return false;
        }

        source.CopyTo(destination);
        return true;
    }

    private static int CompareMagnitude(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right, int leftShift)
    {
        int length = Math.Max(left.Length, right.Length);
        int leftBitLength = GetBitLength(left) + leftShift;
        int rightBitLength = GetBitLength(right);
        if (leftBitLength != rightBitLength)
        {
            return leftBitLength > rightBitLength ? 1 : -1;
        }

        int wordOffset = leftShift / 64;
        int bitOffset = leftShift % 64;
        for (int i = Math.Max(length, (leftBitLength + 63) / 64) - 1; i >= 0; i--)
        {
            ulong shifted = 0;
            int sourceIndex = i - wordOffset;
            if (sourceIndex >= 0 && sourceIndex < left.Length)
            {
                shifted |= left[sourceIndex] << bitOffset;
            }

            if (bitOffset != 0 && sourceIndex > 0 && sourceIndex - 1 < left.Length)
            {
                shifted |= left[sourceIndex - 1] >> (64 - bitOffset);
            }

            ulong rightLimb = i < right.Length ? right[i] : 0;
            if (shifted != rightLimb)
            {
                return shifted > rightLimb ? 1 : -1;
            }
        }

        return 0;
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

    private static int GetEffectiveLength(ReadOnlySpan<ulong> value)
    {
        int length = value.Length;
        while (length > 0 && value[length - 1] == 0)
        {
            length--;
        }

        return length;
    }

    private static bool HasPartialOverlap(ReadOnlySpan<ulong> source, Span<ulong> destination)
    {
        return source.Overlaps(destination, out int offset) && offset != 0;
    }

}
