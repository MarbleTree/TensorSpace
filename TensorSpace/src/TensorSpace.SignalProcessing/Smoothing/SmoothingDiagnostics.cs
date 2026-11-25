using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Smoothing;

public sealed class SmoothingDiagnostics
{
    internal SmoothingDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        int inputSampleCount,
        int outputSampleCount,
        int windowSize,
        int firstValidInputIndex,
        int lastValidInputIndex,
        int warmupSampleCount,
        int outputToInputIndexOffset,
        string endpointAlignmentConvention,
        bool isCausal,
        double? theoreticalGroupDelaySamples,
        double sampleInterval,
        string sampleIntervalUnit,
        string valueUnit,
        int workEstimateVersion,
        long estimatedWorkUnits,
        int memoryEstimateVersion,
        long estimatedAdditionalMemoryBytes)
    {
        ArgumentNullException.ThrowIfNull(algorithmDescriptor);

        if (inputSampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputSampleCount), inputSampleCount, "Input sample count must be greater than zero.");
        }

        if (outputSampleCount <= 0 || outputSampleCount > inputSampleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(outputSampleCount), outputSampleCount, "Output sample count must be positive and no greater than input sample count.");
        }

        if (windowSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(windowSize), windowSize, "Window size must be greater than zero.");
        }

        if (warmupSampleCount < 0 || warmupSampleCount >= inputSampleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(warmupSampleCount), warmupSampleCount, "Warm-up count must be nonnegative and less than input sample count.");
        }

        if (firstValidInputIndex != warmupSampleCount
            || lastValidInputIndex != inputSampleCount - 1
            || outputToInputIndexOffset != warmupSampleCount
            || outputSampleCount != inputSampleCount - warmupSampleCount
            || windowSize != warmupSampleCount + 1)
        {
            throw new ArgumentException("Smoothing coordinate metadata is inconsistent with the complete-window output range.");
        }

        if (string.IsNullOrWhiteSpace(endpointAlignmentConvention))
        {
            throw new ArgumentException("Endpoint alignment convention is required.", nameof(endpointAlignmentConvention));
        }

        string normalizedAlignment = endpointAlignmentConvention.Trim();
        if (string.Equals(algorithmDescriptor.Id, "tensorspace.signal.identity", StringComparison.Ordinal))
        {
            if (windowSize != 1
                || warmupSampleCount != 0
                || !string.Equals(normalizedAlignment, SmoothingAlignmentConventions.InputSample, StringComparison.Ordinal)
                || !isCausal
                || theoreticalGroupDelaySamples != 0)
            {
                throw new ArgumentException("Identity diagnostics must use input-sample alignment, zero warm-up, causality, and zero delay.");
            }
        }
        else if (string.Equals(
                     algorithmDescriptor.Id,
                     "tensorspace.signal.smoothing.simple-moving-average.trailing",
                     StringComparison.Ordinal))
        {
            if (!string.Equals(normalizedAlignment, SmoothingAlignmentConventions.TrailingWindowEndpoint, StringComparison.Ordinal)
                || !isCausal
                || theoreticalGroupDelaySamples != warmupSampleCount / 2d)
            {
                throw new ArgumentException("Trailing SMA diagnostics must use causal trailing-endpoint alignment and its theoretical group delay.");
            }
        }
        else
        {
            throw new ArgumentException("Smoothing diagnostics currently support only TensorSpace identity and complete trailing-window algorithms.", nameof(algorithmDescriptor));
        }

        if (theoreticalGroupDelaySamples.HasValue
            && (!double.IsFinite(theoreticalGroupDelaySamples.Value) || theoreticalGroupDelaySamples.Value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(theoreticalGroupDelaySamples), theoreticalGroupDelaySamples, "Theoretical group delay must be finite and nonnegative when provided.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(sampleIntervalUnit))
        {
            throw new ArgumentException("Sample interval unit is required.", nameof(sampleIntervalUnit));
        }

        if (string.IsNullOrWhiteSpace(valueUnit))
        {
            throw new ArgumentException("Value unit is required.", nameof(valueUnit));
        }

        if (workEstimateVersion <= 0 || estimatedWorkUnits <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workEstimateVersion), "Work estimate version and work units must be positive.");
        }

        if (memoryEstimateVersion <= 0 || estimatedAdditionalMemoryBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(memoryEstimateVersion), "Memory estimate version and additional memory must be positive.");
        }

        AlgorithmDescriptor = algorithmDescriptor;
        InputSampleCount = inputSampleCount;
        OutputSampleCount = outputSampleCount;
        WindowSize = windowSize;
        FirstValidInputIndex = firstValidInputIndex;
        LastValidInputIndex = lastValidInputIndex;
        WarmupSampleCount = warmupSampleCount;
        OutputToInputIndexOffset = outputToInputIndexOffset;
        EndpointAlignmentConvention = normalizedAlignment;
        IsCausal = isCausal;
        TheoreticalGroupDelaySamples = theoreticalGroupDelaySamples;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit.Trim();
        ValueUnit = valueUnit.Trim();
        WorkEstimateVersion = workEstimateVersion;
        EstimatedWorkUnits = estimatedWorkUnits;
        MemoryEstimateVersion = memoryEstimateVersion;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int InputSampleCount { get; }

    public int OutputSampleCount { get; }

    public int WindowSize { get; }

    public int FirstValidInputIndex { get; }

    public int LastValidInputIndex { get; }

    public int WarmupSampleCount { get; }

    public int OutputToInputIndexOffset { get; }

    public string EndpointAlignmentConvention { get; }

    public bool IsCausal { get; }

    public double? TheoreticalGroupDelaySamples { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string ValueUnit { get; }

    public int WorkEstimateVersion { get; }

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion { get; }

    public long EstimatedAdditionalMemoryBytes { get; }
}
