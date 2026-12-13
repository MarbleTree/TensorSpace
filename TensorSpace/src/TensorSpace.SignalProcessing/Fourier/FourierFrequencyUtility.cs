using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierFrequencyUtility
{
    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public FourierFrequencyUtility()
    {
        _checkpointObserver = null;
        _elapsedTimeProvider = null;
    }

    internal FourierFrequencyUtility(
        Action<string>? checkpointObserver = null,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor BinCoordinateAlgorithmDescriptor => FourierUtilityDescriptors.BinCoordinate;

    public AlgorithmDescriptor FrequencyAxisAlgorithmDescriptor => FourierUtilityDescriptors.FrequencyAxis;

    public FourierBinCoordinate Resolve(int index, int length)
    {
        ValidateIndexAndLength(index, length);

        int signed = SignedCoordinate(index, length);

        return new(
            index,
            signed,
            (double)signed / (double)length,
            index == 0,
            IsNyquistIndexUnchecked(index, length),
            ConjugatePartnerIndexUnchecked(index, length));
    }

    public int SignedIndex(int index, int length)
    {
        ValidateIndexAndLength(index, length);

        return SignedCoordinate(index, length);
    }

    public int ConjugatePartnerIndex(int index, int length)
    {
        ValidateIndexAndLength(index, length);

        return ConjugatePartnerIndexUnchecked(index, length);
    }

    public bool IsDcIndex(int index, int length)
    {
        ValidateIndexAndLength(index, length);

        return index == 0;
    }

    public bool IsNyquistIndex(int index, int length)
    {
        ValidateIndexAndLength(index, length);

        return IsNyquistIndexUnchecked(index, length);
    }

    public int OriginalIndexAtShiftedPosition(int shiftedPosition, int length)
    {
        ValidateIndexAndLength(shiftedPosition, length);

        return OriginalIndexAtShiftedPositionUnchecked(shiftedPosition, length);
    }

    public int ShiftedPositionOfOriginalIndex(int originalIndex, int length)
    {
        ValidateIndexAndLength(originalIndex, length);

        return ShiftedPositionOfOriginalIndexUnchecked(originalIndex, length);
    }

    public NumericResult<FourierFrequencyAxis> ResolveFrequencyAxis(
        int length,
        double sampleInterval,
        string sampleIntervalUnit,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Step 1: constant-time argument validation, before any allocation.
        if (length < 1)
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.InvalidLength,
                "A frequency axis requires at least one bin.");
        }

        if (length > FourierTransform.MaxSupportedTransformLength)
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A frequency axis of {length} bins exceeds the supported limit {FourierTransform.MaxSupportedTransformLength}.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0d)
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.InvalidSamplingInterval,
                $"A sampling interval of {sampleInterval} is not a finite positive value.");
        }

        if (string.IsNullOrWhiteSpace(sampleIntervalUnit))
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.InvalidSamplingInterval,
                "A frequency axis requires a non-blank sampling interval unit.");
        }

        // Step 2: initial cancellation and deadline checkpoint.
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "initial validation");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 3: checked work and memory preflight, before any allocation.
        long estimatedWorkUnits = (4L * (long)length) + 8L;
        long estimatedAdditionalMemoryBytes = (20L * (long)length) + 1024L;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024L * 1024L;
        if (estimatedWorkUnits > context.Budget.MaxIterations || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.ResourceBudgetExceeded,
                $"A length-{length} frequency axis requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        // Step 4: frequency resolution, reusing the accepted T1 calculation (F14, I-12).
        double frequencyResolution = TensorSpace.SignalProcessing.Spectral.SpectralFrequencyResolution.Calculate(length, sampleInterval);
        if (!double.IsFinite(frequencyResolution) || frequencyResolution <= 0d)
        {
            return NumericResult<FourierFrequencyAxis>.Failure(
                FourierErrorCodes.FrequencyResolutionInvalid,
                $"A length-{length} axis with sampling interval {sampleInterval} has no representable positive frequency resolution.");
        }

        ImmutableArray<int>.Builder signedIndex = ImmutableArray.CreateBuilder<int>(length);
        ImmutableArray<double>.Builder signedCyclesPerSample = ImmutableArray.CreateBuilder<double>(length);
        ImmutableArray<double>.Builder frequency = ImmutableArray.CreateBuilder<double>(length);

        // Step 5: checkpointed coordinate construction.
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "frequency coordinate construction");
            if (failure is not null)
            {
                return Fail(failure);
            }

            int signed = SignedCoordinate(index, length);
            signedIndex.Add(signed);
            signedCyclesPerSample.Add((double)signed / (double)length);

            if (!TryRepresentableProduct(signed, frequencyResolution, out double coordinate))
            {
                return NumericResult<FourierFrequencyAxis>.Failure(
                    FourierErrorCodes.NonFiniteOutput,
                    $"The physical frequency coordinate at bin {index} is not representable; no partial axis is published.");
            }

            frequency.Add(coordinate);
        }

        // Step 6: complete immutable result construction.
        FourierFrequencyAxis axis = new(
            length,
            sampleInterval,
            sampleIntervalUnit,
            frequencyResolution,
            signedIndex.MoveToImmutable(),
            signedCyclesPerSample.MoveToImmutable(),
            frequency.MoveToImmutable());

        // Step 7: complete NumericResult success construction.
        NumericResult<FourierFrequencyAxis> published = NumericResult<FourierFrequencyAxis>.Success(axis);

        // Step 8: final publication checkpoint.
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

    private static NumericResult<FourierFrequencyAxis> Fail(NumericResult<bool> failure)
    {
        return NumericResult<FourierFrequencyAxis>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static void ValidateIndexAndLength(int index, int length)
    {
        if (length < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Frequency-bin arithmetic requires a length of at least one.");
        }

        if (length > FourierTransform.MaxSupportedTransformLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                $"Frequency-bin arithmetic requires a supported transform length no greater than {FourierTransform.MaxSupportedTransformLength}.");
        }

        if (index < 0 || index >= length)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "A frequency-bin index must lie within the transform length.");
        }
    }

    // s(k) = k for k <= floor((N-1)/2), otherwise k - N. Integer arithmetic only.
    private static int SignedCoordinate(int index, int length)
    {
        return index <= (length - 1) / 2 ? index : index - length;
    }

    private static int ConjugatePartnerIndexUnchecked(int index, int length)
    {
        return index == 0 ? 0 : length - index;
    }

    private static bool IsNyquistIndexUnchecked(int index, int length)
    {
        return length % 2 == 0 && index == length / 2;
    }

    // (j + h) mod N with h = ceil(N/2), written as overflow-safe branch arithmetic (F22).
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

    // Exponent-scaled multiply: a large signed index times a large resolution cannot silently
    // produce +/-Inf. Returns false when the exact product is not representable as a finite value.
    private static bool TryRepresentableProduct(int left, double right, out double result)
    {
        if (left == 0)
        {
            result = 0d;
            return true;
        }

        int leftExponent = Math.ILogB(left);
        double leftMantissa = Math.ScaleB(left, -leftExponent);
        int rightExponent = Math.ILogB(right);
        double rightMantissa = Math.ScaleB(right, -rightExponent);

        double mantissa = leftMantissa * rightMantissa;
        if (!double.IsFinite(mantissa))
        {
            result = 0d;
            return false;
        }

        long combinedExponent = (long)leftExponent + (long)rightExponent;
        if (combinedExponent > 1023L)
        {
            result = 0d;
            return false;
        }

        result = Math.ScaleB(mantissa, (int)combinedExponent);

        return double.IsFinite(result);
    }
}
