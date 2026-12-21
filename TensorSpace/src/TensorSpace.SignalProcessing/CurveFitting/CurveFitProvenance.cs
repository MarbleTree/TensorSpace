using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveFitProvenance
{
    internal CurveFitProvenance(
        AlgorithmDescriptor algorithmDescriptor,
        int sampleCount,
        int parameterCount,
        int numericalRank,
        double rankTolerance,
        bool conditionNumberAvailable,
        double conditionNumber,
        IllConditioningPolicy illConditioningPolicy,
        ImmutableArray<NumericWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(algorithmDescriptor);

        if (sampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount, "Sample count must be positive.");
        }

        if (parameterCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(parameterCount), parameterCount, "Parameter count must be positive.");
        }

        if (numericalRank < 0 || numericalRank > parameterCount)
        {
            throw new ArgumentOutOfRangeException(nameof(numericalRank), numericalRank, "Numerical rank must lie within the parameter count.");
        }

        if (!double.IsFinite(rankTolerance) || rankTolerance < 0)
        {
            throw new ArgumentException("Fit provenance requires a non-negative finite rank tolerance.");
        }

        if (conditionNumberAvailable && !double.IsFinite(conditionNumber))
        {
            throw new ArgumentException("An available condition number must be finite.");
        }

        if (!conditionNumberAvailable && conditionNumber != 0)
        {
            throw new ArgumentException("An unavailable condition number must not carry a value.");
        }

        if (warnings.IsDefault)
        {
            throw new ArgumentNullException(nameof(warnings), "Fit provenance requires a materialized warning array.");
        }

        AlgorithmDescriptor = algorithmDescriptor;
        SampleCount = sampleCount;
        ParameterCount = parameterCount;
        NumericalRank = numericalRank;
        RankTolerance = rankTolerance;
        ConditionNumberAvailable = conditionNumberAvailable;
        ConditionNumber = conditionNumber;
        IllConditioningPolicy = illConditioningPolicy;
        Warnings = warnings;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int SampleCount { get; }

    public int ParameterCount { get; }

    public int NumericalRank { get; }

    public double RankTolerance { get; }

    public bool ConditionNumberAvailable { get; }

    public double ConditionNumber { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public string SolverName => "Math.NET Numerics Householder QR and singular-value-only SVD";

    public string SolverVersion => "5.0.0";

    public ImmutableArray<NumericWarning> Warnings { get; }
}
