namespace TensorSpace.SignalProcessing.CurveFitting;

internal static class CurveFitPolicy
{
    internal static readonly double MachineEpsilon = 2.2204460492503131e-16;

    internal static double RankTolerance(int sampleCount, int parameterCount, double maximumSingularValue)
    {
        return Math.Max(sampleCount, parameterCount) * MachineEpsilon * maximumSingularValue;
    }

    internal static bool CountSingularValue(double singularValue, double rankTolerance)
    {
        return singularValue > rankTolerance;
    }

    internal static double ConditionNumber(double maximumSingularValue, double minimumSingularValue)
    {
        return maximumSingularValue / minimumSingularValue;
    }

    internal static double IllConditioningThreshold()
    {
        return 1 / Math.Sqrt(MachineEpsilon);
    }

    internal static bool IllConditioned(double conditionNumber, double illConditioningThreshold)
    {
        return conditionNumber > illConditioningThreshold;
    }

    // A normalized design column can only be divided by a positive finite norm.
    internal static bool TryNormalizedDesignColumnNorm(double scale, double sumSquares, out double columnNorm)
    {
        columnNorm = scale == 0 ? 0 : scale * Math.Sqrt(sumSquares);
        return columnNorm != 0 && double.IsFinite(columnNorm);
    }
}
