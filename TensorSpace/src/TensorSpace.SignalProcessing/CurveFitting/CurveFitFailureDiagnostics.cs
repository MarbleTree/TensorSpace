namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveFitFailureDiagnostics
{
    internal CurveFitFailureDiagnostics(
        int numericalRank,
        double rankTolerance,
        bool conditionNumberAvailable,
        double conditionNumber)
    {
        if (numericalRank < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numericalRank), numericalRank, "Failure diagnostics require a non-negative numerical rank.");
        }

        if (!double.IsFinite(rankTolerance) || rankTolerance < 0)
        {
            throw new ArgumentException("Failure diagnostics require a non-negative finite rank tolerance.");
        }

        if (conditionNumberAvailable && !double.IsFinite(conditionNumber))
        {
            throw new ArgumentException("An available condition number must be finite.");
        }

        if (!conditionNumberAvailable && conditionNumber != 0)
        {
            throw new ArgumentException("An unavailable condition number must not carry a value.");
        }

        NumericalRank = numericalRank;
        RankTolerance = rankTolerance;
        ConditionNumberAvailable = conditionNumberAvailable;
        ConditionNumberValue = conditionNumber;
    }

    public int NumericalRank { get; }

    public double RankTolerance { get; }

    public bool ConditionNumberAvailable { get; }

    public double? ConditionNumber => ConditionNumberAvailable ? ConditionNumberValue : null;

    private double ConditionNumberValue { get; }
}
