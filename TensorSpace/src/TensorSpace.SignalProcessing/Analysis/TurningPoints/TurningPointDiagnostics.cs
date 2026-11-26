using System.Runtime.CompilerServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Analysis.TurningPoints;

public sealed class TurningPointDiagnostics
{
    internal TurningPointDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        int inputObservationCount,
        int eventCount,
        int maximumCount,
        int minimumCount,
        int strictExtremumCount,
        int plateauExtremumCount,
        string inputValueUnit,
        double sampleInterval,
        string sampleIntervalUnit,
        MissingValuePolicy missingValuePolicy,
        InfiniteValuePolicy infiniteValuePolicy,
        long preflightEstimatedWorkUnits,
        long realizedEstimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        ArgumentNullException.ThrowIfNull(algorithmDescriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputValueUnit);
        ArgumentException.ThrowIfNullOrWhiteSpace(sampleIntervalUnit);

        if (inputObservationCount < 3
            || eventCount < 0
            || eventCount > inputObservationCount - 2
            || maximumCount < 0
            || minimumCount < 0
            || maximumCount + minimumCount != eventCount
            || strictExtremumCount < 0
            || plateauExtremumCount < 0
            || strictExtremumCount + plateauExtremumCount != eventCount)
        {
            throw new ArgumentOutOfRangeException(nameof(inputObservationCount), "Turning-point diagnostic counts are inconsistent.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        if (preflightEstimatedWorkUnits <= 0
            || realizedEstimatedWorkUnits <= 0
            || realizedEstimatedWorkUnits > preflightEstimatedWorkUnits
            || estimatedAdditionalMemoryBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(preflightEstimatedWorkUnits), "Turning-point resource estimates are inconsistent.");
        }

        AlgorithmDescriptor = algorithmDescriptor;
        InputObservationCount = inputObservationCount;
        EventCount = eventCount;
        MaximumCount = maximumCount;
        MinimumCount = minimumCount;
        StrictExtremumCount = strictExtremumCount;
        PlateauExtremumCount = plateauExtremumCount;
        InputValueUnit = inputValueUnit.Trim();
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit.Trim();
        MissingValuePolicy = missingValuePolicy;
        InfiniteValuePolicy = infiniteValuePolicy;
        CoordinateConvention = "Integer input-local observation indices; no timestamp conversion or interpolation.";
        ConfirmationAvailabilityConvention = "Both coordinates equal the first observed right outer-neighbor index; batch publication is not incremental.";
        TurningPointSizeBytes = Unsafe.SizeOf<TurningPoint>();
        PreflightEstimatedWorkUnits = preflightEstimatedWorkUnits;
        RealizedEstimatedWorkUnits = realizedEstimatedWorkUnits;
        EstimatedWorkUnits = realizedEstimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int InputObservationCount { get; }

    public int EventCount { get; }

    public int MaximumCount { get; }

    public int MinimumCount { get; }

    public int StrictExtremumCount { get; }

    public int PlateauExtremumCount { get; }

    public string InputValueUnit { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public MissingValuePolicy MissingValuePolicy { get; }

    public InfiniteValuePolicy InfiniteValuePolicy { get; }

    public string CoordinateConvention { get; }

    public string ConfirmationAvailabilityConvention { get; }

    public int TurningPointSizeBytes { get; }

    public int WorkEstimateVersion => 1;

    public long PreflightEstimatedWorkUnits { get; }

    public long RealizedEstimatedWorkUnits { get; }

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
