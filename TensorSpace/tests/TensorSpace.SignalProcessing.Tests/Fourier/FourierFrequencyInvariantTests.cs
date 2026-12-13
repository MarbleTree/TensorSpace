using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;
using TensorSpace.SignalProcessing.Spectral;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.2 result-invariant evidence. The axis and shift-result constructors are internal, so an
// inconsistent record can only be built from inside the assembly; these facts exercise the internal
// constructors directly and name the argument that carries each inconsistency.
public sealed class FourierFrequencyInvariantTests
{
    private static FourierFrequencyUtility _utility = new FourierFrequencyUtility();

    private static FourierShift _shift = new FourierShift();

    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    // This SDK exposes no Exception.ParameterName accessor, so the parameter name that
    // ArgumentOutOfRangeException embeds in its message ("... (Parameter 'name')") is the assertion target.
    private static void AssertRejectedArgument(ArgumentOutOfRangeException error, string argument)
    {
        Assert.Contains("(Parameter '" + argument + "')", error.Message);
    }

    // Assert.Equal compares ImmutableArray values by identity, so published arrays are compared
    // element by element against the independently built record.
    private static void AssertSignedIndicesMatch(ImmutableArray<int> expected, ImmutableArray<int> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], actual[index]);
        }
    }

    private static void AssertDoubleBitsMatch(ImmutableArray<double> expected, ImmutableArray<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected[index]), BitConverter.DoubleToInt64Bits(actual[index]));
        }
    }

    private static ImmutableArray<int> SignedIndices(int length, int position, int value)
    {
        ImmutableArray<int>.Builder builder = ImmutableArray.CreateBuilder<int>(length);
        for (int index = 0; index < length; index++)
        {
            builder.Add(index == position ? value : _utility.SignedIndex(index, length));
        }

        return builder.MoveToImmutable();
    }

    private static ImmutableArray<double> CyclesPerSample(int length)
    {
        ImmutableArray<double>.Builder builder = ImmutableArray.CreateBuilder<double>(length);
        for (int index = 0; index < length; index++)
        {
            builder.Add((double)_utility.SignedIndex(index, length) / (double)length);
        }

        return builder.MoveToImmutable();
    }

    private static ImmutableArray<double> Frequencies(int length, double sampleInterval, int position, double value)
    {
        double resolution = SpectralFrequencyResolution.Calculate(length, sampleInterval);
        ImmutableArray<double>.Builder builder = ImmutableArray.CreateBuilder<double>(length);
        for (int index = 0; index < length; index++)
        {
            builder.Add(index == position ? value : (double)_utility.SignedIndex(index, length) * resolution);
        }

        return builder.MoveToImmutable();
    }

    private static ImmutableArray<Complex> TaggedCoefficients(int length)
    {
        ImmutableArray<Complex>.Builder builder = ImmutableArray.CreateBuilder<Complex>(length);
        for (int index = 0; index < length; index++)
        {
            builder.Add(new Complex(index, index + 0.5d));
        }

        return builder.MoveToImmutable();
    }

    [Fact]
    public void ConsistentAxesAreReconstructedFromTheInternalConstructor()
    {
        NumericResult<FourierFrequencyAxis> produced = _utility.ResolveFrequencyAxis(8, 0.5d, "second", CreateContext());
        Assert.True(produced.IsSuccess);
        FourierFrequencyAxis production = produced.Value;

        FourierFrequencyAxis rebuilt = new FourierFrequencyAxis(
            production.Length,
            production.SampleInterval,
            production.SampleIntervalUnit,
            production.FrequencyResolution,
            production.SignedIndex,
            production.SignedCyclesPerSample,
            production.Frequency);

        Assert.Equal(production.Length, rebuilt.Length);
        Assert.Equal(production.SampleInterval, rebuilt.SampleInterval);
        Assert.Equal(production.SampleIntervalUnit, rebuilt.SampleIntervalUnit);
        Assert.Equal(production.FrequencyUnit, rebuilt.FrequencyUnit);
        Assert.Equal(production.FrequencyResolution, rebuilt.FrequencyResolution);
        AssertSignedIndicesMatch(production.SignedIndex, rebuilt.SignedIndex);
        AssertDoubleBitsMatch(production.SignedCyclesPerSample, rebuilt.SignedCyclesPerSample);
        AssertDoubleBitsMatch(production.Frequency, rebuilt.Frequency);
    }

    [Fact]
    public void ConsistentShiftResultsAreReconstructedFromTheInternalConstructor()
    {
        Complex[] input = new Complex[8];
        for (int index = 0; index < input.Length; index++)
        {
            input[index] = new Complex(index, index + 0.5d);
        }

        NumericResult<FourierShiftResult> produced = _shift.Shift(input, CreateContext());
        Assert.True(produced.IsSuccess);
        FourierShiftResult production = produced.Value;

        FourierShiftResult rebuilt = new FourierShiftResult(production.Length, production.Direction, production.ShiftAmount, production.Coefficient);
        Assert.Equal(production.Length, rebuilt.Length);
        Assert.Equal(production.Direction, rebuilt.Direction);
        Assert.Equal(production.ShiftAmount, rebuilt.ShiftAmount);
        Assert.Equal(production.Coefficient.Length, rebuilt.Coefficient.Length);
        for (int index = 0; index < production.Coefficient.Length; index++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(production.Coefficient[index].Real), BitConverter.DoubleToInt64Bits(rebuilt.Coefficient[index].Real));
            Assert.Equal(BitConverter.DoubleToInt64Bits(production.Coefficient[index].Imaginary), BitConverter.DoubleToInt64Bits(rebuilt.Coefficient[index].Imaginary));
        }
    }

    [Fact]
    public void UnsupportedAxisLengthsAreRejected()
    {
        ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(0, 0.5d, "second", 1d, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(zero, "length");

        ArgumentOutOfRangeException tooLarge = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(FourierTransform.MaxSupportedTransformLength + 1, 0.5d, "second", 1d, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(tooLarge, "length");
    }

    [Fact]
    public void NonFiniteOrNonPositiveSamplingIntervalsAreRejected()
    {
        ImmutableArray<int> signed = SignedIndices(8, -1, 0);
        ImmutableArray<double> cycles = CyclesPerSample(8);
        ImmutableArray<double> frequency = Frequencies(8, 0.5d, -1, 0d);
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);

        ArgumentOutOfRangeException notANumber = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, double.NaN, "second", resolution, signed, cycles, frequency));
        AssertRejectedArgument(notANumber, "sampleInterval");

        ArgumentOutOfRangeException infinite = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, double.PositiveInfinity, "second", resolution, signed, cycles, frequency));
        AssertRejectedArgument(infinite, "sampleInterval");

        ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0d, "second", resolution, signed, cycles, frequency));
        AssertRejectedArgument(zero, "sampleInterval");

        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, -0.5d, "second", resolution, signed, cycles, frequency));
        AssertRejectedArgument(negative, "sampleInterval");
    }

    [Fact]
    public void BlankSamplingIntervalUnitsAreRejected()
    {
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);
        ImmutableArray<int> signed = SignedIndices(8, -1, 0);
        ImmutableArray<double> cycles = CyclesPerSample(8);
        ImmutableArray<double> frequency = Frequencies(8, 0.5d, -1, 0d);

        ArgumentOutOfRangeException empty = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "", resolution, signed, cycles, frequency));
        AssertRejectedArgument(empty, "sampleIntervalUnit");

        ArgumentOutOfRangeException blank = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "   ", resolution, signed, cycles, frequency));
        AssertRejectedArgument(blank, "sampleIntervalUnit");
    }

    [Fact]
    public void FrequencyResolutionMustEqualTheAcceptedT1Calculation()
    {
        ImmutableArray<int> signed = SignedIndices(8, -1, 0);
        ImmutableArray<double> cycles = CyclesPerSample(8);
        ImmutableArray<double> frequency = Frequencies(8, 0.5d, -1, 0d);
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);

        // 0.25 has a spacing of 2^-54 above and 2^-55 below, so these are the adjacent doubles.
        double oneUlpUp = resolution + 5.551115123125783E-17d;
        double oneUlpDown = resolution - 2.7755575615628914E-17d;

        ArgumentOutOfRangeException highMismatch = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", oneUlpUp, signed, cycles, frequency));
        AssertRejectedArgument(highMismatch, "frequencyResolution");

        ArgumentOutOfRangeException lowMismatch = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", oneUlpDown, signed, cycles, frequency));
        AssertRejectedArgument(lowMismatch, "frequencyResolution");

        ArgumentOutOfRangeException zeroResolution = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", 0d, signed, cycles, frequency));
        AssertRejectedArgument(zeroResolution, "frequencyResolution");
    }

    [Fact]
    public void CoordinateArrayCountsMustMatchTheDeclaredLength()
    {
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);
        ImmutableArray<int> sevenSigned = SignedIndices(7, -1, 0);
        ImmutableArray<double> eightCycles = CyclesPerSample(8);
        ImmutableArray<double> eightFrequency = Frequencies(8, 0.5d, -1, 0d);

        ArgumentOutOfRangeException shortSigned = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, sevenSigned, eightCycles, eightFrequency));
        AssertRejectedArgument(shortSigned, "signedIndex");

        ImmutableArray<double> sevenCycles = CyclesPerSample(7);
        ArgumentOutOfRangeException shortCycles = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, SignedIndices(8, -1, 0), sevenCycles, eightFrequency));
        AssertRejectedArgument(shortCycles, "signedIndex");
    }

    [Fact]
    public void SignedIndexEndpointsMustFollowTheSignedConvention()
    {
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);
        ImmutableArray<double> cycles = CyclesPerSample(8);
        ImmutableArray<double> frequency = Frequencies(8, 0.5d, -1, 0d);

        ArgumentOutOfRangeException dcNotZero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, SignedIndices(8, 0, 1), cycles, frequency));
        AssertRejectedArgument(dcNotZero, "signedIndex");

        // The final bin of every length >= 2 carries the signed coordinate -1.
        ArgumentOutOfRangeException lastNotMinusOne = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, SignedIndices(8, 7, -2), cycles, frequency));
        AssertRejectedArgument(lastNotMinusOne, "signedIndex");

        ArgumentOutOfRangeException singleNotZero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(1, 0.5d, "second", SpectralFrequencyResolution.Calculate(1, 0.5d), SignedIndices(1, 0, 1), CyclesPerSample(1), Frequencies(1, 0.5d, -1, 0d)));
        AssertRejectedArgument(singleNotZero, "signedIndex");
    }

    [Fact]
    public void MostNegativeCoordinateMustSitAtTheNyquistOrFirstNegativeBin()
    {
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);
        ImmutableArray<double> cycles = CyclesPerSample(8);
        ImmutableArray<double> frequency = Frequencies(8, 0.5d, -1, 0d);

        // N = 8: bin 4 is the Nyquist bin and must carry -4.
        ArgumentOutOfRangeException wrongNyquist = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, SignedIndices(8, 4, -3), cycles, frequency));
        AssertRejectedArgument(wrongNyquist, "signedIndex");

        double oddResolution = SpectralFrequencyResolution.Calculate(7, 0.5d);
        ImmutableArray<double> oddCycles = CyclesPerSample(7);
        ImmutableArray<double> oddFrequency = Frequencies(7, 0.5d, -1, 0d);

        // N = 7: bin 4 is the first negative bin and must carry -3.
        ArgumentOutOfRangeException wrongFirstNegative = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(7, 0.5d, "second", oddResolution, SignedIndices(7, 4, -2), oddCycles, oddFrequency));
        AssertRejectedArgument(wrongFirstNegative, "signedIndex");
    }

    [Fact]
    public void DcPhysicalCoordinateMustBePositiveZero()
    {
        double resolution = SpectralFrequencyResolution.Calculate(8, 0.5d);
        ImmutableArray<int> signed = SignedIndices(8, -1, 0);
        ImmutableArray<double> cycles = CyclesPerSample(8);

        ArgumentOutOfRangeException negativeZero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, signed, cycles, Frequencies(8, 0.5d, 0, -0d)));
        AssertRejectedArgument(negativeZero, "frequency");

        ArgumentOutOfRangeException nonZeroDc = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", resolution, signed, cycles, Frequencies(8, 0.5d, 0, 5e-324d)));
        AssertRejectedArgument(nonZeroDc, "frequency");
    }

    [Fact]
    public void ShiftResultRejectsInconsistentMetadata()
    {
        ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(0, FourierShiftDirection.Shift, 0, ImmutableArray<Complex>.Empty));
        AssertRejectedArgument(zero, "length");

        ArgumentOutOfRangeException tooLarge = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(FourierTransform.MaxSupportedTransformLength + 1, FourierShiftDirection.Shift, 0, ImmutableArray<Complex>.Empty));
        AssertRejectedArgument(tooLarge, "length");

        // N = 8 permutes by ceil(8/2) = 4 in the forward direction, so three is inconsistent.
        ArgumentOutOfRangeException wrongAmount = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(8, FourierShiftDirection.Shift, 3, TaggedCoefficients(8)));
        AssertRejectedArgument(wrongAmount, "shiftAmount");

        // N = 7 permutes by ceil(7/2) = 4 forward and floor(7/2) = 3 inverse, so the offsets are
        // direction-specific: three is inconsistent for Shift and four is inconsistent for InverseShift.
        ArgumentOutOfRangeException forwardFloor = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(7, FourierShiftDirection.Shift, 3, TaggedCoefficients(7)));
        AssertRejectedArgument(forwardFloor, "shiftAmount");

        ArgumentOutOfRangeException inverseCeil = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(7, FourierShiftDirection.InverseShift, 4, TaggedCoefficients(7)));
        AssertRejectedArgument(inverseCeil, "shiftAmount");

        ArgumentOutOfRangeException countMismatch = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(8, FourierShiftDirection.Shift, 4, TaggedCoefficients(7)));
        AssertRejectedArgument(countMismatch, "coefficient");

        // An undefined enum value is not a direction the contract defines.
        ArgumentOutOfRangeException undefinedDirection = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierShiftResult(4, (FourierShiftDirection)7, 2, TaggedCoefficients(4)));
        AssertRejectedArgument(undefinedDirection, "direction");

        // The matching direction/offset pair is accepted, which is what makes the direction metadata
        // part of the invariant rather than decorative.
        FourierShiftResult acceptedInverse = new FourierShiftResult(7, FourierShiftDirection.InverseShift, 3, TaggedCoefficients(7));
        Assert.Equal(7, acceptedInverse.Length);
        Assert.Equal(FourierShiftDirection.InverseShift, acceptedInverse.Direction);
        Assert.Equal(3, acceptedInverse.ShiftAmount);
    }

    [Fact]
    public void AxisConstructorRejectsResolutionsThatContradictTheFinitePositiveRuleOrTheT1Derivation()
    {
        // The accepted T1 helper itself overflows for this interval, so the value it derives is infinite.
        // Passing that derived value back in must be rejected rather than published (F46).
        double infiniteResolution = SpectralFrequencyResolution.Calculate(1, 5e-324d);
        Assert.Equal(double.PositiveInfinity, infiniteResolution);

        ArgumentOutOfRangeException infinite = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(1, 5e-324d, "second", infiniteResolution, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(infinite, "frequencyResolution");

        ArgumentOutOfRangeException zeroResolution = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(1, 0.5d, "second", 0d, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(zeroResolution, "frequencyResolution");

        ArgumentOutOfRangeException negativeResolution = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(1, 0.5d, "second", -1d, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(negativeResolution, "frequencyResolution");

        // NaN never compares equal to the derived value, so it is rejected by the consistency rule.
        ArgumentOutOfRangeException notANumber = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(1, 0.5d, "second", double.NaN, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(notANumber, "frequencyResolution");

        // A drifted but finite positive resolution is rejected by the T1-consistency rule.
        ArgumentOutOfRangeException drifted = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierFrequencyAxis(8, 0.5d, "second", 0.26d, ImmutableArray<int>.Empty, ImmutableArray<double>.Empty, ImmutableArray<double>.Empty));
        AssertRejectedArgument(drifted, "frequencyResolution");
    }
}
