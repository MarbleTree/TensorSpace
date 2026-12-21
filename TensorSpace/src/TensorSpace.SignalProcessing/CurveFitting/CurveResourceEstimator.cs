namespace TensorSpace.SignalProcessing.CurveFitting;

// F127/F130: the inventories below are engineering estimates of the expected cost of the
// operation for the given sample count, not guaranteed allocator ceilings. Version 2
// reconciles the memory inventories with the allocation plan actually performed by the
// shared kernel, including the late numerical-failure and interrupted-publication paths;
// the itemized inventory is recorded in docs/T7.1-R2-REVIEW-REFINEMENT.md.
internal static class CurveResourceEstimator
{
    internal const int EstimateVersion = 2;

    internal static long FitWork(int sampleCount)
    {
        try
        {
            return checked((108L * sampleCount) + 254L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long AttemptWork(int sampleCount)
    {
        try
        {
            return checked((110L * sampleCount) + 292L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long FitMemoryBytes(int sampleCount)
    {
        try
        {
            return checked((112L * sampleCount) + 2488L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long AttemptMemoryBytes(int sampleCount)
    {
        try
        {
            return checked((112L * sampleCount) + 3288L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarEvaluationWork()
    {
        return 9;
    }

    internal static long BatchEvaluationWork(int coordinateCount)
    {
        try
        {
            return checked((9L * coordinateCount) + 32L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarEvaluationMemoryBytes()
    {
        return 480;
    }

    internal static long BatchEvaluationMemoryBytes(int coordinateCount)
    {
        try
        {
            return checked((32L * coordinateCount) + 304L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }
}
