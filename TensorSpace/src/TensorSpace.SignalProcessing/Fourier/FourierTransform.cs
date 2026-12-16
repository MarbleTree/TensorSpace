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

    public AlgorithmDescriptor ForwardAlgorithmDescriptor => FourierAlgorithmDescriptors.Forward;

    public AlgorithmDescriptor InverseAlgorithmDescriptor => FourierAlgorithmDescriptors.Inverse;

    public AlgorithmDescriptor RealForwardAlgorithmDescriptor => FourierAlgorithmDescriptors.RealForward;

    public NumericResult<FourierTransformResult> Forward(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
        NumericContext context)
    {
        return Transform(input, normalization, FourierDirection.Forward, FourierAlgorithmDescriptors.Forward, context);
    }

    public NumericResult<FourierTransformResult> Inverse(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
        NumericContext context)
    {
        return Transform(input, normalization, FourierDirection.Inverse, FourierAlgorithmDescriptors.Inverse, context);
    }

    // T6.3 real-input forward transform: real values are expanded directly into the operation-owned complex
    // working buffer and the accepted complex forward pipeline runs unchanged, so ForwardReal is bitwise equal
    // to Forward on the zero-imaginary expansion. No half-spectrum storage form and no separate engine exists.
    public NumericResult<FourierTransformResult> ForwardReal(
        ReadOnlySpan<double> real,
        FourierNormalization normalization,
        NumericContext context)
    {
        return TransformReal(real, normalization, FourierAlgorithmDescriptors.RealForward, context);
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

        // Step 3: checked work and memory estimate calculation. The planning helper is constant-time,
        // allocation-free and reads no element of the input.
        int length = input.Length;
        FourierTransformPlan plan = FourierTransformPlan.Create(length);
        if (plan.Status != FourierPlanStatus.Eligible)
        {
            return Fail(plan.Status switch
            {
                FourierPlanStatus.ExceedsVendorInternalLength => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A Bluestein internal transform length of at least {plan.RequiredInternalLength} exceeds the vendor limit {FourierTransformPlan.MaxBluesteinInternalLength}."),
                FourierPlanStatus.ExceedsIntegerLength => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A Bluestein internal transform length of {plan.RequiredInternalLength} is not representable as a positive length."),
                _ => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A transform length of {length} exceeds the supported limit {MaxSupportedTransformLength}."),
            });
        }

        FourierBackendPath backendPath = plan.BackendPath;
        int internalTransformLength = plan.InternalTransformLength;
        long estimatedWorkUnits = plan.WorkUnits;
        long estimatedAdditionalMemoryBytes = plan.MemoryBytes;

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

        // Steps 7-13 are shared with ForwardReal, so the two operations are bitwise identical once the
        // caller's input has been turned into the operation-owned working buffer.
        return Complete(work, length, backendPath, internalTransformLength, normalization, direction, algorithm, context, stopwatch);
    }

    private NumericResult<FourierTransformResult> TransformReal(
        ReadOnlySpan<double> real,
        FourierNormalization normalization,
        AlgorithmDescriptor algorithm,
        NumericContext context)
    {
        // Step 1: constant-time argument and length validation. No element of the input is read here.
        ArgumentNullException.ThrowIfNull(context);
        if (!Enum.IsDefined(normalization))
        {
            throw new ArgumentOutOfRangeException(nameof(normalization), normalization, "Unsupported normalization.");
        }

        if (real.Length == 0)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.EmptyInput,
                "A Fourier transform requires at least one coefficient.");
        }

        if (real.Length > MaxSupportedTransformLength)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A transform length of {real.Length} exceeds the supported limit {MaxSupportedTransformLength}.");
        }

        // Step 2: initial cancellation and deadline checkpoint.
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "initial validation");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 3: checked work and memory estimate calculation, using the same planning helper as the complex
        // transform. The accepted real-input forward row is W_path(N) + 4*N, and the complex plan row already
        // carries W_path(N) + 3*N, so the row is the plan row plus the extra imaginary-zero write of the
        // expansion pass.
        int length = real.Length;
        FourierTransformPlan plan = FourierTransformPlan.Create(length);
        if (plan.Status != FourierPlanStatus.Eligible)
        {
            return Fail(plan.Status switch
            {
                FourierPlanStatus.ExceedsVendorInternalLength => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A Bluestein internal transform length of at least {plan.RequiredInternalLength} exceeds the vendor limit {FourierTransformPlan.MaxBluesteinInternalLength}."),
                FourierPlanStatus.ExceedsIntegerLength => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A Bluestein internal transform length of {plan.RequiredInternalLength} is not representable as a positive length."),
                _ => NumericResult<bool>.Failure(
                    FourierErrorCodes.UnsupportedLength,
                    $"A transform length of {length} exceeds the supported limit {MaxSupportedTransformLength}."),
            });
        }

        FourierBackendPath backendPath = plan.BackendPath;
        int internalTransformLength = plan.InternalTransformLength;
        long estimatedWorkUnits = checked(plan.WorkUnits + (long)length);
        long estimatedAdditionalMemoryBytes = plan.MemoryBytes;

        // Step 4: work and memory preflight. This may fail before any element of the input is read.
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024L * 1024L;
        if (estimatedWorkUnits > context.Budget.MaxIterations || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FourierTransformResult>.Failure(
                FourierErrorCodes.ResourceBudgetExceeded,
                $"A length-{length} Fourier transform requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        // Step 5: checkpointed finite-input validation of the real signal.
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            double value = real[index];
            if (!double.IsFinite(value))
            {
                return NumericResult<FourierTransformResult>.Failure(
                    FourierErrorCodes.NonFiniteInput,
                    $"A Fourier transform requires finite input components; element {index} is not finite.");
            }
        }

        // Step 6: private buffer allocation and real-to-complex expansion. The caller's span is never retained
        // or written; the imaginary part of every expanded element is exactly +0.0.
        Complex[] work = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "input copy");
            if (failure is not null)
            {
                return Fail(failure);
            }

            work[index] = new Complex(real[index], 0d);
        }

        return Complete(work, length, backendPath, internalTransformLength, normalization, FourierDirection.Forward, algorithm, context, stopwatch);
    }

    private NumericResult<FourierTransformResult> Complete(
        Complex[] work,
        int length,
        FourierBackendPath backendPath,
        int internalTransformLength,
        FourierNormalization normalization,
        FourierDirection direction,
        AlgorithmDescriptor algorithm,
        NumericContext context,
        Stopwatch stopwatch)
    {
        // Step 7: dispatch checkpoint.
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "fourier backend dispatch");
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
            internalTransformLength,
            new FourierBackendProvenance(backendPath, internalTransformLength),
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

    }
