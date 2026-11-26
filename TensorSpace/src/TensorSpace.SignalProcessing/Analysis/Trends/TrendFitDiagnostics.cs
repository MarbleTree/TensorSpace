using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

public readonly record struct TrendFitDiagnostics(
    int ParameterCount,
    int NumericalRank,
    double RankTolerance,
    double ConditionNumber,
    IllConditioningPolicy IllConditioningPolicy);
