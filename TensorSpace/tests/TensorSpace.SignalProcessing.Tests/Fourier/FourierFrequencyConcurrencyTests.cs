using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.2 concurrency evidence. The utilities hold no mutable shared state, so repeated independent
// operations on one instance must be bitwise identical to the sequential reference. Expected results
// are selected by the original invocation index, never by discovery order.
public sealed class FourierFrequencyConcurrencyTests
{
    private static FourierFrequencyUtility _utility = new FourierFrequencyUtility();

    private static FourierShift _shift = new FourierShift();

    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static Complex[] TaggedInput(int length)
    {
        Complex[] input = new Complex[length];
        for (int bin = 0; bin < length; bin++)
        {
            input[bin] = new Complex(bin, bin + 0.5d);
        }

        return input;
    }

    private static long[] FrequencyBits(FourierFrequencyAxis axis)
    {
        long[] bits = new long[axis.Length * 2];
        for (int index = 0; index < axis.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(axis.SignedCyclesPerSample[index]);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(axis.Frequency[index]);
        }

        return bits;
    }

    private static long[] CoefficientBits(FourierShiftResult result)
    {
        long[] bits = new long[result.Length * 2];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Imaginary);
        }

        return bits;
    }

    private static long[] InputBits(Complex[] input)
    {
        long[] bits = new long[input.Length * 2];
        for (int index = 0; index < input.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(input[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(input[index].Imaginary);
        }

        return bits;
    }

    // Assert.Equal compares ImmutableArray values by identity, so coordinate arrays are compared
    // element by element.
    private static void AssertSignedIndicesMatch(FourierFrequencyAxis expected, FourierFrequencyAxis actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected.SignedIndex[index], actual.SignedIndex[index]);
        }
    }

    [Fact]
    public void ConcurrentAxisResolutionIsBitwiseDeterministic()
    {
        FourierFrequencyUtility service = new();
        FourierFrequencyAxis expected = service.ResolveFrequencyAxis(1024, 0.5d, "second", CreateContext()).Value;
        long[] expectedBits = FrequencyBits(expected);
        FourierFrequencyAxis[] concurrent = new FourierFrequencyAxis[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.ResolveFrequencyAxis(1024, 0.5d, "second", CreateContext()).Value);
        Assert.All(concurrent, axis => Assert.Equal(expectedBits, FrequencyBits(axis)));
        Assert.All(concurrent, axis => AssertSignedIndicesMatch(expected, axis));
    }

    [Fact]
    public void ConcurrentShiftsOnOneServiceAreBitwiseDeterministic()
    {
        FourierShift service = new();
        Complex[] input = TaggedInput(1024);
        long[] inputBits = InputBits(input);
        FourierShiftResult expected = service.Shift(input, CreateContext()).Value;
        long[] expectedBits = CoefficientBits(expected);
        FourierShiftResult[] concurrent = new FourierShiftResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.Shift(input, CreateContext()).Value);
        Assert.All(concurrent, result => Assert.Equal(expectedBits, CoefficientBits(result)));
        Assert.Equal(inputBits, InputBits(input));
    }

    [Fact]
    public void AxisAndShiftOperationsRunConcurrentlyWithoutInterference()
    {
        Complex[] input = TaggedInput(512);
        FourierFrequencyAxis expectedAxis = _utility.ResolveFrequencyAxis(512, 0.25d, "second", CreateContext()).Value;
        FourierShiftResult expectedShift = _shift.Shift(input, CreateContext()).Value;
        long[] expectedAxisBits = FrequencyBits(expectedAxis);
        long[] expectedShiftBits = CoefficientBits(expectedShift);

        FourierFrequencyAxis[] axes = new FourierFrequencyAxis[8];
        FourierShiftResult[] shifts = new FourierShiftResult[8];
        Parallel.For(
            0,
            axes.Length,
            index =>
            {
                if (index % 2 == 0)
                {
                    axes[index] = _utility.ResolveFrequencyAxis(512, 0.25d, "second", CreateContext()).Value;
                }
                else
                {
                    shifts[index] = _shift.Shift(input, CreateContext()).Value;
                }
            });

        for (int index = 0; index < axes.Length; index++)
        {
            if (index % 2 == 0)
            {
                Assert.Equal(expectedAxisBits, FrequencyBits(axes[index]));
                AssertSignedIndicesMatch(expectedAxis, axes[index]);
                Assert.Equal(expectedAxis.FrequencyResolution, axes[index].FrequencyResolution);
            }
            else
            {
                Assert.Equal(expectedShiftBits, CoefficientBits(shifts[index]));
                Assert.Equal(expectedShift.ShiftAmount, shifts[index].ShiftAmount);
                Assert.Equal(expectedShift.Direction, shifts[index].Direction);
            }
        }
    }

    [Fact]
    public void ConcurrentOperationsOnOneServiceDoNotMutateCallerOwnedInput()
    {
        FourierShift service = new();
        Complex[] input = TaggedInput(256);
        long[] before = InputBits(input);
        FourierShiftResult expected = service.InverseShift(input, CreateContext()).Value;
        long[] expectedBits = CoefficientBits(expected);
        FourierShiftResult[] concurrent = new FourierShiftResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.InverseShift(input, CreateContext()).Value);
        Assert.Equal(before, InputBits(input));
        Assert.All(concurrent, result => Assert.Equal(expectedBits, CoefficientBits(result)));
        Assert.All(concurrent, result => Assert.Equal(FourierShiftDirection.InverseShift, result.Direction));
    }

    [Fact]
    public void ConcurrentResultsCarryIdenticalMetadataAndNoWarnings()
    {
        FourierFrequencyUtility service = new();
        FourierFrequencyAxis expected = service.ResolveFrequencyAxis(64, 2d, "day", CreateContext()).Value;
        NumericResult<FourierFrequencyAxis>[] published = new NumericResult<FourierFrequencyAxis>[8];
        Parallel.For(0, published.Length, index => published[index] = service.ResolveFrequencyAxis(64, 2d, "day", CreateContext()));
        for (int index = 0; index < published.Length; index++)
        {
            Assert.True(published[index].IsSuccess);
            Assert.Empty(published[index].Warnings);
            FourierFrequencyAxis axis = published[index].Value;
            Assert.Equal(expected.Length, axis.Length);
            Assert.Equal(expected.SampleInterval, axis.SampleInterval);
            Assert.Equal(expected.SampleIntervalUnit, axis.SampleIntervalUnit);
            Assert.Equal(expected.FrequencyUnit, axis.FrequencyUnit);
            Assert.Equal(expected.FrequencyResolution, axis.FrequencyResolution);
        }
    }

    [Fact]
    public void ConcurrentScalarCoordinateHelpersMatchLiteralReferences()
    {
        FourierFrequencyUtility service = new();
        int[] lengths = [7, 8];
        int[] expectedSigned = [0, 1, 2, 3, -3, -2, -1, 0, 1, 2, 3, -4, -3, -2, -1];
        int[] expectedPartners = [0, 6, 5, 4, 3, 2, 1, 0, 7, 6, 5, 4, 3, 2, 1];
        int[] expectedShiftSources = [4, 5, 6, 0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3];
        int[] expectedShiftedPositions = [3, 4, 5, 6, 0, 1, 2, 4, 5, 6, 7, 0, 1, 2, 3];

        int[] observedSigned = new int[expectedSigned.Length];
        int[] observedPartners = new int[expectedPartners.Length];
        int[] observedSources = new int[expectedShiftSources.Length];
        int[] observedPositions = new int[expectedShiftedPositions.Length];
        Parallel.For(
            0,
            expectedSigned.Length,
            slot =>
            {
                int length = slot < 7 ? lengths[0] : lengths[1];
                int index = slot < 7 ? slot : slot - 7;
                observedSigned[slot] = service.SignedIndex(index, length);
                observedPartners[slot] = service.ConjugatePartnerIndex(index, length);
                observedSources[slot] = service.OriginalIndexAtShiftedPosition(index, length);
                observedPositions[slot] = service.ShiftedPositionOfOriginalIndex(index, length);
            });

        Assert.Equal(expectedSigned, observedSigned);
        Assert.Equal(expectedPartners, observedPartners);
        Assert.Equal(expectedShiftSources, observedSources);
        Assert.Equal(expectedShiftedPositions, observedPositions);
    }
}
