using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.2 coefficient-permutation evidence. The expected source-index tables for N = 1..12 are written
// as literals derived from the specification (Shift reads (j + ceil(N/2)) mod N, InverseShift reads
// (j + floor(N/2)) mod N) and are not produced by the production branch arithmetic.
public sealed class FourierShiftTests
{
    private static FourierShift _shift = new FourierShift();

    private static FourierFrequencyUtility _utility = new FourierFrequencyUtility();

    [Fact]
    public void Shift_MatchesLiteralSourceTablesForLengthsOneThroughTwelve()
    {
        foreach (int length in SmallLengths())
        {
            Complex[] input = TaggedInput(length);
            FourierShiftResult result = _shift.Shift(input, new NumericContext()).Value;
            Assert.Equal(length, result.Length);
            int[] expected = ExpectedShiftSources(length);
            for (int position = 0; position < length; position++)
            {
                AssertCoefficientTag(result.Coefficient[position], expected[position]);
            }
        }
    }

    [Fact]
    public void InverseShift_MatchesLiteralSourceTablesForLengthsOneThroughTwelve()
    {
        foreach (int length in SmallLengths())
        {
            Complex[] input = TaggedInput(length);
            FourierShiftResult result = _shift.InverseShift(input, new NumericContext()).Value;
            Assert.Equal(length, result.Length);
            int[] expected = ExpectedInverseShiftSources(length);
            for (int position = 0; position < length; position++)
            {
                AssertCoefficientTag(result.Coefficient[position], expected[position]);
            }
        }
    }

    // F22: no SourceIndex array is published, so the coordinate helpers are asserted to agree with
    // the permutation the operation actually performs, for odd and even lengths.
    [Fact]
    public void CoordinateHelpersAgreeWithThePermutationPerformed()
    {
        foreach (int length in SmallLengths())
        {
            Complex[] input = TaggedInput(length);
            FourierShiftResult result = _shift.Shift(input, new NumericContext()).Value;
            for (int position = 0; position < length; position++)
            {
                AssertCoefficientTag(result.Coefficient[position], _utility.OriginalIndexAtShiftedPosition(position, length));
            }

            foreach (int originalIndex in Indices(length))
            {
                int position = _utility.ShiftedPositionOfOriginalIndex(originalIndex, length);
                AssertCoefficientTag(result.Coefficient[position], originalIndex);
            }
        }
    }

    [Fact]
    public void CoordinateHelpersAreExactInverses()
    {
        foreach (int length in SmallLengths())
        {
            foreach (int position in Indices(length))
            {
                int original = _utility.OriginalIndexAtShiftedPosition(position, length);
                Assert.Equal(position, _utility.ShiftedPositionOfOriginalIndex(original, length));
                Assert.True(original >= 0 && original < length, "Partner indices stay inside the transform length.");
            }
        }
    }

    [Fact]
    public void ShiftAndInverseShiftComposeToBitwiseIdentity()
    {
        foreach (int length in SmallLengths())
        {
            Complex[] input = TaggedInput(length);

            FourierShiftResult forward = _shift.Shift(input, new NumericContext()).Value;
            Complex[] restored = _shift.InverseShift(forward.Coefficient.AsSpan(), new NumericContext()).Value.Coefficient.ToArray();
            AssertRestoredBitwise(input, restored);

            FourierShiftResult inverseFirst = _shift.InverseShift(input, new NumericContext()).Value;
            Complex[] restoredSecond = _shift.Shift(inverseFirst.Coefficient.AsSpan(), new NumericContext()).Value.Coefficient.ToArray();
            AssertRestoredBitwise(input, restoredSecond);
        }
    }

    // For even lengths h = ceil(N/2) = N/2, so Shift is its own inverse.
    [Fact]
    public void ShiftIsItsOwnInverseForEvenLengths()
    {
        int[] evenLengths = [2, 4, 6, 8, 10, 12];
        foreach (int length in evenLengths)
        {
            Complex[] input = TaggedInput(length);
            FourierShiftResult once = _shift.Shift(input, new NumericContext()).Value;
            Complex[] twice = _shift.Shift(once.Coefficient.AsSpan(), new NumericContext()).Value.Coefficient.ToArray();
            AssertRestoredBitwise(input, twice);
        }
    }

    [Fact]
    public void CoefficientBitsArePreservedIncludingSignedZeroAndExtremes()
    {
        double[] values = [
            -0d, 0d, 5e-324d, -5e-324d, 1.7976931348623157e308d, -1.7976931348623157e308d, 1d, -1d,
        ];
        Complex[] input = new Complex[values.Length];
        for (int bin = 0; bin < values.Length; bin++)
        {
            input[bin] = new Complex(values[bin], -values[bin]);
        }

        FourierShiftResult result = _shift.Shift(input, new NumericContext()).Value;
        int[] expected = ExpectedShiftSources(values.Length);
        for (int position = 0; position < values.Length; position++)
        {
            Complex moved = result.Coefficient[position];
            Complex original = input[expected[position]];
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(moved.Real), System.BitConverter.DoubleToInt64Bits(original.Real));
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(moved.Imaginary), System.BitConverter.DoubleToInt64Bits(original.Imaginary));
        }
    }

    [Fact]
    public void CallerInputIsNotModified()
    {
        Complex[] input = TaggedInput(8);
        Complex[] before = input.ToArray();

        FourierShiftResult result = _shift.Shift(input, new NumericContext()).Value;
        for (int bin = 0; bin < input.Length; bin++)
        {
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(input[bin].Real), System.BitConverter.DoubleToInt64Bits(before[bin].Real));
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(input[bin].Imaginary), System.BitConverter.DoubleToInt64Bits(before[bin].Imaginary));
        }

        Assert.Equal(8, result.Length);
    }

    // F42: ShiftAmount is the applied source-index offset, which is ceil(N/2) for Shift and
    // floor(N/2) for InverseShift. Both tables are hand-derived from those definitions.
    [Fact]
    public void ShiftResultMetadataMatchesLengthAndDirection()
    {
        int[] lengths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        int[] expectedForwardOffset = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6];
        int[] expectedInverseOffset = [0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6];
        FourierShiftDirection[] expectedDirection = [
            FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift,
            FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift,
            FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift, FourierShiftDirection.Shift,
        ];

        for (int entry = 0; entry < lengths.Length; entry++)
        {
            int length = lengths[entry];
            FourierShiftResult forward = _shift.Shift(TaggedInput(length), new NumericContext()).Value;
            FourierShiftResult inverse = _shift.InverseShift(TaggedInput(length), new NumericContext()).Value;

            Assert.Equal(length, forward.Length);
            Assert.Equal(length, forward.Coefficient.Length);
            Assert.Equal(FourierShiftDirection.Shift, forward.Direction);
            Assert.Equal(expectedForwardOffset[entry], forward.ShiftAmount);

            Assert.Equal(length, inverse.Length);
            Assert.Equal(length, inverse.Coefficient.Length);
            Assert.Equal(FourierShiftDirection.InverseShift, inverse.Direction);
            Assert.Equal(expectedInverseOffset[entry], inverse.ShiftAmount);
        }

        // The literal fixtures required by the T6.2-R1 contract.
        Assert.Equal(4, _shift.Shift(TaggedInput(7), new NumericContext()).Value.ShiftAmount);
        Assert.Equal(3, _shift.InverseShift(TaggedInput(7), new NumericContext()).Value.ShiftAmount);
        Assert.Equal(4, _shift.Shift(TaggedInput(8), new NumericContext()).Value.ShiftAmount);
        Assert.Equal(4, _shift.InverseShift(TaggedInput(8), new NumericContext()).Value.ShiftAmount);
        Assert.Equal(1, _shift.Shift(TaggedInput(1), new NumericContext()).Value.ShiftAmount);
        Assert.Equal(0, _shift.InverseShift(TaggedInput(1), new NumericContext()).Value.ShiftAmount);
    }

    // Coordinates follow coefficients, not positions: after Shift, position j holds the bin whose
    // signed coordinate is the j-th entry of the shifted axis.
    [Fact]
    public void ShiftedAxisLabelsFollowSignedCoordinates()
    {
        int[] shiftedSignedForEight = [-4, -3, -2, -1, 0, 1, 2, 3];
        int[] shiftedBinsForEight = [4, 5, 6, 7, 0, 1, 2, 3];
        Complex[] eight = TaggedInput(8);
        FourierShiftResult shiftedEight = _shift.Shift(eight, new NumericContext()).Value;
        for (int position = 0; position < 8; position++)
        {
            AssertCoefficientTag(shiftedEight.Coefficient[position], shiftedBinsForEight[position]);
            Assert.Equal(shiftedSignedForEight[position], _utility.SignedIndex(shiftedBinsForEight[position], 8));
        }

        int[] shiftedSignedForSeven = [-3, -2, -1, 0, 1, 2, 3];
        int[] shiftedBinsForSeven = [4, 5, 6, 0, 1, 2, 3];
        Complex[] seven = TaggedInput(7);
        FourierShiftResult shiftedSeven = _shift.Shift(seven, new NumericContext()).Value;
        for (int position = 0; position < 7; position++)
        {
            AssertCoefficientTag(shiftedSeven.Coefficient[position], shiftedBinsForSeven[position]);
            Assert.Equal(shiftedSignedForSeven[position], _utility.SignedIndex(shiftedBinsForSeven[position], 7));
        }
    }

    [Fact]
    public void EmptyInputIsRejected()
    {
        NumericResult<FourierShiftResult> result = _shift.Shift(new Complex[0], new NumericContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.EmptyInput, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierShiftResult? value));
        Assert.Null(value);

        NumericResult<FourierShiftResult> inverse = _shift.InverseShift(new Complex[0], new NumericContext());
        Assert.False(inverse.IsSuccess);
        Assert.Equal(FourierErrorCodes.EmptyInput, inverse.ErrorCode);
    }

    // F44: the input parameter is a ReadOnlySpan<Complex>, which cannot carry a distinct null-array
    // state, so the argument rejections are the null context and the empty view.
    [Fact]
    public void NullContextIsRejectedBeforeAnyWork()
    {
        Complex[] input = TaggedInput(8);
        Assert.Throws<ArgumentNullException>(() => _shift.Shift(input, null!));
        Assert.Throws<ArgumentNullException>(() => _shift.InverseShift(input, null!));
    }

    [Fact]
    public void NonFiniteCoefficientIsRejectedWithoutPartialResult()
    {
        Complex[] input = TaggedInput(8);
        input[2] = new Complex(double.NaN, 1d);

        NumericResult<FourierShiftResult> result = _shift.Shift(input, new NumericContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteInput, result.ErrorCode);
        Assert.Contains("bin 2", result.ErrorMessage);
        Assert.False(result.TryGetValue(out FourierShiftResult? value));
        Assert.Null(value);

        Complex[] inverseInput = TaggedInput(8);
        inverseInput[5] = new Complex(1d, double.PositiveInfinity);
        NumericResult<FourierShiftResult> inverse = _shift.InverseShift(inverseInput, new NumericContext());
        Assert.False(inverse.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteInput, inverse.ErrorCode);
        Assert.Contains("bin 5", inverse.ErrorMessage);
    }

    [Fact]
    public void CoordinateHelpersRejectUnsupportedLengths()
    {
        int limit = FourierTransform.MaxSupportedTransformLength;
        Assert.Throws<ArgumentOutOfRangeException>(() => _utility.OriginalIndexAtShiftedPosition(0, limit + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => _utility.ShiftedPositionOfOriginalIndex(limit, limit + 1));
    }

    [Fact]
    public void CoordinateHelpersAreOverflowSafeAtMaxSupportedLength()
    {
        int limit = FourierTransform.MaxSupportedTransformLength;
        int half = limit / 2;
        int[] boundaryPositions = [0, 1, half - 1, half, limit - 1];
        foreach (int position in boundaryPositions)
        {
            int original = _utility.OriginalIndexAtShiftedPosition(position, limit);
            long expectedOriginal = ((long)position + (long)half) % (long)limit;
            Assert.Equal((int)expectedOriginal, original);

            int back = _utility.ShiftedPositionOfOriginalIndex(original, limit);
            Assert.Equal(position, back);
        }
    }

    // F44: T6.1 coefficients are consumed directly through ImmutableArray<Complex>.AsSpan(), so no
    // caller-side full-array copy is needed to compose the two milestones.
    [Fact]
    public void T6PointOneCoefficientsComposeDirectlyThroughASpan()
    {
        Complex[] signal = [new Complex(1d, 0d), new Complex(2d, 1d), new Complex(-3d, 2d), new Complex(0.5d, -1.25d)];
        NumericResult<FourierTransformResult> forward = new FourierTransform().Forward(signal, FourierNormalization.None, new NumericContext());
        Assert.True(forward.IsSuccess);
        FourierTransformResult coefficients = forward.Value;

        NumericResult<FourierShiftResult> shifted = _shift.Shift(coefficients.Coefficient.AsSpan(), new NumericContext());
        Assert.True(shifted.IsSuccess);
        FourierShiftResult shiftResult = shifted.Value;
        Assert.Equal(4, shiftResult.Length);
        Assert.Equal(2, shiftResult.ShiftAmount);
        Assert.Equal(FourierShiftDirection.Shift, shiftResult.Direction);

        int[] expectedSources = ExpectedShiftSources(4);
        for (int position = 0; position < 4; position++)
        {
            Complex moved = shiftResult.Coefficient[position];
            Complex original = coefficients.Coefficient[expectedSources[position]];
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(moved.Real), System.BitConverter.DoubleToInt64Bits(original.Real));
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(moved.Imaginary), System.BitConverter.DoubleToInt64Bits(original.Imaginary));
        }

        // The published result is independently owned: mutating the caller's array afterwards cannot
        // change any coefficient bit.
        long[] realBitsBefore = new long[4];
        long[] imaginaryBitsBefore = new long[4];
        for (int position = 0; position < 4; position++)
        {
            realBitsBefore[position] = System.BitConverter.DoubleToInt64Bits(shiftResult.Coefficient[position].Real);
            imaginaryBitsBefore[position] = System.BitConverter.DoubleToInt64Bits(shiftResult.Coefficient[position].Imaginary);
        }

        for (int bin = 0; bin < signal.Length; bin++)
        {
            signal[bin] = new Complex(99d, 99d);
        }

        for (int position = 0; position < 4; position++)
        {
            Assert.Equal(realBitsBefore[position], System.BitConverter.DoubleToInt64Bits(shiftResult.Coefficient[position].Real));
            Assert.Equal(imaginaryBitsBefore[position], System.BitConverter.DoubleToInt64Bits(shiftResult.Coefficient[position].Imaginary));
        }
    }

    private static int[] SmallLengths()
    {
        return [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    }

    private static int[] Indices(int length)
    {
        int[] indices = new int[length];
        for (int index = 0; index < length; index++)
        {
            indices[index] = index;
        }

        return indices;
    }

    // Tagged coefficients make the source bin of every moved coefficient directly observable.
    private static Complex[] TaggedInput(int length)
    {
        Complex[] input = new Complex[length];
        for (int bin = 0; bin < length; bin++)
        {
            input[bin] = new Complex(bin, bin + 0.5d);
        }

        return input;
    }

    private static void AssertCoefficientTag(Complex coefficient, int expectedBin)
    {
        Assert.Equal((double)expectedBin, coefficient.Real);
        Assert.Equal((double)expectedBin + 0.5d, coefficient.Imaginary);
    }

    // Shift reads the coefficient at (j + ceil(N/2)) mod N.
    private static int[] ExpectedShiftSources(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 1, 0 },
            3 => new int[] { 2, 0, 1 },
            4 => new int[] { 2, 3, 0, 1 },
            5 => new int[] { 3, 4, 0, 1, 2 },
            6 => new int[] { 3, 4, 5, 0, 1, 2 },
            7 => new int[] { 4, 5, 6, 0, 1, 2, 3 },
            8 => new int[] { 4, 5, 6, 7, 0, 1, 2, 3 },
            9 => new int[] { 5, 6, 7, 8, 0, 1, 2, 3, 4 },
            10 => new int[] { 5, 6, 7, 8, 9, 0, 1, 2, 3, 4 },
            11 => new int[] { 6, 7, 8, 9, 10, 0, 1, 2, 3, 4, 5 },
            12 => new int[] { 6, 7, 8, 9, 10, 11, 0, 1, 2, 3, 4, 5 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    // InverseShift reads the coefficient at (j + floor(N/2)) mod N.
    private static int[] ExpectedInverseShiftSources(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 1, 0 },
            3 => new int[] { 1, 2, 0 },
            4 => new int[] { 2, 3, 0, 1 },
            5 => new int[] { 2, 3, 4, 0, 1 },
            6 => new int[] { 3, 4, 5, 0, 1, 2 },
            7 => new int[] { 3, 4, 5, 6, 0, 1, 2 },
            8 => new int[] { 4, 5, 6, 7, 0, 1, 2, 3 },
            9 => new int[] { 4, 5, 6, 7, 8, 0, 1, 2, 3 },
            10 => new int[] { 5, 6, 7, 8, 9, 0, 1, 2, 3, 4 },
            11 => new int[] { 5, 6, 7, 8, 9, 10, 0, 1, 2, 3, 4 },
            12 => new int[] { 6, 7, 8, 9, 10, 11, 0, 1, 2, 3, 4, 5 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    private static void AssertRestoredBitwise(Complex[] original, Complex[] restored)
    {
        Assert.Equal(original.Length, restored.Length);
        for (int index = 0; index < original.Length; index++)
        {
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(original[index].Real), System.BitConverter.DoubleToInt64Bits(restored[index].Real));
            Assert.Equal(System.BitConverter.DoubleToInt64Bits(original[index].Imaginary), System.BitConverter.DoubleToInt64Bits(restored[index].Imaginary));
        }
    }
}
