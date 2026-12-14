using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicFitFailureDiagnostics
{
    internal HarmonicFitFailureDiagnostics(
        int numericalRank,
        double rankTolerance,
        double maximumSingularValue,
        double minimumSingularValue,
        ImmutableArray<double> singularValues,
        bool conditionNumberAvailable,
        double conditionNumber)
    {
        NumericalRank = numericalRank;
        RankTolerance = rankTolerance;
        MaximumSingularValue = maximumSingularValue;
        MinimumSingularValue = minimumSingularValue;
        SingularValues = singularValues;
        ConditionNumberAvailable = conditionNumberAvailable;
        ConditionNumber = conditionNumberAvailable ? conditionNumber : 0;
    }

    public int NumericalRank { get; }

    public double RankTolerance { get; }

    public double MaximumSingularValue { get; }

    public double MinimumSingularValue { get; }

    public ImmutableArray<double> SingularValues { get; }

    public bool ConditionNumberAvailable { get; }

    public double ConditionNumber { get; }
}
