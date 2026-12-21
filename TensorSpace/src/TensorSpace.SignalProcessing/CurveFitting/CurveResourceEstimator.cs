namespace TensorSpace.SignalProcessing.CurveFitting;

// F127: the inventories below are engineering estimates of the expected cost of the
// operation for the given sample count, not guaranteed allocator ceilings. They are
// frozen for T7.1 and reconciled with the actual allocation plan in
// docs/T7.1-REVIEW-REFINEMENT.md.
internal static class CurveResourceEstimator
{
    internal const int EstimateVersion = 1;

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
            return checked((110L * sampleCount) + 273L);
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
            return checked((80L * sampleCount) + 2648L);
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
            return checked((80L * sampleCount) + 2840L);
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
        return 224;
    }

    internal static long BatchEvaluationMemoryBytes(int coordinateCount)
    {
        try
        {
            return checked((8L * coordinateCount) + 224L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }
}
