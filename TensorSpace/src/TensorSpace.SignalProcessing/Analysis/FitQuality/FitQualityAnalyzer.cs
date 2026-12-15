using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

public sealed class FitQualityAnalyzer
{
    // T2.6-NUMERICAL-SPEC.md section 4.2, goodness-of-fit estimate version 1.
    // 4 032 bytes is the accepted T5.3 exact scratch shape: the eight
    // simultaneously live, pairwise non-overlapping buffers of FitQualityArithmeticWorkspace
    // below (one 34-limb ExactBinary64Accumulator = 272 bytes, six 67-limb
    // ulong arrays = 3 216 bytes and one 68-limb conversion workspace = 544 bytes).
    private const long ExactScratchBytes = 4_032;

    private const long FixedAllowanceBytes = 4_096;

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.analysis.fit-quality",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "Uniform sampling with an explicit positive sample interval and unit",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public FitQualityAnalyzer()
    {
    }

    internal FitQualityAnalyzer(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor AlgorithmDescriptor => Descriptor;

    public NumericResult<FitQualityResult> Analyze(
        SampledSeries observations,
        HarmonicFitResult fit,
        FitQualityOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial preflight");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        bool needsTotalSumOfSquares = IsSelected(options.Selection, FitQualitySelection.TotalSumOfSquares);
        bool needsCoefficientOfDetermination = IsSelected(options.Selection, FitQualitySelection.CoefficientOfDetermination);
        bool sourceDependent = needsTotalSumOfSquares || needsCoefficientOfDetermination;
        bool predicateTier = options.VerificationMode == SourceVerificationMode.ConsistencyPredicate;
        int observationCount = observations.Count;

        SampledSeries residualSeries = fit.ResidualSeries;
        SampledSeries reconstructedSeries = fit.ReconstructedSeries;
        HarmonicFitDiagnostics fitDiagnostics = fit.Diagnostics;

        // F85: the O(1) metadata extractions are performed first so the actual
        // character counts of every length-dependent comparison below can be
        // inventoried with saturating long arithmetic BEFORE any string scan is
        // performed. No character comparison happens before resource admission.
        bool residualIntervalAvailable = residualSeries.Axis.TryGetUniformSampleInterval(
            out double sampleInterval,
            out string? sampleIntervalUnit);
        bool reconstructedIntervalAvailable = reconstructedSeries.Axis.TryGetUniformSampleInterval(
            out double reconstructedInterval,
            out string? reconstructedIntervalUnit);
        bool observationIntervalAvailable = observations.Axis.TryGetUniformSampleInterval(
            out double observationInterval,
            out string? observationIntervalUnit);

        // Preflight occurs before finite-input validation and processing (accepted
        // T5.3 ordering): no unbounded work precedes the resource reservation. The
        // admission is outcome-independent: every metadata comparison below is
        // charged whether or not verification later succeeds.
        long unitCharactersCompared = MetadataCharacterCount(
            sampleIntervalUnit,
            reconstructedIntervalUnit,
            observationIntervalUnit,
            fitDiagnostics.SampleIntervalUnit,
            residualSeries.ValueUnit,
            reconstructedSeries.ValueUnit,
            observations.ValueUnit);
        int selectedConversions = (needsTotalSumOfSquares ? 1 : 0) + (needsCoefficientOfDetermination ? 1 : 0);
        long estimatedWorkUnits = EstimateWorkUnits(observationCount, unitCharactersCompared, predicateTier, selectedConversions);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(observations.ValueUnit.Length);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1_048_576;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<FitQualityResult>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Goodness-of-fit analysis requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget (estimate v1).");
        }

        NumericResult<bool>? preflightCheck = CheckExecution(context, stopwatch, "resource preflight completion");
        if (preflightCheck is not null)
        {
            return Fail(preflightCheck);
        }

        if (!residualIntervalAvailable
            || sampleIntervalUnit is null
            || !double.IsFinite(sampleInterval)
            || sampleInterval <= 0
            || !reconstructedIntervalAvailable
            || reconstructedIntervalUnit is null
            || !double.IsFinite(reconstructedInterval)
            || reconstructedInterval != sampleInterval
            || !string.Equals(reconstructedIntervalUnit, sampleIntervalUnit, StringComparison.Ordinal)
            || residualSeries.Count <= 0
            || residualSeries.Count != reconstructedSeries.Count
            || residualSeries.Count != fitDiagnostics.SampleCount
            || !double.IsFinite(fitDiagnostics.SampleInterval)
            || fitDiagnostics.SampleInterval <= 0
            || string.IsNullOrWhiteSpace(fitDiagnostics.SampleIntervalUnit)
            || sampleInterval != fitDiagnostics.SampleInterval
            || !string.Equals(sampleIntervalUnit, fitDiagnostics.SampleIntervalUnit, StringComparison.Ordinal)
            || residualSeries.Axis.Kind != reconstructedSeries.Axis.Kind
            || !string.Equals(residualSeries.ValueUnit, reconstructedSeries.ValueUnit, StringComparison.Ordinal))
        {
            return NumericResult<FitQualityResult>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "The harmonic fit residual and reconstructed series are inconsistent with their sampling metadata.");
        }

        if (observationCount < 2)
        {
            return NumericResult<FitQualityResult>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                "Goodness-of-fit analysis requires at least two source observations.");
        }

        if (!observationIntervalAvailable
            || observationIntervalUnit is null
            || observationCount != residualSeries.Count
            || observations.Axis.Kind != residualSeries.Axis.Kind
            || observationInterval != sampleInterval
            || !string.Equals(observationIntervalUnit, sampleIntervalUnit, StringComparison.Ordinal)
            || !string.Equals(observations.ValueUnit, residualSeries.ValueUnit, StringComparison.Ordinal))
        {
            return NumericResult<FitQualityResult>.Failure(
                AnalysisErrorCodes.SourceSeriesMismatch,
                "The supplied source series does not match the sampling metadata of the series the fit consumed.");
        }

        for (int index = 0; index < observationCount; index++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "finite-input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            if (!double.IsFinite(observations[index]))
            {
                return NumericResult<FitQualityResult>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Goodness-of-fit analysis requires finite source observations; sample {index} is not finite.");
            }
        }

        NumericResult<bool>? validationCompletion = CheckExecution(context, stopwatch, "finite-input validation completion");
        if (validationCompletion is not null)
        {
            return Fail(validationCompletion);
        }

        NumericResult<SourceVerificationVerdict> verification = VerifySource(
            observations,
            fit,
            reconstructedSeries,
            residualSeries,
            options,
            context,
            stopwatch,
            sourceDependent);
        if (!verification.IsSuccess)
        {
            return NumericResult<FitQualityResult>.Failure(verification.ErrorCode, verification.ErrorMessage, verification.Warnings);
        }

        SourceVerificationVerdict verdict = verification.Value;

        NumericResult<bool>? allocationCheck = CheckExecution(context, stopwatch, "arithmetic workspace allocation");
        if (allocationCheck is not null)
        {
            return Fail(allocationCheck);
        }

        FitQualityArithmeticWorkspace workspace = new();
        workspace.Reset();

        AnalysisMetric totalSumOfSquares = default;
        AnalysisMetric coefficientOfDetermination = default;
        bool exactRSquaredNumeratorNegative = false;
        bool rSquaredNonzeroUnderflow = false;
        bool totalSumOfSquaresNonzeroUnderflow = false;

        if (sourceDependent)
        {
            for (int index = 0; index < observationCount; index++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact source-moment pass");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                double observation = observations[index];
                if (!workspace.SourceSum.TryAdd(observation)
                    || !FixedBinary64Math.TryAddSquare(workspace.SourceSquares, observation))
                {
                    return NumericalFailure("The exact source moment exceeded its proven fixed-width capacity.");
                }
            }

            NumericResult<bool>? momentCompletion = CheckExecution(context, stopwatch, "exact source-moment pass completion");
            if (momentCompletion is not null)
            {
                return Fail(momentCompletion);
            }

            if (needsCoefficientOfDetermination)
            {
                for (int index = 0; index < observationCount; index++)
                {
                    NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact residual-square pass");
                    if (failure is not null)
                    {
                        return Fail(failure);
                    }

                    double residual = residualSeries[index];
                    if (!double.IsFinite(residual) || !FixedBinary64Math.TryAddSquare(workspace.ResidualSquares, residual))
                    {
                        return NumericalFailure("The exact squared norm of the stored fit residuals exceeded its proven fixed-width capacity.");
                    }
                }

                NumericResult<bool>? residualCompletion = CheckExecution(context, stopwatch, "exact residual-square pass completion");
                if (residualCompletion is not null)
                {
                    return Fail(residualCompletion);
                }

                NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "R-squared rational conversion");
                if (conversionCheck is not null)
                {
                    return Fail(conversionCheck);
                }

                // The accepted T5.3 signed-rational path is reused verbatim: R-squared
                // is one exact rational (C - N*B)/C converted once, never a quotient of
                // separately rounded public SSE and SST values. On return, CentralMoment
                // holds the exact central numerator C.
                if (!TrendR2Calculator.TryEvaluate(
                        observationCount,
                        workspace.SourceSum.Magnitude,
                        workspace.SourceSum.Sign,
                        workspace.SourceSquares,
                        workspace.ResidualSquares,
                        workspace.CentralProduct,
                        workspace.CentralMoment,
                        workspace.ScaledResidualSquares,
                        workspace.NumeratorMagnitude,
                        workspace.RationalConversionWorkspace,
                        out coefficientOfDetermination,
                        out int exactNumeratorSign,
                        out rSquaredNonzeroUnderflow))
                {
                    return NumericalFailure("The exact R-squared rational or its single correctly rounded conversion failed.");
                }

                NumericResult<bool>? conversionCompletion = CheckExecution(context, stopwatch, "R-squared conversion completion");
                if (conversionCompletion is not null)
                {
                    return Fail(conversionCompletion);
                }

                exactRSquaredNumeratorNegative = exactNumeratorSign < 0;
            }
            else if (needsTotalSumOfSquares)
            {
                // SST alone still needs the accepted central-moment numerator
                // C = N*Q - S^2; no R-squared conversion is performed for an
                // unrequested metric, so an overflowing unrequested R-squared cannot
                // fail a representable requested SST.
                if (!FixedBinary64Math.TryMultiplyByUInt64(workspace.SourceSquares, (ulong)observationCount, workspace.CentralProduct)
                    || !FixedBinary64Math.TryMultiply(workspace.SourceSum.Magnitude, workspace.SourceSum.Magnitude, workspace.CentralMoment)
                    || !FixedBinary64Math.TrySubtract(workspace.CentralProduct, workspace.CentralMoment, workspace.CentralMoment))
                {
                    return NumericalFailure("The exact source central-moment numerator violated its nonnegative fixed-width invariant.");
                }
            }

            if (needsTotalSumOfSquares)
            {
                NumericResult<bool>? sstConversionCheck = CheckExecution(context, stopwatch, "total-sum-of-squares conversion");
                if (sstConversionCheck is not null)
                {
                    return Fail(sstConversionCheck);
                }

                if (FixedBinary64Math.IsZero(workspace.CentralMoment))
                {
                    // Constant observations: SST is mathematically exactly zero.
                    totalSumOfSquares = AnalysisMetric.Available(0);
                }
                else if (!FixedBinary64Math.TryRoundRationalToDouble(
                        workspace.CentralMoment,
                        (ulong)observationCount,
                        1_074,
                        workspace.RationalConversionWorkspace,
                        out double sstValue))
                {
                    return NumericalFailure("Total sum of squares overflowed finite binary64 representation.");
                }
                else
                {
                    totalSumOfSquares = AnalysisMetric.Available(sstValue);
                    totalSumOfSquaresNonzeroUnderflow = sstValue == 0;
                }
            }
        }

        NumericResult<bool>? constructionCheck = CheckExecution(context, stopwatch, "result construction");
        if (constructionCheck is not null)
        {
            return Fail(constructionCheck);
        }

        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        if (predicateTier && sourceDependent)
        {
            warnings.Add(new NumericWarning(
                AnalysisWarningCodes.SourceIdentityUnverified,
                "Source-dependent goodness-of-fit metrics were published under the residual-consistency tier, so the source series identity is unestablished."));
        }

        if (exactRSquaredNumeratorNegative)
        {
            warnings.Add(new NumericWarning(
                AnalysisWarningCodes.RSquaredBelowZero,
                "The exact R-squared numerator is negative; the value is retained without clamping."));
        }

        if (rSquaredNonzeroUnderflow
            || totalSumOfSquaresNonzeroUnderflow)
        {
            warnings.Add(new NumericWarning(
                AnalysisWarningCodes.NonzeroUnderflow,
                "A selected nonzero goodness-of-fit value rounded to signed zero."));
        }

        FitQualityResult result = new(
            observationCount,
            observations.Axis.Kind,
            observations.ValueUnit,
            $"{observations.ValueUnit}^2",
            options,
            Descriptor,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes,
            verdict,
            totalSumOfSquares,
            coefficientOfDetermination,
            fitDiagnostics);

        // F84: the complete successful result, including its immutable warning
        // storage, is constructed before the final publication checkpoint. If that
        // checkpoint reports cancellation or an expired deadline the completed result
        // is discarded and only the execution-control failure is returned.
        NumericResult<FitQualityResult> success = NumericResult<FitQualityResult>.Success(
            result,
            warnings.ToImmutable());

        NumericResult<bool>? publicationCheck = CheckExecution(context, stopwatch, "final publication");
        return publicationCheck is null ? success : Fail(publicationCheck);
    }

    internal static long EstimateWorkUnits(
        int observationCount,
        long unitCharactersCompared,
        bool includePredicate,
        int selectedConversions)
    {
        if (observationCount <= 0 || unitCharactersCompared < 0 || selectedConversions < 0)
        {
            return long.MaxValue;
        }

        // W_gof(N, U, V, K) = (2 + U) + N + 2N*V + N + N + 3 + K + 4 = N*(3 + 2V) + K + U + 9
        // U is the total number of UTF-16 code units inventoried for every metadata
        // unit comparison (see MetadataCharacterCount), never an int sum of two
        // lengths (F85).
        long count = observationCount;
        long work = SaturatingAdd(
            SaturatingMultiply(count, 3 + (includePredicate ? 2 : 0)),
            SaturatingAdd(selectedConversions, unitCharactersCompared));
        return SaturatingAdd(work, 9);
    }

    internal static long EstimateAdditionalMemoryBytes(int valueUnitLength)
    {
        if (valueUnitLength < 0)
        {
            return long.MaxValue;
        }

        // M_gof = 4 032 exact scratch + 4 096 fixed metadata/warning/object allowance
        // + the published "{valueUnit}^2" label allowance. No N-sized allocation is
        // introduced. The retained tier-1 source reference stores only a pointer; its
        // at-least-8N-byte lifetime obligation is reported separately from this
        // operation allocation.
        long labelBytes = SaturatingAdd(32, SaturatingMultiply(2, SaturatingAdd(SaturatingMultiply(2, valueUnitLength), 1)));
        return SaturatingAdd(SaturatingAdd(ExactScratchBytes, FixedAllowanceBytes), labelBytes);
    }

    // F85/F89: the complete inventory of length-dependent metadata work, summed with
    // saturating long arithmetic before any character comparison is performed. Each
    // ordinal string comparison below is charged at the sum of both operand lengths,
    // a conservative upper bound on the code units an ordinal comparison can visit;
    // the diagnostic interval-unit whitespace validation is charged at its own length:
    //   diagnostic interval unit          whitespace validation
    //   residual interval unit            vs diagnostic interval unit
    //   reconstructed interval unit       vs residual interval unit
    //   observation interval unit         vs residual interval unit
    //   residual value unit               vs reconstructed value unit
    //   observation value unit            vs residual value unit
    private static long MetadataCharacterCount(
        string? residualIntervalUnit,
        string? reconstructedIntervalUnit,
        string? observationIntervalUnit,
        string? diagnosticsIntervalUnit,
        string residualValueUnit,
        string reconstructedValueUnit,
        string observationValueUnit)
    {
        long residualInterval = NonnegativeLength(residualIntervalUnit);
        long reconstructedInterval = NonnegativeLength(reconstructedIntervalUnit);
        long observationInterval = NonnegativeLength(observationIntervalUnit);
        long diagnosticsInterval = NonnegativeLength(diagnosticsIntervalUnit);
        long residualValue = residualValueUnit.Length;
        long reconstructedValue = reconstructedValueUnit.Length;
        long observationValue = observationValueUnit.Length;
        return SaturatingAdd(
            SaturatingAdd(
                diagnosticsInterval,
                SaturatingAdd(
                    SaturatingAdd(residualInterval, diagnosticsInterval),
                    SaturatingAdd(reconstructedInterval, residualInterval))),
            SaturatingAdd(
                SaturatingAdd(
                    SaturatingAdd(observationInterval, residualInterval),
                    SaturatingAdd(residualValue, reconstructedValue)),
                SaturatingAdd(observationValue, residualValue)));
    }

    private NumericResult<SourceVerificationVerdict> VerifySource(
        SampledSeries observations,
        HarmonicFitResult fit,
        SampledSeries reconstructedSeries,
        SampledSeries residualSeries,
        FitQualityOptions options,
        NumericContext context,
        Stopwatch stopwatch,
        bool sourceDependent)
    {
        if (options.VerificationMode == SourceVerificationMode.ReferenceIdentity)
        {
            SampledSeries? retained = fit.SourceSeries;
            if (retained is null || retained != observations)
            {
                return NumericResult<SourceVerificationVerdict>.Failure(
                    AnalysisErrorCodes.SourceSeriesMismatch,
                    retained is null
                        ? "Reference-identity source verification failed because the fit did not retain its consumed source series (HarmonicFitOptions.RetainSourceSeries was not selected)."
                        : "Reference-identity source verification failed: the supplied series is not the immutable source instance the fit consumed.");
            }

            return NumericResult<SourceVerificationVerdict>.Success(SourceVerificationVerdict.VerifiedByReferenceIdentity);
        }

        for (int index = 0; index < observations.Count; index++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "source consistency predicate");
            if (failure is not null)
            {
                return NumericResult<SourceVerificationVerdict>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
            }

            double candidate = observations[index] - reconstructedSeries[index];
            if (BitConverter.DoubleToInt64Bits(candidate) != BitConverter.DoubleToInt64Bits(residualSeries[index]))
            {
                return sourceDependent
                    ? NumericResult<SourceVerificationVerdict>.Failure(
                        AnalysisErrorCodes.SourceSeriesMismatch,
                        $"Residual-consistency verification failed at sample {index}: the supplied series is not consistent with the fit's stored residuals.")
                    : NumericResult<SourceVerificationVerdict>.Success(SourceVerificationVerdict.Rejected);
            }
        }

        NumericResult<bool>? completion = CheckExecution(context, stopwatch, "source consistency predicate completion");
        return completion is not null
            ? NumericResult<SourceVerificationVerdict>.Failure(completion.ErrorCode, completion.ErrorMessage, completion.Warnings)
            : NumericResult<SourceVerificationVerdict>.Success(SourceVerificationVerdict.ConsistentNotVerified);
    }

    // The accepted T5.3 exact scratch shape: eight simultaneously live, pairwise
    // non-overlapping buffers, asserted by TrendR2Calculator.TryEvaluate.
    private sealed class FitQualityArithmeticWorkspace
    {
        internal ExactBinary64Accumulator SourceSum { get; } = new();

        internal ulong[] SourceSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] ResidualSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] CentralProduct { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] CentralMoment { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] ScaledResidualSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] NumeratorMagnitude { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] RationalConversionWorkspace { get; } = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];

        internal void Reset()
        {
            SourceSum.Reset();
            Array.Clear(SourceSquares);
            Array.Clear(ResidualSquares);
            Array.Clear(CentralProduct);
            Array.Clear(CentralMoment);
            Array.Clear(ScaledResidualSquares);
            Array.Clear(NumeratorMagnitude);
            Array.Clear(RationalConversionWorkspace);
        }
    }

    private NumericResult<FitQualityResult> NumericalFailure(string message)
    {
        return NumericResult<FitQualityResult>.Failure(AnalysisErrorCodes.NumericalFailure, message);
    }

    private NumericResult<FitQualityResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<FitQualityResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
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

    private static long NonnegativeLength(string? value)
    {
        return value is null ? 0L : value.Length;
    }

    private static bool IsSelected(FitQualitySelection selection, FitQualitySelection metric)
    {
        return (selection & metric) != 0;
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
}
