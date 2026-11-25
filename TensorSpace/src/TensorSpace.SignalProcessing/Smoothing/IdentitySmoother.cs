using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Smoothing;

public sealed class IdentitySmoother : ISignalSmoother
{
    private const int EstimateVersion = 1;
    private const long EstimatedOutputOverheadBytes = 256;
    private const string AlignmentConvention = "input-sample";

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.identity",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "Finite values on a uniform time axis with an explicit positive sample interval and unit",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public IdentitySmoother()
    {
    }

    internal IdentitySmoother(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor AlgorithmDescriptor => Descriptor;

    public NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial validation");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        if (!input.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null)
        {
            return NumericResult<SmoothingResult>.Failure(
                SmoothingErrorCodes.InvalidAxisKind,
                "Identity smoothing requires a uniform time axis with an explicit sample-interval unit.");
        }

        int sampleCount = input.Count;
        long estimatedWorkUnits = EstimateWorkUnits(sampleCount);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(sampleCount);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<SmoothingResult>.Failure(
                SmoothingErrorCodes.ResourceBudgetExceeded,
                $"Identity smoothing requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<SmoothingResult>.Failure(
                    SmoothingErrorCodes.NonFiniteInput,
                    $"Identity smoothing requires finite input values; sample {i} is not finite.");
            }
        }

        NumericResult<bool>? allocationCheck = CheckExecution(context, stopwatch, "residual allocation");
        if (allocationCheck is not null)
        {
            return Fail(allocationCheck);
        }

        double[] residualValues = new double[sampleCount];
        for (int i = 0; i < residualValues.Length; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "residual construction");
            if (failure is not null)
            {
                return Fail(failure);
            }

            residualValues[i] = 0d;
        }

        NumericResult<bool>? constructionCheck = CheckExecution(context, stopwatch, "result construction");
        if (constructionCheck is not null)
        {
            return Fail(constructionCheck);
        }

        SampledSeries residualSeries = new(
            residualValues,
            input.Axis,
            input.ValueUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy);

        SmoothingDiagnostics diagnostics = new(
            Descriptor,
            inputSampleCount: sampleCount,
            outputSampleCount: sampleCount,
            windowSize: 1,
            firstValidInputIndex: 0,
            lastValidInputIndex: sampleCount - 1,
            warmupSampleCount: 0,
            outputToInputIndexOffset: 0,
            endpointAlignmentConvention: AlignmentConvention,
            isCausal: true,
            theoreticalGroupDelaySamples: 0,
            sampleInterval,
            sampleIntervalUnit,
            input.ValueUnit,
            workEstimateVersion: EstimateVersion,
            estimatedWorkUnits,
            memoryEstimateVersion: EstimateVersion,
            estimatedAdditionalMemoryBytes);

        SmoothingResult result = new(input, residualSeries, diagnostics);
        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "result finalization");
        return finalCheck is null
            ? NumericResult<SmoothingResult>.Success(result)
            : Fail(finalCheck);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        _checkpointObserver?.Invoke(phase);

        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                SmoothingErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    SmoothingErrorCodes.TimeBudgetExceeded,
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static long EstimateWorkUnits(int sampleCount)
    {
        try
        {
            return checked((long)sampleCount * 4);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private static long EstimateAdditionalMemoryBytes(int sampleCount)
    {
        try
        {
            return checked(((long)sampleCount * sizeof(double) * 2) + EstimatedOutputOverheadBytes);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private static NumericResult<SmoothingResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<SmoothingResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
