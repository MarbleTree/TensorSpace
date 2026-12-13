using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// Execution and resource contracts for the T6.2 frequency utilities. The deterministic adapter is the
// accepted T6.1 precedent: a test-only checkpoint observer and elapsed-time provider injected through
// the internal constructor, so checkpoint ordering and failure precedence are observable without wall-clock
// flakiness and without any production test-only surface.
public sealed class FourierFrequencyExecutionTests
{
    private static NumericResult<FourierFrequencyAxis> ResolveAxis(
        int length,
        double sampleInterval,
        string sampleIntervalUnit,
        NumericContext context)
    {
        return new FourierFrequencyUtility().ResolveFrequencyAxis(length, sampleInterval, sampleIntervalUnit, context);
    }

    private static NumericResult<FourierFrequencyAxis> ResolveAxisWithHooks(
        int length,
        NumericContext context,
        Action<string> checkpointObserver,
        Func<string, TimeSpan> elapsedTimeProvider)
    {
        FourierFrequencyUtility utility = new(checkpointObserver: checkpointObserver, elapsedTimeProvider: elapsedTimeProvider);
        return utility.ResolveFrequencyAxis(length, 0.5d, "second", context);
    }

    private static NumericResult<FourierFrequencyAxis> ResolveAxisWithHooks(int length, NumericContext context, Action<string> checkpointObserver)
    {
        FourierFrequencyUtility utility = new(checkpointObserver: checkpointObserver);
        return utility.ResolveFrequencyAxis(length, 0.5d, "second", context);
    }

    private static NumericResult<FourierShiftResult> ShiftWithHooks(
        Complex[] input,
        NumericContext context,
        Action<string> checkpointObserver,
        Func<string, TimeSpan> elapsedTimeProvider)
    {
        FourierShift shift = new(checkpointObserver: checkpointObserver, elapsedTimeProvider: elapsedTimeProvider);
        return shift.Shift(input, context);
    }

    private static NumericResult<FourierShiftResult> ShiftWithHooks(Complex[] input, NumericContext context, Action<string> checkpointObserver)
    {
        FourierShift shift = new(checkpointObserver: checkpointObserver);
        return shift.Shift(input, context);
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

    private static void AssertAxisFailure(NumericResult<FourierFrequencyAxis> result, string expectedErrorCode, string expectedPhase)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.Contains(expectedPhase, result.ErrorMessage);
        Assert.False(result.TryGetValue(out FourierFrequencyAxis? axis));
        Assert.Null(axis);
    }

    private static void AssertShiftFailure(NumericResult<FourierShiftResult> result, string expectedErrorCode, string expectedPhase)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.Contains(expectedPhase, result.ErrorMessage);
        Assert.False(result.TryGetValue(out FourierShiftResult? published));
        Assert.Null(published);
    }

    [Fact]
    public void InitialCancellationStopsAxisBeforeAnyAllocation()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);
        AssertAxisFailure(ResolveAxis(1024, 0.5d, "second", context), FourierErrorCodes.CancellationRequested, "initial validation");
    }

    [Fact]
    public void InitialCancellationStopsShiftBeforeAnyAllocation()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);
        AssertShiftFailure(new FourierShift().Shift(TaggedInput(1024), context), FourierErrorCodes.CancellationRequested, "initial validation");
    }

    [Fact]
    public void InitialDeadlineExpiryStopsAxisBeforeAnyAllocation()
    {
        int[] calls = [0];
        NumericResult<FourierFrequencyAxis> result = ResolveAxisWithHooks(
            1024,
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            _ => { },
            _ => (++calls[0] == 1) ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        AssertAxisFailure(result, FourierErrorCodes.TimeBudgetExceeded, "initial validation");
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void InitialDeadlineExpiryStopsShiftBeforeAnyAllocation()
    {
        int[] calls = [0];
        NumericResult<FourierShiftResult> result = ShiftWithHooks(
            TaggedInput(1024),
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            _ => { },
            _ => (++calls[0] == 1) ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "initial validation");
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void AxisWorkBudgetBoundaryIsExact()
    {
        const int length = 16;

        // Revised T6.2-R1 axis model (F49): 7 units per bin plus 19 fixed units plus one unit per
        // sampling-unit character for EACH of the two admitted-string scans ("second" has six, so 2U = 12).
        // See T6.2-VALIDATION.md for the inventory.
        const int estimatedWorkUnits = (7 * length) + 19 + (2 * 6);
        NumericContext accepted = new(budget: new NumericBudget(estimatedWorkUnits, 1, null));
        NumericContext rejected = new(budget: new NumericBudget(estimatedWorkUnits - 1, 1, null));
        NumericResult<FourierFrequencyAxis> result = ResolveAxis(length, 0.5d, "second", accepted);
        Assert.True(result.IsSuccess);
        Assert.Equal(length, result.Value.Frequency.Length);
        AssertAxisFailure(ResolveAxis(length, 0.5d, "second", rejected), FourierErrorCodes.ResourceBudgetExceeded, "frequency axis");
    }

    [Fact]
    public void AxisMemoryBudgetBoundaryIsExact()
    {
        const int length = 60_000;
        const long estimatedBytes = (20L * length) + 1024L;
        const int rejectedMegabytes = (int)(estimatedBytes / (1024L * 1024L));
        NumericContext rejected = new(budget: new NumericBudget(1_000_000, rejectedMegabytes, null));
        NumericContext accepted = new(budget: new NumericBudget(1_000_000, rejectedMegabytes + 1, null));
        AssertAxisFailure(ResolveAxis(length, 0.5d, "second", rejected), FourierErrorCodes.ResourceBudgetExceeded, "frequency axis");
        NumericResult<FourierFrequencyAxis> result = ResolveAxis(length, 0.5d, "second", accepted);
        Assert.True(result.IsSuccess);
        Assert.Equal(length, result.Value.Frequency.Length);
    }

    [Fact]
    public void ShiftWorkBudgetBoundaryIsExact()
    {
        const int length = 16;

        // Revised T6.2-R1 permutation model: 6 units per element plus 13 fixed units.
        const int estimatedWorkUnits = (6 * length) + 13;
        NumericContext accepted = new(budget: new NumericBudget(estimatedWorkUnits, 1, null));
        NumericContext rejected = new(budget: new NumericBudget(estimatedWorkUnits - 1, 1, null));
        NumericResult<FourierShiftResult> result = new FourierShift().Shift(TaggedInput(length), accepted);
        Assert.True(result.IsSuccess);
        Assert.Equal(length, result.Value.Coefficient.Length);
        AssertShiftFailure(new FourierShift().Shift(TaggedInput(length), rejected), FourierErrorCodes.ResourceBudgetExceeded, "coefficient permutation");
    }

    [Fact]
    public void ShiftMemoryBudgetBoundaryIsExact()
    {
        const int length = 200_000;
        const long estimatedBytes = (16L * length) + 512L;
        const int rejectedMegabytes = (int)(estimatedBytes / (1024L * 1024L));
        NumericContext rejected = new(budget: new NumericBudget(10_000_000, rejectedMegabytes, null));
        NumericContext accepted = new(budget: new NumericBudget(10_000_000, rejectedMegabytes + 1, null));
        AssertShiftFailure(new FourierShift().Shift(TaggedInput(length), rejected), FourierErrorCodes.ResourceBudgetExceeded, "coefficient permutation");
        NumericResult<FourierShiftResult> result = new FourierShift().Shift(TaggedInput(length), accepted);
        Assert.True(result.IsSuccess);
        Assert.Equal(length, result.Value.Coefficient.Length);
    }

    [Fact]
    public void CancellationDuringCoordinateConstructionPublishesNoAxis()
    {
        const int length = 8;
        string[] observed = new string[length + 2];
        int[] count = [0];
        using CancellationTokenSource cancellation = new();
        NumericResult<FourierFrequencyAxis> result = ResolveAxisWithHooks(
            length,
            new NumericContext(cancellationToken: cancellation.Token),
            phase =>
            {
                observed[count[0]++] = phase;
                if (count[0] == 5)
                {
                    cancellation.Cancel();
                }
            });

        AssertAxisFailure(result, FourierErrorCodes.CancellationRequested, "frequency coordinate construction");
        Assert.Equal(5, count[0]);
        Assert.Equal("initial validation", observed[0]);
        for (int call = 1; call < count[0]; call++)
        {
            Assert.Equal("frequency coordinate construction", observed[call]);
        }
    }

    [Fact]
    public void DeadlineExpiryDuringCoefficientPermutationPublishesNoResult()
    {
        const int length = 8;
        int[] calls = [0];
        NumericResult<FourierShiftResult> result = ShiftWithHooks(
            TaggedInput(length),
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            _ => { },
            _ => (++calls[0] == 4) ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);

        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "coefficient permutation");
        Assert.Equal(4, calls[0]);
    }

    [Fact]
    public void ExactDeadlineEqualityAtPublicationStopsAxisPublication()
    {
        const int length = 4;
        string[] observed = new string[length + 2];
        int[] count = [0];
        NumericResult<FourierFrequencyAxis> result = ResolveAxisWithHooks(
            length,
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            phase => observed[count[0]++] = phase,
            phase => phase == "result publication" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);

        AssertAxisFailure(result, FourierErrorCodes.TimeBudgetExceeded, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void ExactDeadlineEqualityAtPublicationStopsShiftPublication()
    {
        const int length = 4;
        string[] observed = new string[length + 2];
        int[] count = [0];
        NumericResult<FourierShiftResult> result = ShiftWithHooks(
            TaggedInput(length),
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            phase => observed[count[0]++] = phase,
            phase => phase == "result publication" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);

        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void CancellationAtTheFinalPublicationCheckpointStopsPublication()
    {
        const int length = 5;
        string[] observed = new string[length + 2];
        int[] count = [0];
        using CancellationTokenSource cancellation = new();
        NumericResult<FourierFrequencyAxis> result = ResolveAxisWithHooks(
            length,
            new NumericContext(cancellationToken: cancellation.Token),
            phase =>
            {
                observed[count[0]++] = phase;
                if (count[0] == length + 2)
                {
                    cancellation.Cancel();
                }
            });

        AssertAxisFailure(result, FourierErrorCodes.CancellationRequested, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void DeadlineExpiryAtTheFinalPublicationCheckpointStopsShiftPublication()
    {
        const int length = 5;
        string[] observed = new string[length + 2];
        int[] count = [0];
        NumericResult<FourierShiftResult> result = ShiftWithHooks(
            TaggedInput(length),
            new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))),
            phase => observed[count[0]++] = phase,
            phase => phase == "result publication" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);

        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void CheckpointInventoryIsLengthPlusTwoForBothOperations()
    {
        const int length = 5;
        string[] axisPhases = new string[length + 2];
        int[] axisCount = [0];
        NumericResult<FourierFrequencyAxis> axisResult = ResolveAxisWithHooks(
            length,
            new NumericContext(),
            phase => axisPhases[axisCount[0]++] = phase);
        Assert.True(axisResult.IsSuccess);
        Assert.Equal(length + 2, axisCount[0]);
        Assert.Equal("initial validation", axisPhases[0]);
        for (int call = 1; call <= length; call++)
        {
            Assert.Equal("frequency coordinate construction", axisPhases[call]);
        }

        Assert.Equal("result publication", axisPhases[length + 1]);

        string[] shiftPhases = new string[length + 2];
        int[] shiftCount = [0];
        NumericResult<FourierShiftResult> shiftResult = ShiftWithHooks(
            TaggedInput(length),
            new NumericContext(),
            phase => shiftPhases[shiftCount[0]++] = phase);
        Assert.True(shiftResult.IsSuccess);
        Assert.Equal(length + 2, shiftCount[0]);
        Assert.Equal("initial validation", shiftPhases[0]);
        for (int call = 1; call <= length; call++)
        {
            Assert.Equal("coefficient permutation", shiftPhases[call]);
        }

        Assert.Equal("result publication", shiftPhases[length + 1]);
    }

    [Fact]
    public void SuccessfulExecutionPublishesCompleteResults()
    {
        NumericResult<FourierFrequencyAxis> axisResult = ResolveAxis(8, 0.5d, "second", new NumericContext());
        Assert.True(axisResult.IsSuccess);
        FourierFrequencyAxis axis = axisResult.Value;
        Assert.Equal(8, axis.Length);
        Assert.Equal(8, axis.SignedIndex.Length);
        Assert.Equal(8, axis.SignedCyclesPerSample.Length);
        Assert.Equal(8, axis.Frequency.Length);
        Assert.Equal(0.25d, axis.FrequencyResolution);
        Assert.Empty(axisResult.Warnings);

        NumericResult<FourierShiftResult> shiftResult = new FourierShift().Shift(TaggedInput(8), new NumericContext());
        Assert.True(shiftResult.IsSuccess);
        FourierShiftResult shifted = shiftResult.Value;
        Assert.Equal(8, shifted.Length);
        Assert.Equal(8, shifted.Coefficient.Length);
        Assert.Equal(4, shifted.ShiftAmount);
        Assert.Equal(FourierShiftDirection.Shift, shifted.Direction);
        Assert.Empty(shiftResult.Warnings);

        NumericResult<FourierShiftResult> inverseResult = new FourierShift().InverseShift(TaggedInput(7), new NumericContext());
        Assert.True(inverseResult.IsSuccess);
        FourierShiftResult inverse = inverseResult.Value;
        Assert.Equal(7, inverse.Length);
        Assert.Equal(7, inverse.Coefficient.Length);
        Assert.Equal(3, inverse.ShiftAmount);
        Assert.Equal(FourierShiftDirection.InverseShift, inverse.Direction);
        Assert.Empty(inverseResult.Warnings);
    }

    [Fact]
    public void InverseShiftCancellationStopsBeforeAnyAllocation()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);
        AssertShiftFailure(
            new FourierShift().InverseShift(TaggedInput(1024), context),
            FourierErrorCodes.CancellationRequested,
            "initial validation");
    }

    [Fact]
    public void InverseShiftWorkBudgetRejectionStopsBeforeAnyAllocation()
    {
        const int length = 16;
        const int estimatedWorkUnits = (6 * length) + 13;
        NumericContext rejected = new(budget: new NumericBudget(estimatedWorkUnits - 1, 1, null));
        NumericResult<FourierShiftResult> result = new FourierShift().InverseShift(TaggedInput(length), rejected);
        AssertShiftFailure(result, FourierErrorCodes.ResourceBudgetExceeded, "coefficient permutation");
        Assert.Contains("109", result.ErrorMessage);
        Assert.Contains("768", result.ErrorMessage);
    }

    [Fact]
    public void InverseShiftMemoryBudgetRejectionStopsBeforeAnyAllocation()
    {
        const int length = 200_000;
        const long estimatedBytes = (16L * length) + 512L;
        const int rejectedMegabytes = (int)(estimatedBytes / (1024L * 1024L));
        NumericContext rejected = new(budget: new NumericBudget(10_000_000, rejectedMegabytes, null));
        AssertShiftFailure(
            new FourierShift().InverseShift(TaggedInput(length), rejected),
            FourierErrorCodes.ResourceBudgetExceeded,
            "coefficient permutation");
    }

    [Fact]
    public void DeadlineExpiryDuringInversePermutationPublishesNoResult()
    {
        const int length = 8;
        int[] calls = [0];
        FourierShift shift = new(checkpointObserver: _ => { }, elapsedTimeProvider: _ => (++calls[0] == 4) ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        NumericResult<FourierShiftResult> result = shift.InverseShift(TaggedInput(length), new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))));
        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "coefficient permutation");
        Assert.Equal(4, calls[0]);
    }

    [Fact]
    public void ExactDeadlineEqualityAtPublicationStopsInverseShiftPublication()
    {
        const int length = 4;
        string[] observed = new string[length + 2];
        int[] count = [0];
        FourierShift shift = new(
            checkpointObserver: phase => observed[count[0]++] = phase,
            elapsedTimeProvider: phase => phase == "result publication" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        NumericResult<FourierShiftResult> result = shift.InverseShift(TaggedInput(length), new NumericContext(budget: new NumericBudget(1_000_000, 512, TimeSpan.FromSeconds(10))));
        AssertShiftFailure(result, FourierErrorCodes.TimeBudgetExceeded, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void CancellationAtTheFinalPublicationCheckpointStopsInverseShiftPublication()
    {
        const int length = 5;
        string[] observed = new string[length + 2];
        int[] count = [0];
        using CancellationTokenSource cancellation = new();
        FourierShift shift = new(checkpointObserver: phase =>
        {
            observed[count[0]++] = phase;
            if (count[0] == length + 2)
            {
                cancellation.Cancel();
            }
        });
        NumericResult<FourierShiftResult> result = shift.InverseShift(TaggedInput(length), new NumericContext(cancellationToken: cancellation.Token));
        AssertShiftFailure(result, FourierErrorCodes.CancellationRequested, "result publication");
        Assert.Equal(length + 2, count[0]);
        Assert.Equal("result publication", observed[count[0] - 1]);
    }

    [Fact]
    public void ResourceRejectionPrecedesCoordinateConstruction()
    {
        NumericContext tooSmall = new(budget: new NumericBudget(1, 1, null));
        string[] observed = new string[4];
        int[] count = [0];
        FourierFrequencyUtility utility = new(checkpointObserver: phase => observed[count[0]++] = phase);
        NumericResult<FourierFrequencyAxis> result = utility.ResolveFrequencyAxis(1024, 0.5d, "second", tooSmall);
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, result.ErrorCode);
        Assert.Contains("7199", result.ErrorMessage);
        Assert.Contains("21504", result.ErrorMessage);
        Assert.Equal(1, count[0]);
        Assert.Equal("initial validation", observed[0]);
    }

    // F50: direct evidence for the internal planning helpers themselves. Every expected figure below is an
    // independently calculated literal from W_axis = 7N + 19 + 2U and M_axis = 20N + 1024, and from W_permute
    // = 6N + 13 and M_permute = 16N + 512. Planning is pure arithmetic, so no coordinate or coefficient array
    // is allocated by any of these facts.
    [Fact]
    public void FrequencyAxisPlanMatchesIndependentlyCalculatedLiteralFigures()
    {
        int[] lengths = [1, 2, 7, 8, 16, 1024];
        int[] unitCharacters = [6, 6, 6, 6, 6, 6];
        long[] expectedWork = [38, 45, 80, 87, 143, 7199];
        long[] expectedMemory = [1044, 1064, 1164, 1184, 1344, 21504];
        for (int entry = 0; entry < lengths.Length; entry++)
        {
            FourierFrequencyPlan plan = FourierFrequencyPlan.CreateFrequencyAxis(lengths[entry], unitCharacters[entry]);
            Assert.Equal(expectedWork[entry], plan.WorkUnits);
            Assert.Equal(expectedMemory[entry], plan.MemoryBytes);
        }
    }

    [Fact]
    public void FrequencyAxisPlanAtTheSupportedLengthBoundaryStaysRepresentable()
    {
        FourierFrequencyPlan plan = FourierFrequencyPlan.CreateFrequencyAxis(FourierTransform.MaxSupportedTransformLength, 6);
        Assert.Equal(3_758_096_415L, plan.WorkUnits);
        Assert.Equal(10_737_419_264L, plan.MemoryBytes);
    }

    [Fact]
    public void FrequencyAxisPlanScalesWithLargeSamplingUnitCharacterCounts()
    {
        int[] lengths = [1, 1, 1, 8, 16];
        int[] unitCharacters = [1, 6, 1_000, 4_096, 1_000_000];
        long[] expectedWork = [28, 38, 2026, 8267, 2_000_131];
        long[] expectedMemory = [1044, 1044, 1044, 1184, 1344];
        for (int entry = 0; entry < lengths.Length; entry++)
        {
            FourierFrequencyPlan plan = FourierFrequencyPlan.CreateFrequencyAxis(lengths[entry], unitCharacters[entry]);
            Assert.Equal(expectedWork[entry], plan.WorkUnits);
            Assert.Equal(expectedMemory[entry], plan.MemoryBytes);
        }
    }

    [Fact]
    public void CoefficientPermutationPlanMatchesIndependentlyCalculatedLiteralFigures()
    {
        int[] lengths = [1, 8, 16, 200_000, FourierTransform.MaxSupportedTransformLength];
        long[] expectedWork = [19, 61, 109, 1_200_013, 3_221_225_485];
        long[] expectedMemory = [528, 640, 768, 3_200_512, 8_589_935_104];
        for (int entry = 0; entry < lengths.Length; entry++)
        {
            FourierFrequencyPlan plan = FourierFrequencyPlan.CreateCoefficientPermutation(lengths[entry]);
            Assert.Equal(expectedWork[entry], plan.WorkUnits);
            Assert.Equal(expectedMemory[entry], plan.MemoryBytes);
        }
    }
}
