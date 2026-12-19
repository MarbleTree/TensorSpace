using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

public sealed class FourierRealReconstructor
{
    // Accepted single-transform model constant and unit roundoff (T6-NUMERICAL-SPEC.md section 5).
    private const int SingleTransformConstant = 64;
    private const double UnitRoundoff = 1.1102230246251565e-16;

    private readonly FourierBackendAdapter _backendAdapter;
    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public FourierRealReconstructor()
    {
        _backendAdapter = FourierBackendAdapter.DefaultAdapter();
        _checkpointObserver = null;
        _elapsedTimeProvider = null;
    }

    internal FourierRealReconstructor(
        FourierBackendAdapter backendAdapter,
        Action<string>? checkpointObserver = null,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(backendAdapter);

        _backendAdapter = backendAdapter;
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor ReconstructAlgorithmDescriptor => FourierAlgorithmDescriptors.RealReconstruct;

    public NumericResult<FourierRealReconstructionResult> Reconstruct(
        ReadOnlySpan<Complex> input,
        FourierNormalization normalization,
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
            return NumericResult<FourierRealReconstructionResult>.Failure(
                FourierErrorCodes.EmptyInput,
                "A Fourier transform requires at least one coefficient.");
        }

        if (input.Length > FourierTransform.MaxSupportedTransformLength)
        {
            return NumericResult<FourierRealReconstructionResult>.Failure(
                FourierErrorCodes.UnsupportedLength,
                $"A transform length of {input.Length} exceeds the supported limit {FourierTransform.MaxSupportedTransformLength}.");
        }

        // Step 2: initial cancellation and deadline checkpoint.
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "initial validation");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 3: checked work and memory estimate calculation. The accepted real-reconstruction rows are
        // W_path(N) + 9*N and 24*N + 1024 (radix-2) / 40*N + 32*m + 1024 (Bluestein). The complex plan row
        // already carries W_path(N) + 3*N and 32*N + 1024 / 48*N + 32*m + 1024, so the reconstruction rows
        // are the plan row plus six units per element (the symmetry pass, the imaginary-residual scan and the
        // real extraction) and eight bytes per element less (the published array is real, not complex).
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
                    $"A transform length of {length} exceeds the supported limit {FourierTransform.MaxSupportedTransformLength}."),
            });
        }

        FourierBackendPath backendPath = plan.BackendPath;
        int internalTransformLength = plan.InternalTransformLength;
        long estimatedWorkUnits = checked(plan.WorkUnits + checked(6L * (long)length));
        long estimatedAdditionalMemoryBytes = checked(plan.MemoryBytes - checked(8L * (long)length));

        // Step 4: work and memory preflight, before any linear input scan.
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024L * 1024L;
        if (estimatedWorkUnits > context.Budget.MaxIterations || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FourierRealReconstructionResult>.Failure(
                FourierErrorCodes.ResourceBudgetExceeded,
                $"A length-{length} real reconstruction requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        // Step 5: checkpointed finite-input validation, fused with the maximum input complex modulus scan that
        // the output threshold needs. The modulus uses the accepted complex-modulus convention, not the
        // maximum of the individual components.
        double maximumModulus = 0d;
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
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.NonFiniteInput,
                    $"A Fourier transform requires finite input components; element {index} is not finite.");
            }

            maximumModulus = double.Max(maximumModulus, FourierConjugateSymmetry.ComplexNorm(element.Real, element.Imaginary));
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

        // Step 7: conjugate-symmetry validation, one comparison per ordinary pair plus one per self-paired bin,
        // in ascending bin order, so the number of comparisons is floor(N/2) + 1 and no pair is compared twice.
        double absoluteTolerance = context.AbsoluteTolerance;
        double relativeTolerance = context.RelativeTolerance;
        double maximumSymmetryResidual = 0d;
        for (int bin = 0; bin <= length / 2; bin++)
        {
            failure = CheckExecution(context, stopwatch, "symmetry validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            int partner = (length - bin) % length;
            FourierSymmetryOutcome outcome = bin == partner
                ? FourierConjugateSymmetry.AcceptSelfPaired(work[bin].Real, work[bin].Imaginary, absoluteTolerance, relativeTolerance)
                : FourierConjugateSymmetry.AcceptPair(work[bin], work[partner], absoluteTolerance, relativeTolerance);

            if (outcome.NonrepresentableResidual)
            {
                Complex a = work[bin];
                Complex b = work[partner];
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.ConjugateSymmetryViolation,
                    bin == partner
                        ? $"Conjugate symmetry could not be evaluated at bin {bin}: the self-paired residual or its norm was not representable (re = {a.Real}, im = {a.Imaginary}); no residual magnitude is published and no result is published."
                        : $"Conjugate symmetry could not be evaluated at bins {bin} and {partner}: a residual component or its norm was not representable (a = ({a.Real}, {a.Imaginary}), b = ({b.Real}, {b.Imaginary})); no residual magnitude is published and no result is published.");
            }

            if (outcome.NonrepresentableTolerance)
            {
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.ConjugateSymmetryViolation,
                    $"The conjugate-symmetry tolerance for {SymmetryBinLabel(bin, partner)} overflowed and is not representable (absTol = {absoluteTolerance}, relTol = {relativeTolerance}, sigma = {outcome.Scale}); the tolerance used is reported as its operands, never as an infinite bound, and no result is published.");
            }

            if (!outcome.Accepted)
            {
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.ConjugateSymmetryViolation,
                    $"Conjugate symmetry is violated at {SymmetryBinLabel(bin, partner)}: residual {outcome.ResidualNorm} exceeds the tolerance {outcome.Tolerance} (absTol = {absoluteTolerance}, relTol = {relativeTolerance}, sigma = {outcome.Scale}); the largest residual observed up to here was {maximumSymmetryResidual}; the input is never repaired and no result is published.");
            }

            maximumSymmetryResidual = double.Max(maximumSymmetryResidual, outcome.ResidualNorm);
        }

        // Step 8: output imaginary-residual threshold, validated before backend dispatch once the input and
        // symmetry validation have succeeded. The threshold is in normalized inverse-output units.
        double scaleFactor = FourierNormalizationScale.ScaleFactor(normalization, FourierDirection.Inverse, length);
        if (!double.IsFinite(scaleFactor) || scaleFactor <= 0d)
        {
            return NumericResult<FourierRealReconstructionResult>.Failure(
                FourierErrorCodes.ScaleNotRepresentable,
                $"The normalization scale factor for length {length} is not representable.");
        }

        int stages = StageCount(length, internalTransformLength);
        double outputThreshold = OutputImaginaryThreshold(stages, scaleFactor, length, maximumModulus);
        if (!double.IsFinite(outputThreshold))
        {
            return NumericResult<FourierRealReconstructionResult>.Failure(
                FourierErrorCodes.RealPartNotRepresentable,
                $"The output imaginary-residual threshold for length {length} is not representable (C1 = {SingleTransformConstant}, u = {UnitRoundoff}, L = {stages}, |alpha_i| = {scaleFactor}, N = {length}, M = {maximumModulus}); no threshold is published, nothing is accepted and no result is published.");
        }

        // Step 9: dispatch checkpoint.
        failure = CheckExecution(context, stopwatch, "fourier backend dispatch");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 10: single inverse backend call. No checkpoint exists inside it; the vendor transform is
        // uninterruptible. No intermediate published complex inverse result is materialized.
        _backendAdapter.RunInverse(work);

        // Step 11: backend completion checkpoint.
        failure = CheckExecution(context, stopwatch, "fourier backend completion");
        if (failure is not null)
        {
            return Fail(failure);
        }

        // Step 12: one fused output pass that validates the finite backend output, applies the reported scale
        // factor, accepts the normalized imaginary residual against the threshold and extracts the real value.
        ImmutableArray<double>.Builder value = ImmutableArray.CreateBuilder<double>(length);
        double maximumOutputImaginaryResidual = 0d;
        int underflowCount = 0;
        for (int index = 0; index < length; index++)
        {
            failure = CheckExecution(context, stopwatch, "output normalization");
            if (failure is not null)
            {
                return Fail(failure);
            }

            Complex element = work[index];
            if (!double.IsFinite(element.Real) || !double.IsFinite(element.Imaginary))
            {
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.NonFiniteOutput,
                    $"The backend produced a non-finite coefficient at element {index}; no partial result is published.");
            }

            double realValue = element.Real * scaleFactor;
            double imaginaryMagnitude = double.Abs(element.Imaginary * scaleFactor);

            // A non-finite or NaN magnitude fails rather than silently comparing false.
            if (!(imaginaryMagnitude <= outputThreshold))
            {
                return NumericResult<FourierRealReconstructionResult>.Failure(
                    FourierErrorCodes.RealPartNotRepresentable,
                    $"The normalized imaginary residual {imaginaryMagnitude} at element {index} exceeds the output acceptance threshold {outputThreshold} (C1 = {SingleTransformConstant}, u = {UnitRoundoff}, L = {stages}, |alpha_i| = {scaleFactor}, N = {length}, M = {maximumModulus}); the imaginary content is never discarded and no partial result is published.");
            }

            if (element.Real != 0d && realValue == 0d)
            {
                underflowCount++;
            }

            maximumOutputImaginaryResidual = double.Max(maximumOutputImaginaryResidual, imaginaryMagnitude);
            value.Add(realValue);
        }

        // Step 13: complete immutable result construction, before the final publication checkpoint.
        FourierRealReconstructionResult result = new(
            length,
            FourierDirection.Inverse,
            normalization,
            scaleFactor,
            value.MoveToImmutable(),
            maximumSymmetryResidual,
            maximumOutputImaginaryResidual,
            new FourierBackendProvenance(backendPath, internalTransformLength),
            FourierAlgorithmDescriptors.RealReconstruct);

        // Step 14: complete NumericResult success construction.
        NumericResult<FourierRealReconstructionResult> published = NumericResult<FourierRealReconstructionResult>.Success(
            result,
            underflowCount == 0
                ? null
                : [new NumericWarning(
                    FourierWarningCodes.NormalizationUnderflow,
                    $"The normalization scaling pass flushed {underflowCount} nonzero coefficient(s) to zero.")]);

        // Step 15: final publication checkpoint.
        failure = CheckExecution(context, stopwatch, "result publication");
        return failure is null ? published : Fail(failure);
    }

    // The accepted stage-count model: CeilingLog2(m + 1) on the radix-2 path and one stage more on the
    // Bluestein path, where m is the internal transform length.
    private static int StageCount(int length, int internalTransformLength)
    {
        int levels = CeilingLog2((long)internalTransformLength + 1L);
        return internalTransformLength == length ? levels : levels + 1;
    }

    private static int CeilingLog2(long value)
    {
        if (value <= 1L)
        {
            return 0;
        }

        long remaining = value - 1L;
        int log = 0;
        while (remaining != 0L)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }

    // The mandated overflow-safe evaluation order of T6.3.0-NUMERICAL-REFINEMENT.md section 3.2:
    // k = (C1 * u) * L, g = |alpha_i| * N, threshold = (k * g) * M. Forming M * N first would overflow at
    // the largest admissible length against a mandated-order value that is finite.
    internal static double OutputImaginaryThreshold(int stages, double scaleFactor, int length, double maximumModulus)
    {
        double leading = (SingleTransformConstant * UnitRoundoff) * (double)stages;
        double growth = double.Abs(scaleFactor) * (double)length;
        return (leading * growth) * maximumModulus;
    }

    // Diagnostic bin label, evaluated only on a failing bin so the successful symmetry path performs no
    // per-pair managed allocation. The wording is the previously published one.
    private static string SymmetryBinLabel(int bin, int partner)
    {
        return bin == partner ? $"bin {bin}" : $"bins {bin} and {partner}";
    }

    private static NumericResult<FourierRealReconstructionResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<FourierRealReconstructionResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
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
}
