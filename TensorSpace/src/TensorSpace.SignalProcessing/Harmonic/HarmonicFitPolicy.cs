namespace TensorSpace.SignalProcessing.Harmonic;

internal static class HarmonicFitPolicy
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
}
