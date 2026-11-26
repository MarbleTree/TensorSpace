using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

public sealed class DifferentialDiagnostics
{
    internal DifferentialDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        int inputSampleCount,
        int outputSampleCount,
        int order,
        double sampleInterval,
        string sampleIntervalUnit,
        string inputValueUnit,
        string outputValueUnit,
        int nonzeroUnderflowCount,
        int? firstNonzeroUnderflowOutputIndex,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        ArgumentNullException.ThrowIfNull(algorithmDescriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(sampleIntervalUnit);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputValueUnit);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputValueUnit);

        if (order is not (1 or 2)
            || inputSampleCount < order + 1
            || outputSampleCount != inputSampleCount - order)
        {
            throw new ArgumentOutOfRangeException(nameof(inputSampleCount), "Differential counts must match the complete backward stencil.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (nonzeroUnderflowCount < 0 || nonzeroUnderflowCount > outputSampleCount
            || (nonzeroUnderflowCount == 0) != (firstNonzeroUnderflowOutputIndex is null)
            || (firstNonzeroUnderflowOutputIndex.HasValue
                && (firstNonzeroUnderflowOutputIndex.Value < 0 || firstNonzeroUnderflowOutputIndex.Value >= outputSampleCount)))
        {
            throw new ArgumentOutOfRangeException(nameof(nonzeroUnderflowCount), "Underflow metadata is inconsistent with the output count.");
        }

        if (estimatedWorkUnits <= 0 || estimatedAdditionalMemoryBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(estimatedWorkUnits), "Differential resource estimates must be positive.");
        }

        AlgorithmDescriptor = algorithmDescriptor;
        InputSampleCount = inputSampleCount;
        OutputSampleCount = outputSampleCount;
        Order = order;
        WarmupSampleCount = order;
        FirstInputEndpointIndex = order;
        LastInputEndpointIndex = inputSampleCount - 1;
        OutputToInputIndexOffset = order;
        EvaluationCoordinateOffset = order == 1 ? 0.5 : 1;
        AvailabilityCoordinateOffset = order;
        IsCausal = true;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit.Trim();
        InputValueUnit = inputValueUnit.Trim();
        OutputValueUnit = outputValueUnit.Trim();
        NonzeroUnderflowCount = nonzeroUnderflowCount;
        FirstNonzeroUnderflowOutputIndex = firstNonzeroUnderflowOutputIndex;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int InputSampleCount { get; }

    public int OutputSampleCount { get; }

    public int Order { get; }

    public int WarmupSampleCount { get; }

    public int FirstInputEndpointIndex { get; }

    public int LastInputEndpointIndex { get; }

    public int OutputToInputIndexOffset { get; }

    public double EvaluationCoordinateOffset { get; }

    public double AvailabilityCoordinateOffset { get; }

    public bool IsCausal { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string InputValueUnit { get; }

    public string OutputValueUnit { get; }

    public int NonzeroUnderflowCount { get; }

    public int? FirstNonzeroUnderflowOutputIndex { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
