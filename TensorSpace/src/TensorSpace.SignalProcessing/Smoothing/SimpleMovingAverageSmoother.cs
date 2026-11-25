using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Smoothing;

public sealed class SimpleMovingAverageSmoother : ISignalSmoother
{
    private const int EstimateVersion = 1;
    private const long EstimatedFixedMemoryBytes = 2_048;

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.smoothing.simple-moving-average.trailing",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "Finite values on a uniform time axis with an explicit positive sample interval and unit",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly SimpleMovingAverageOptions _options;
    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public SimpleMovingAverageSmoother(SimpleMovingAverageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    internal SimpleMovingAverageSmoother(
        SimpleMovingAverageOptions options,
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
        : this(options)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor AlgorithmDescriptor => Descriptor;

    public SimpleMovingAverageOptions Options => _options;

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
                "Trailing simple moving average requires a uniform time axis with an explicit sample-interval unit.");
        }

        int inputCount = input.Count;
        int windowSize = _options.WindowSize;
        if (windowSize > inputCount)
        {
            return NumericResult<SmoothingResult>.Failure(
                SmoothingErrorCodes.WindowExceedsInput,
                $"Window size {windowSize} exceeds input sample count {inputCount}.");
        }

        int outputCount = inputCount - windowSize + 1;
        long estimatedWorkUnits = EstimateWorkUnits(inputCount, windowSize);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(outputCount);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<SmoothingResult>.Failure(
                SmoothingErrorCodes.ResourceBudgetExceeded,
                $"Trailing simple moving average requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        for (int i = 0; i < inputCount; i++)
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
                    $"Trailing simple moving average requires finite input values; sample {i} is not finite.");
            }
        }

        NumericResult<bool>? validationCheck = CheckExecution(context, stopwatch, "input validation completion");
        if (validationCheck is not null)
        {
            return Fail(validationCheck);
        }

        NumericResult<bool>? allocationCheck = CheckExecution(context, stopwatch, "output allocation");
        if (allocationCheck is not null)
        {
            return Fail(allocationCheck);
        }

        double[] smoothedValues = new double[outputCount];
        double[] residualValues = new double[outputCount];
        if (windowSize == 1)
        {
            for (int j = 0; j < outputCount; j++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "output construction");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                double endpointValue = input[j];
                smoothedValues[j] = endpointValue;

                failure = CheckExecution(context, stopwatch, "residual calculation");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                residualValues[j] = endpointValue - endpointValue;
            }
        }
        else
        {
            ExactBinary64Accumulator accumulator = new();
            for (int i = 0; i < windowSize; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "accumulator initialization");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                if (!accumulator.TryAdd(input[i]))
                {
                    return NumericalFailure("The exact accumulator exceeded its proven capacity during initialization.");
                }
            }

            if (accumulator.TermCount != windowSize)
            {
                return NumericalFailure("The exact accumulator initialization count invariant failed.");
            }

            for (int j = 0; j < outputCount; j++)
            {
                if (j > 0)
                {
                    NumericResult<bool>? removeCheck = CheckExecution(context, stopwatch, "outgoing sample removal");
                    if (removeCheck is not null)
                    {
                        return Fail(removeCheck);
                    }

                    if (!accumulator.TryRemove(input[j - 1]))
                    {
                        return NumericalFailure("The exact accumulator could not remove the outgoing sample.");
                    }

                    NumericResult<bool>? addCheck = CheckExecution(context, stopwatch, "incoming sample addition");
                    if (addCheck is not null)
                    {
                        return Fail(addCheck);
                    }

                    if (!accumulator.TryAdd(input[j + windowSize - 1]))
                    {
                        return NumericalFailure("The exact accumulator exceeded its proven capacity while adding the incoming sample.");
                    }

                    if (accumulator.TermCount != windowSize)
                    {
                        return NumericalFailure("The rolling accumulator active-window count invariant failed.");
                    }
                }

                NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "mean conversion");
                if (conversionCheck is not null)
                {
                    return Fail(conversionCheck);
                }

                if (!CorrectlyRoundedMeanConverter.TryConvert(
                        accumulator.Magnitude,
                        accumulator.Sign,
                        windowSize,
                        out double mean))
                {
                    return NumericalFailure("The exact window mean could not be represented as a finite correctly rounded binary64 value.");
                }

                conversionCheck = CheckExecution(context, stopwatch, "mean conversion completion");
                if (conversionCheck is not null)
                {
                    return Fail(conversionCheck);
                }

                NumericResult<bool>? residualCheck = CheckExecution(context, stopwatch, "residual calculation");
                if (residualCheck is not null)
                {
                    return Fail(residualCheck);
                }

                double residual = input[j + windowSize - 1] - mean;
                if (!double.IsFinite(residual))
                {
                    return NumericalFailure($"Residual at output sample {j} is not finite.");
                }

                smoothedValues[j] = mean;
                residualValues[j] = residual;
            }
        }

        NumericResult<bool>? constructionCheck = CheckExecution(context, stopwatch, "result construction");
        if (constructionCheck is not null)
        {
            return Fail(constructionCheck);
        }

        TimeAxis outputAxis = TimeAxis.CreateUniform(outputCount, sampleInterval, sampleIntervalUnit);
        SampledSeries smoothedSeries = new(
            smoothedValues,
            outputAxis,
            input.ValueUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy);
        SampledSeries residualSeries = new(
            residualValues,
            outputAxis,
            input.ValueUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy);

        int warmupSampleCount = windowSize - 1;
        SmoothingDiagnostics diagnostics = new(
            Descriptor,
            inputSampleCount: inputCount,
            outputSampleCount: outputCount,
            windowSize,
            firstValidInputIndex: warmupSampleCount,
            lastValidInputIndex: inputCount - 1,
            warmupSampleCount,
            outputToInputIndexOffset: warmupSampleCount,
            endpointAlignmentConvention: SmoothingAlignmentConventions.TrailingWindowEndpoint,
            isCausal: true,
            theoreticalGroupDelaySamples: warmupSampleCount / 2d,
            sampleInterval,
            sampleIntervalUnit,
            input.ValueUnit,
            workEstimateVersion: EstimateVersion,
            estimatedWorkUnits,
            memoryEstimateVersion: EstimateVersion,
            estimatedAdditionalMemoryBytes);

        SmoothingResult result = new(smoothedSeries, residualSeries, diagnostics);
        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "result finalization");
        return finalCheck is null
            ? NumericResult<SmoothingResult>.Success(result)
            : Fail(finalCheck);
    }

    internal static long EstimateWorkUnits(int inputCount, int windowSize)
    {
        long outputCount = (long)inputCount - windowSize + 1;
        if (inputCount <= 0 || windowSize <= 0 || outputCount <= 0)
        {
            return long.MaxValue;
        }

        if (windowSize == 1)
        {
            return SaturatingMultiply(inputCount, 8);
        }

        long accumulatorUpdates = SaturatingAdd(windowSize, SaturatingMultiply(outputCount - 1, 2));
        return SaturatingAdd(
            inputCount,
            SaturatingAdd(accumulatorUpdates, SaturatingMultiply(outputCount, 8)));
    }

    internal static long EstimateAdditionalMemoryBytes(int outputCount)
    {
        if (outputCount <= 0)
        {
            return long.MaxValue;
        }

        return SaturatingAdd(SaturatingMultiply(outputCount, 4L * sizeof(double)), EstimatedFixedMemoryBytes);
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

    private static long SaturatingAdd(long left, long right)
    {
        return left > long.MaxValue - right ? long.MaxValue : left + right;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static NumericResult<SmoothingResult> NumericalFailure(string message)
    {
        return NumericResult<SmoothingResult>.Failure(SmoothingErrorCodes.NumericalFailure, message);
    }

    private static NumericResult<SmoothingResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<SmoothingResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
