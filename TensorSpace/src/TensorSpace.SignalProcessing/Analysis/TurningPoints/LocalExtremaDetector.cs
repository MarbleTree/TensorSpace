using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;

namespace TensorSpace.SignalProcessing.Analysis.TurningPoints;

public sealed class LocalExtremaDetector
{
    private const int CheckpointInterval = 256;
    private const long FixedMemoryAllowanceBytes = 4_096;

    private const string InitialPreflightPhase = "turning-point initial preflight";
    private const string ResourcePreflightCompletionPhase = "turning-point resource preflight completion";
    private const string FiniteInputValidationPhase = "turning-point finite-input validation";
    private const string ValidationCompletionPhase = "turning-point finite-input validation completion";
    private const string RunScanPhase = "turning-point maximal-run scan";
    private const string PlateauScanPhase = "turning-point plateau scan";
    private const string EventConstructionPhase = "turning-point event construction";
    private const string ResultPublicationPhase = "turning-point immutable result publication";
    private const string FinalPublicationPhase = "turning-point final result publication";

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.analysis.turning-points.local-extrema",
        new Version(1, 0, 0),
        AlgorithmCapability.Decompose,
        "Strict observed extrema and exact-equality plateaus on finite uniformly sampled observations",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public LocalExtremaDetector()
    {
    }

    internal LocalExtremaDetector(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public static AlgorithmDescriptor AlgorithmDescriptor => Descriptor;

    public NumericResult<TurningPointResult> Detect(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, InitialPreflightPhase);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        if (!input.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null
            || string.IsNullOrWhiteSpace(sampleIntervalUnit)
            || !double.IsFinite(sampleInterval)
            || sampleInterval <= 0)
        {
            return NumericResult<TurningPointResult>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "Local extrema require a uniform axis with a positive finite sample interval and explicit unit.");
        }

        int inputCount = input.Count;
        if (inputCount < 3)
        {
            return NumericResult<TurningPointResult>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                "Local extrema require at least three observations.");
        }

        long preflightEstimatedWorkUnits = EstimatePreflightWorkUnits(inputCount);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(inputCount);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1_048_576L;
        if (preflightEstimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<TurningPointResult>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Local-extrema detection requires a preflight estimate of {preflightEstimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes; the configured work or whole-MiB memory budget is insufficient.");
        }

        executionFailure = CheckExecution(context, stopwatch, ResourcePreflightCompletionPhase);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        for (int i = 0; i < inputCount; i++)
        {
            if ((i & (CheckpointInterval - 1)) == 0)
            {
                executionFailure = CheckExecution(context, stopwatch, FiniteInputValidationPhase);
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<TurningPointResult>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Local-extrema detection requires finite observations; sample {i} is not finite.");
            }
        }

        executionFailure = CheckExecution(context, stopwatch, ValidationCompletionPhase);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        executionFailure = CheckExecution(context, stopwatch, RunScanPhase);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        int maximumEventCount = inputCount - 2;
        TurningPoint[]? events = null;
        int eventCount = 0;
        int maximumCount = 0;
        int minimumCount = 0;
        int strictExtremumCount = 0;
        int plateauExtremumCount = 0;
        int runStart = 0;

        while (runStart < inputCount)
        {
            executionFailure = CheckExecution(context, stopwatch, RunScanPhase);
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            int runEnd = runStart;
            double value = input[runStart];
            while (runEnd < inputCount - 1)
            {
                if (runEnd > runStart && ((runEnd - runStart) & (CheckpointInterval - 1)) == 0)
                {
                    executionFailure = CheckExecution(context, stopwatch, PlateauScanPhase);
                    if (executionFailure is not null)
                    {
                        return Fail(executionFailure);
                    }
                }

                if (input[runEnd + 1] != value)
                {
                    break;
                }

                runEnd++;
            }

            if (runStart > 0 && runEnd < inputCount - 1)
            {
                double left = input[runStart - 1];
                double right = input[runEnd + 1];
                TurningPointKind? kind = null;
                if (left < value && value > right)
                {
                    kind = TurningPointKind.Maximum;
                }
                else if (left > value && value < right)
                {
                    kind = TurningPointKind.Minimum;
                }

                if (kind.HasValue)
                {
                    executionFailure = CheckExecution(context, stopwatch, EventConstructionPhase);
                    if (executionFailure is not null)
                    {
                        return Fail(executionFailure);
                    }

                    int representativeIndex = runStart + ((runEnd - runStart) / 2);
                    TurningPoint turningPoint = new(
                        kind.Value,
                        representativeIndex,
                        input[representativeIndex],
                        runStart,
                        runEnd,
                        runEnd + 1,
                        runEnd + 1);
                    if (!TryAppend(ref events, ref eventCount, maximumEventCount, turningPoint))
                    {
                        return NumericResult<TurningPointResult>.Failure(
                            AnalysisErrorCodes.NumericalFailure,
                            "The bounded turning-point construction buffer exceeded its proven event capacity.");
                    }

                    if (kind.Value == TurningPointKind.Maximum)
                    {
                        maximumCount++;
                    }
                    else
                    {
                        minimumCount++;
                    }

                    if (runStart == runEnd)
                    {
                        strictExtremumCount++;
                    }
                    else
                    {
                        plateauExtremumCount++;
                    }
                }
            }

            runStart = runEnd + 1;
        }

        long realizedEstimatedWorkUnits = EstimateRealizedWorkUnits(inputCount, eventCount);
        ImmutableArray<TurningPoint> immutableEvents;
        executionFailure = CheckExecution(context, stopwatch, ResultPublicationPhase);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        if (eventCount == 0)
        {
            immutableEvents = ImmutableArray<TurningPoint>.Empty;
        }
        else
        {
            if (events!.Length != eventCount)
            {
                Array.Resize(ref events, eventCount);
            }

            executionFailure = CheckExecution(context, stopwatch, ResultPublicationPhase);
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            immutableEvents = ImmutableCollectionsMarshal.AsImmutableArray(events);
        }

        TurningPointDiagnostics diagnostics = new(
            Descriptor,
            inputCount,
            eventCount,
            maximumCount,
            minimumCount,
            strictExtremumCount,
            plateauExtremumCount,
            input.ValueUnit,
            sampleInterval,
            sampleIntervalUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy,
            preflightEstimatedWorkUnits,
            realizedEstimatedWorkUnits,
            estimatedAdditionalMemoryBytes);
        TurningPointResult result = new(immutableEvents, diagnostics);
        NumericResult<TurningPointResult> success = NumericResult<TurningPointResult>.Success(result);

        executionFailure = CheckExecution(context, stopwatch, FinalPublicationPhase);
        return executionFailure is null ? success : Fail(executionFailure);
    }

    internal static long EstimatePreflightWorkUnits(int observationCount)
    {
        if (observationCount < 3)
        {
            return long.MaxValue;
        }

        return (4L * observationCount) - 4L;
    }

    internal static long EstimateRealizedWorkUnits(int observationCount, int eventCount)
    {
        if (observationCount < 3 || eventCount < 0 || eventCount > observationCount - 2)
        {
            return long.MaxValue;
        }

        return (2L * observationCount) + (2L * eventCount);
    }

    internal static long EstimateAdditionalMemoryBytes(int observationCount)
    {
        if (observationCount < 3)
        {
            return long.MaxValue;
        }

        long maximumEventCount = (long)observationCount - 2L;
        long eventStorage = SaturatingMultiply(
            SaturatingMultiply(2L, maximumEventCount),
            Unsafe.SizeOf<TurningPoint>());
        return SaturatingAdd(FixedMemoryAllowanceBytes, eventStorage);
    }

    internal static long EstimateAdditionalMemoryBytes(int observationCount, int eventSizeBytes)
    {
        if (observationCount < 3 || eventSizeBytes <= 0)
        {
            return long.MaxValue;
        }

        long maximumEventCount = (long)observationCount - 2L;
        long eventStorage = SaturatingMultiply(
            SaturatingMultiply(2L, maximumEventCount),
            eventSizeBytes);
        return SaturatingAdd(FixedMemoryAllowanceBytes, eventStorage);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        _checkpointObserver?.Invoke(phase);
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                AnalysisErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    AnalysisErrorCodes.TimeBudgetExceeded,
                    $"The configured wall-clock budget was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static bool TryAppend(
        ref TurningPoint[]? events,
        ref int eventCount,
        int maximumEventCount,
        TurningPoint turningPoint)
    {
        if (eventCount >= maximumEventCount)
        {
            return false;
        }

        if (events is null)
        {
            events = new TurningPoint[Math.Min(4, maximumEventCount)];
        }
        else if (eventCount == events.Length)
        {
            int newCapacity = (int)Math.Min(maximumEventCount, 2L * events.Length);
            if (newCapacity <= events.Length)
            {
                return false;
            }

            Array.Resize(ref events, newCapacity);
        }

        events[eventCount++] = turningPoint;
        return true;
    }

    private static long SaturatingAdd(long left, long right)
    {
        return left > long.MaxValue - right ? long.MaxValue : left + right;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static NumericResult<TurningPointResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<TurningPointResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
