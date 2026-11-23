using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicFitProvenance
{
    public HarmonicFitProvenance(
        AlgorithmDescriptor algorithmDescriptor,
        int sampleCount,
        double sampleInterval,
        string sampleIntervalUnit,
        double centerSampleIndex,
        int parameterCount,
        int numericalRank,
        double rankTolerance,
        double conditionNumber,
        IllConditioningPolicy illConditioningPolicy,
        string solverName,
        string solverVersion,
        IEnumerable<NumericWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(algorithmDescriptor);
        ArgumentNullException.ThrowIfNull(warnings);

        if (sampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount, "Sample count must be greater than zero.");
        }

        double expectedCenter = (sampleCount - 1) / 2d;
        if (!double.IsFinite(centerSampleIndex) || centerSampleIndex != expectedCenter)
        {
            throw new ArgumentOutOfRangeException(nameof(centerSampleIndex), centerSampleIndex, "Center sample index must equal (N-1)/2.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (parameterCount <= 0 || parameterCount > sampleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(parameterCount), parameterCount, "Parameter count must be positive and no greater than the sample count.");
        }

        if (numericalRank != parameterCount)
        {
            throw new ArgumentOutOfRangeException(nameof(numericalRank), numericalRank, "A successful harmonic fit must be full rank.");
        }

        if (!double.IsFinite(rankTolerance) || rankTolerance <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rankTolerance), rankTolerance, "Rank tolerance must be finite and greater than zero.");
        }

        if (!double.IsFinite(conditionNumber) || conditionNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(conditionNumber), conditionNumber, "Condition number must be finite and at least one.");
        }

        if (!Enum.IsDefined(illConditioningPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(illConditioningPolicy), illConditioningPolicy, "Unsupported ill-conditioning policy.");
        }

        AlgorithmDescriptor = CopyAlgorithmDescriptor(algorithmDescriptor);
        SampleCount = sampleCount;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = NormalizeRequired(sampleIntervalUnit, nameof(sampleIntervalUnit));
        CenterSampleIndex = centerSampleIndex;
        ParameterCount = parameterCount;
        NumericalRank = numericalRank;
        RankTolerance = rankTolerance;
        ConditionNumber = conditionNumber;
        IllConditioningPolicy = illConditioningPolicy;
        SolverName = NormalizeRequired(solverName, nameof(solverName));
        SolverVersion = NormalizeRequired(solverVersion, nameof(solverVersion));

        ImmutableArray<NumericWarning>.Builder copiedWarnings = ImmutableArray.CreateBuilder<NumericWarning>();
        foreach (NumericWarning? warning in warnings)
        {
            if (warning is null)
            {
                throw new ArgumentException("Warnings must not contain null entries.", nameof(warnings));
            }

            copiedWarnings.Add(new NumericWarning(warning.Code, warning.Message));
        }

        Warnings = copiedWarnings.ToImmutable();
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int SampleCount { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string FrequencyUnit => "cycles per sample";

    public double CenterSampleIndex { get; }

    public int ParameterCount { get; }

    public int NumericalRank { get; }

    public double RankTolerance { get; }

    public double ConditionNumber { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public string SolverName { get; }

    public string SolverVersion { get; }

    public ImmutableArray<NumericWarning> Warnings { get; }

    private static AlgorithmDescriptor CopyAlgorithmDescriptor(AlgorithmDescriptor descriptor)
    {
        return new AlgorithmDescriptor(
            descriptor.Id,
            new Version(descriptor.Version.ToString()),
            descriptor.Capability,
            descriptor.RequiredSamplingAssumption,
            descriptor.OptionsSchemaVersion,
            descriptor.OutputSchemaVersion);
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value is required.", parameterName);
        }

        return value.Trim();
    }
}
