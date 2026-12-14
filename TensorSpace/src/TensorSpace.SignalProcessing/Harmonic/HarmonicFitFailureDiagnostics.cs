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
        if (singularValues.IsDefault)
        {
            throw new ArgumentNullException(nameof(singularValues), "Failure diagnostics require a materialized singular-value array.");
        }

        if (numericalRank < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numericalRank), numericalRank, "Failure diagnostics require a non-negative numerical rank.");
        }

        if (!double.IsFinite(rankTolerance) || rankTolerance < 0)
        {
            throw new ArgumentException("Failure diagnostics require a non-negative finite rank tolerance.");
        }

        if (!double.IsFinite(maximumSingularValue)
            || !double.IsFinite(minimumSingularValue)
            || minimumSingularValue < 0
            || minimumSingularValue > maximumSingularValue)
        {
            throw new ArgumentException("Failure diagnostics require finite, non-negative, correctly ordered singular-value extrema.");
        }

        if (conditionNumberAvailable && !double.IsFinite(conditionNumber))
        {
            throw new ArgumentException("An available condition number must be finite.");
        }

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
