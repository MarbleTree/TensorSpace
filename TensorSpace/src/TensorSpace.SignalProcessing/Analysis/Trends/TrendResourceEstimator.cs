using System.Runtime.CompilerServices;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

internal static class TrendResourceEstimator
{
    private const long FixedAdditionalBytes = 4_096;
    private const long ExactScratchBytes = 4_032;
    private const long BytesPerLimb = sizeof(ulong);
    private const long BytesPerDouble = sizeof(double);
    private const long Megabyte = 1_048_576;

    internal static long EstimateGlobalWork(int observationCount)
    {
        return observationCount <= 0
            ? long.MaxValue
            : SaturatingAdd(SaturatingMultiply(29, observationCount), 36);
    }

    internal static long EstimateTrailingWork(int observationCount, int windowLength)
    {
        if (observationCount <= 0 || windowLength < 2 || windowLength > observationCount)
        {
            return long.MaxValue;
        }

        long outputCount = observationCount - (long)windowLength + 1;
        long perWindow = SaturatingAdd(SaturatingMultiply(30, windowLength), 34);
        return SaturatingAdd(observationCount, SaturatingMultiply(outputCount, perWindow));
    }

    internal static long EstimateGlobalMemory(int observationCount, int valueUnitLength, int intervalUnitLength)
    {
        if (observationCount <= 0 || valueUnitLength <= 0 || intervalUnitLength <= 0)
        {
            return long.MaxValue;
        }

        long t2Memory = EstimateT2Memory(observationCount);
        return SaturatingAdd(
            SaturatingAdd(t2Memory, ExactScratchBytes),
            SaturatingAdd(FixedAdditionalBytes, EstimateUnitLabelBytes(valueUnitLength, intervalUnitLength)));
    }

    internal static long EstimateTrailingMemory(
        int observationCount,
        int windowLength,
        int summarySizeBytes,
        int valueUnitLength,
        int intervalUnitLength)
    {
        if (observationCount <= 0
            || windowLength < 2
            || windowLength > observationCount
            || summarySizeBytes <= 0
            || valueUnitLength <= 0
            || intervalUnitLength <= 0)
        {
            return long.MaxValue;
        }

        long outputCount = observationCount - (long)windowLength + 1;
        long fitMemory = EstimateT2Memory(windowLength);
        long windowStorage = SaturatingMultiply(2L * BytesPerDouble, windowLength);
        long summaryStorage = SaturatingMultiply(
            SaturatingMultiply(2, outputCount),
            summarySizeBytes);
        long estimate = SaturatingAdd(fitMemory, windowStorage);
        estimate = SaturatingAdd(estimate, summaryStorage);
        estimate = SaturatingAdd(estimate, ExactScratchBytes);
        estimate = SaturatingAdd(estimate, FixedAdditionalBytes);
        return SaturatingAdd(estimate, EstimateUnitLabelBytes(valueUnitLength, intervalUnitLength));
    }

    internal static long EstimateT2Work(int observationCount)
    {
        return observationCount <= 0
            ? long.MaxValue
            : SaturatingAdd(SaturatingMultiply(26, observationCount), 32);
    }

    internal static long EstimateT2Memory(int observationCount)
    {
        if (observationCount <= 0)
        {
            return long.MaxValue;
        }

        long doubles = SaturatingAdd(SaturatingMultiply(12, observationCount), 196);
        return SaturatingMultiply(BytesPerDouble, doubles);
    }

    internal static int TrendWindowSummarySizeBytes => Unsafe.SizeOf<TrendWindowSummary>();

    internal static int NestedFitMemoryMegabytes(long availableFitBytes, long fitEstimateBytes)
    {
        if (availableFitBytes < fitEstimateBytes || fitEstimateBytes <= 0)
        {
            return 0;
        }

        return (int)Math.Min(int.MaxValue, availableFitBytes / Megabyte);
    }

    internal static long MinimumNestedFitMemoryMegabytes(long fitEstimateBytes)
    {
        return fitEstimateBytes <= 0 ? long.MaxValue : CeilingDivide(fitEstimateBytes, Megabyte);
    }

    internal static long MinimumOuterMemoryMegabytes(long aggregateMemoryEstimate, long fitMemoryEstimate)
    {
        if (aggregateMemoryEstimate <= 0 || fitMemoryEstimate <= 0 || fitMemoryEstimate > aggregateMemoryEstimate)
        {
            return long.MaxValue;
        }

        long retainedEstimate = aggregateMemoryEstimate - fitMemoryEstimate;
        long nestedMinimumMegabytes = MinimumNestedFitMemoryMegabytes(fitMemoryEstimate);
        long nestedReservationBytes = SaturatingMultiply(nestedMinimumMegabytes, Megabyte);
        return CeilingDivide(SaturatingAdd(retainedEstimate, nestedReservationBytes), Megabyte);
    }

    private static long EstimateUnitLabelBytes(int valueUnitLength, int intervalUnitLength)
    {
        long sampleLabelLength = SaturatingAdd(valueUnitLength, "/sample".Length);
        long intervalLabelLength = SaturatingAdd(SaturatingAdd(valueUnitLength, intervalUnitLength), 1);
        long characters = SaturatingAdd(sampleLabelLength, intervalLabelLength);
        return SaturatingAdd(48, SaturatingMultiply(sizeof(char), characters));
    }

    private static long SaturatingAdd(long left, long right)
    {
        return left > long.MaxValue - right ? long.MaxValue : left + right;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static long CeilingDivide(long value, long divisor)
    {
        return value / divisor + (value % divisor == 0 ? 0 : 1);
    }
}
