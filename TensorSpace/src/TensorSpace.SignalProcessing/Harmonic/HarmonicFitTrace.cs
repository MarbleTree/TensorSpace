using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

internal sealed class HarmonicFitTrace
{
    public HarmonicFitFailureStage Stage { get; set; }

    public HarmonicSingularValueRetention Retention { get; set; }

    public int NumericalRank { get; set; }

    public double RankTolerance { get; set; }

    public double MaximumSingularValue { get; set; }

    public double MinimumSingularValue { get; set; }

    public ImmutableArray<double> SingularValues { get; set; }

    public bool ConditionNumberAvailable { get; set; }

    public double ConditionNumber { get; set; }
}
