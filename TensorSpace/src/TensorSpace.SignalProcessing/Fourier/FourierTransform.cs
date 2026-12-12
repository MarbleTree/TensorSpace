using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierTransform
{
    public const int MaxSupportedTransformLength = 1 << 29;
    private const long MaxBluesteinInternalLength = 1L << 30;
    private const int ComplexBytes = 16;
    private const long FixedOverheadBytes = 1024;

    private static readonly AlgorithmDescriptor ForwardDescriptor = new(
        "fourier.forward",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    private static readonly AlgorithmDescriptor InverseDescriptor = new(
        "fourier.inverse",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    private readonly FourierBackendAdapter _backendAdapter;
    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public FourierTransform()
    {
        _backendAdapter = FourierBackendAdapter.DefaultAdapter();
        _checkpointObserver = null;
        _elapsedTimeProvider = null;
    }

    internal FourierTransform(
        FourierBackendAdapter backendAdapter,
        Action<string>? checkpointObserver = null,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(backendAdapter);

        _backendAdapter = backendAdapter;
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor ForwardAlgorithmDescriptor => ForwardDescriptor;

    public AlgorithmDescriptor InverseAlgorithmDescriptor => InverseDescriptor;

    public NumericResult<FourierTransformResult> Forward(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
        NumericContext context)
    {
        return Transform(input, normalization, FourierDirection.Forward, ForwardDescriptor, context);
    }

    public NumericResult<FourierTransformResult> Inverse(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
        NumericContext context)
    {
        return Transform(input, normalization, FourierDirection.Inverse, InverseDescriptor, context);
    }

    private NumericResult<FourierTransformResult> Transform(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
        FourierDirection direction,
        AlgorithmDescriptor algorithm,
        NumericContext context)
    {
        // Step 1: constant-time argument and length validation. No element of the input is read here.
        ArgumentNullException.ThrowIfNull(context);
        if (!Enum.IsDefined(normalization))
        {
            throw new ArgumentOutOfRangeException(nameof(normalization), normalization, "Unsupported normalization.");
        }

        if (input.Length == 0)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.EmptyInput,
                "A Fourier transform requires at least one coefficient.");
        }

        if (input.Length > MaxSupportedTransformLength)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A transform length of {input.Length} exceeds the supported limit {MaxSupportedTransformLength}.");
        }

        // Step 2: initial cancellation and deadline checkpoint.
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "initial validation");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 3: checked work and memory estimate calculation.
        int length = input.Length;
        FourierBackendPath backendPath = IsPowerOfTwo(length) ? FourierBackendPath.Radix2 : FourierBackendPath.Bluestein;
        long internalTransformLength;
        long estimatedWorkUnits;
        long estimatedAdditionalMemoryBytes;

        if (backendPath == FourierBackendPath.Radix2)
        {
            internalTransformLength = length;
            int levels = CeilingLog2(internalTransformLength);
            estimatedWorkUnits = checked((long)length * (levels + 6L));
            estimatedAdditionalMemoryBytes = checked((ComplexBytes * 2L * (long)length) + FixedOverheadBytes);
        }
        else
        {
            long twoNMinusOne = checked((2L * (long)length) - 1L);
            if (twoNMinusOne > MaxBluesteinInternalLength)
            {
                return NumericResult<FourierTransformResult>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A Bluestein internal transform length of at least {twoNMinusOne} exceeds the vendor limit {MaxBluesteinInternalLength}.");
            }

            internalTransformLength = PowerOfTwoAtOrAbove(twoNMinusOne);
            int levels = CeilingLog2(internalTransformLength);
            estimatedWorkUnits = checked(
                (3L * internalTransformLength * (levels + 1L))
                + (7L * (long)length)
                + (3L * internalTransformLength)
                + 4L);
            estimatedAdditionalMemoryBytes = checked(
                (ComplexBytes * 3L * (long)length)
                + (ComplexBytes * 2L * internalTransformLength)
                + FixedOverheadBytes);
        }

        if (internalTransformLength > int.MaxValue)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A Bluestein internal transform length of {internalTransformLength} is not representable as a positive length.");
        }

        // Step 4: work and memory preflight. This may fail before any element of the input is read.
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024L * 1024L;
        if (estimatedWorkUnits > context.Budget.MaxIterations || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.ResourceBudgetExceeded,
                $"A length-{length} Fourier transform requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        // Step 5: checkpointed finite-input validation.
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            Complex element = input[index];
            if (!double.IsFinite(element.Real) || !double.IsFinite(element.Imaginary))
            {
                return NumericResult<FourierTransformResult>.Failure(
                    FourierErrorCodes.NonFiniteInput,
                    $"A Fourier transform requires finite input components; element {index} is not finite.");
            }
        }

        // Step 6: private buffer allocation and per-element copy. The caller's span is never retained or written.
        Complex[] work = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "input copy");
            if (failure is not null)
            {
                return Fail(failure);
            }

            work[index] = input[index];
        }

        // Step 7: dispatch checkpoint.
        failure = CheckExecution(context, stopwatch, "fourier backend dispatch");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 8: single backend call. No checkpoint exists inside this call; the vendor transform is uninterruptible.
        if (direction == FourierDirection.Forward)
        {
            _backendAdapter.RunForward(work);
        }
        else
        {
            _backendAdapter.RunInverse(work);
        }

        // Step 9: backend completion checkpoint.
        failure = CheckExecution(context, stopwatch, "fourier backend completion");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 10: output validation and normalization, fused into one checkpointed pass.
        double scaleFactor = FourierNormalizationScale.ScaleFactor(normalization, direction, length);
        if (!double.IsFinite(scaleFactor) || scaleFactor <= 0d)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.ScaleNotRepresentable,
                $"The normalization scale factor for length {length} is not representable.");
        }

        ImmutableArray<Complex>.Builder coefficient = ImmutableArray.CreateBuilder<Complex>(length);
        int underflowCount = 0;
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "output normalization");
            if (failure is not null)
            {
                return Fail(failure);
            }

            Complex value = work[index];
            if (!double.IsFinite(value.Real) || !double.IsFinite(value.Imaginary))
            {
                return NumericResult<FourierTransformResult>.Failure(
                    FourierErrorCodes.NonFiniteOutput,
                    $"The backend produced a non-finite coefficient at element {index}; no partial result is published.");
            }

            Complex scaled = new Complex(value.Real * scaleFactor, value.Imaginary * scaleFactor);
            if ((value.Real != 0d || value.Imaginary != 0d) && scaled.Real == 0d && scaled.Imaginary == 0d)
            {
                underflowCount++;
            }

            coefficient.Add(scaled);
        }

        // Step 11: complete immutable result construction.
        FourierTransformResult result = new(
            length,
            direction,
            normalization,
            scaleFactor,
            coefficient.MoveToImmutable(),
            backendPath,
            (int)internalTransformLength,
            new FourierBackendProvenance(backendPath, (int)internalTransformLength),
            algorithm);

        // Step 12: complete NumericResult success construction.
        NumericResult<FourierTransformResult> published = NumericResult<FourierTransformResult>.Success(
            result,
            underflowCount == 0
                ? null
                : [new NumericWarning(
                    FourierWarningCodes.NormalizationUnderflow,
                    $"The normalization scaling pass flushed {underflowCount} nonzero coefficient(s) to zero.")]);

        // Step 13: final publication checkpoint.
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

    private static NumericResult<FourierTransformResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<FourierTransformResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static bool IsPowerOfTwo(int value)
    {
        return value > 0 && (value & (value - 1)) == 0;
    }

    private static long PowerOfTwoAtOrAbove(long value)
    {
        return value <= 1 ? 1L : 1L << CeilingLog2(value);
    }

    private static int CeilingLog2(long value)
    {
        if (value <= 1)
        {
            return 0;
        }

        long remaining = value - 1;
        int log = 0;
        while (remaining != 0)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }
}
