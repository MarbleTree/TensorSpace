using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierShift
{
    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public FourierShift()
    {
        _checkpointObserver = null;
        _elapsedTimeProvider = null;
    }

    internal FourierShift(
        Action<string>? checkpointObserver = null,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor ShiftAlgorithmDescriptor => FourierUtilityDescriptors.Shift;

    public AlgorithmDescriptor InverseShiftAlgorithmDescriptor => FourierUtilityDescriptors.InverseShift;

    public NumericResult<FourierShiftResult> Shift(
        Complex[] input,
        NumericContext? context = null)
    {
        return Permute(input, context ?? new NumericContext(), forward: true);
    }

    public NumericResult<FourierShiftResult> InverseShift(
        Complex[] input,
        NumericContext? context = null)
    {
        return Permute(input, context ?? new NumericContext(), forward: false);
    }

    private NumericResult<FourierShiftResult> Permute(
        Complex[] input,
        NumericContext context,
        bool forward)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Step 1: constant-time argument validation. No element of the input is read here.
        ArgumentNullException.ThrowIfNull(input);
        if (input.Length == 0)
        {
            return NumericResult<FourierShiftResult>.Failure(
                FourierErrorCodes.EmptyInput,
                "A coefficient permutation requires at least one coefficient.");
        }

        if (input.Length > FourierTransform.MaxSupportedTransformLength)
        {
            return NumericResult<FourierShiftResult>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A permutation of {input.Length} coefficients exceeds the supported limit {FourierTransform.MaxSupportedTransformLength}.");
        }

        // Step 2: initial cancellation and deadline checkpoint.
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "initial validation");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 3: checked work and memory preflight, before any allocation.
        int length = input.Length;
        int shiftAmount = (length / 2) + (length % 2);
        long estimatedWorkUnits = 2L * (long)length;
        long estimatedAdditionalMemoryBytes = (16L * (long)length) + 512L;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024L * 1024L;
        if (estimatedWorkUnits > context.Budget.MaxIterations || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FourierShiftResult>.Failure(
                FourierErrorCodes.ResourceBudgetExceeded,
                $"A length-{length} coefficient permutation requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        ImmutableArray<Complex>.Builder coefficient = ImmutableArray.CreateBuilder<Complex>(length);

        // Step 4: checkpointed permutation. Coefficients are moved, never recomputed, so the caller's
        // binary64 component bits are preserved element-for-element.
        for (int position = 0; position < length; position++)
        {
            failure = CheckExecution(context, stopwatch, "coefficient permutation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            int sourceIndex = forward
                ? OriginalIndexAtShiftedPositionUnchecked(position, length)
                : ShiftedPositionOfOriginalIndexUnchecked(position, length);

            Complex element = input[sourceIndex];
            if (!double.IsFinite(element.Real) || !double.IsFinite(element.Imaginary))
            {
                return NumericResult<FourierShiftResult>.Failure(
                    FourierErrorCodes.NonFiniteInput,
                    $"A non-finite coefficient at original bin {sourceIndex} cannot be permuted; no partial result is published.");
            }

            coefficient.Add(element);
        }

        // Step 5: complete immutable result construction.
        FourierShiftResult result = new(length, shiftAmount, coefficient.MoveToImmutable());

        // Step 6: complete NumericResult success construction.
        NumericResult<FourierShiftResult> published = NumericResult<FourierShiftResult>.Success(result);

        // Step 7: final publication checkpoint.
        failure = CheckExecution(context, stopwatch, "result publication");
        return failure is null ? published : Fail(failure);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        _checkpointObserver?.Invoke(phase);

        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                FourierErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    FourierErrorCodes.TimeBudgetExceeded,
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static NumericResult<FourierShiftResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<FourierShiftResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    // (j + h) mod N with h = ceil(N/2), in overflow-safe branch arithmetic (F22).
    private static int OriginalIndexAtShiftedPositionUnchecked(int shiftedPosition, int length)
    {
        int lowerHalf = length / 2;

        return shiftedPosition >= lowerHalf
            ? shiftedPosition - lowerHalf
            : shiftedPosition + (length - lowerHalf);
    }

    // (k - h) mod N with h = ceil(N/2), the exact inverse of the mapping above (F22).
    private static int ShiftedPositionOfOriginalIndexUnchecked(int originalIndex, int length)
    {
        int shiftAmount = (length / 2) + (length % 2);

        return originalIndex >= shiftAmount
            ? originalIndex - shiftAmount
            : originalIndex + (length - shiftAmount);
    }
}
