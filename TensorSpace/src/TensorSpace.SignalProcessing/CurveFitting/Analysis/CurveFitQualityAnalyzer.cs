using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-5: the one new public operation of the goodness-of-fit diagnostics surface. It owns the source
// and consumes the fit: it performs no factorization, no solve, no re-normalization and no re-evaluation,
// and it reads only fit.Count, fit.Degree, fit.Source, fit.IndependentUnit, fit.DependentUnit,
// fit.IndependentValues, fit.FittedValues, fit.ResidualValues, fit.ResidualRootMeanSquare and
// fit.Diagnostics. The order below is the eleven-step contract of design §3.6 P-12 restated in
// docs/T7.4-IMPLEMENTATION-PLAN.md §3; the first step that fires is the only failure published.
public sealed class CurveFitQualityAnalyzer
{
    // R-8: the accepted byte/megabyte conversion for the memory-budget comparison.
    private const long BytesPerMegabyte = 1024L * 1024L;

    // R-6: the accepted bounded-interval discipline. Inside an accumulation, comparison or predicate
    // loop the execution check runs once per 4096 elements, so the interval between checks is bounded
    // without inflating the per-element work charged by the §6 inventory.
    private const int CheckpointInterval = 4_096;

    private readonly Action<string>? _checkpointObserver;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public CurveFitQualityAnalyzer()
    {
    }

    internal CurveFitQualityAnalyzer(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<CurveFitQualityResult> Analyze(
        CurveFitResult fit,
        ObservationSet observations,
        CurveFitQualityOptions options,
        NumericContext context)
    {
        // P-12 step 1: eager argument and option validation, before any checkpoint. The options record
        // validates eagerly (P-1a); the same two rules are re-checked here only as a defensive guard
        // against a hand-built instance, never as the closure of a bypass (F165).
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        CurveFitQualitySelection selection = options.MetricSelection;
        CurveSourceVerificationMode mode = options.SourceVerification;
        if ((selection & ~CurveFitQualitySelection.All) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options,
                "Unknown curve goodness-of-fit selection bits are not supported.");
        }

        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options,
                "Unsupported curve source-verification mode.");
        }

        bool sumOfResidualSquares = (selection & CurveFitQualitySelection.SumOfResidualSquares) != 0;
        bool totalSumOfSquares = (selection & CurveFitQualitySelection.TotalSumOfSquares) != 0;
        bool coefficientOfDetermination = (selection & CurveFitQualitySelection.CoefficientOfDetermination) != 0;
        bool meanAbsoluteError = (selection & CurveFitQualitySelection.MeanAbsoluteError) != 0;
        bool anySelected = selection != CurveFitQualitySelection.None;

        // N-17: fit.Count is the single denominator authority, read before any observation is.
        int observationCount = fit.Count;
        bool sourceDependent = totalSumOfSquares || coefficientOfDetermination;
        bool residualSquarePath = sumOfResidualSquares || coefficientOfDetermination;
        bool sourceMomentPath = totalSumOfSquares || coefficientOfDetermination;

        // P-12 step 2: the source-dependency conflict probe. Nothing is scanned, no preflight runs,
        // no resource is admitted and nothing is published (S-4a).
        if (sourceDependent && mode == CurveSourceVerificationMode.NotRequested)
        {
            return Failure(
                CurveModelErrorCodes.SourceVerificationRequired,
                "MetricSelection requests a source-dependent metric while SourceVerification is NotRequested, "
                + "so the request cannot be satisfied.");
        }

        Stopwatch stopwatch = Stopwatch.StartNew();

        // P-12 step 3: execution preflight.
        NumericResult<bool>? preflight = CheckExecution(context, stopwatch, "analysis preflight");
        if (preflight is not null)
        {
            return Fail(preflight);
        }

        // P-12 step 4: resource admission against AnalysisEstimateVersion = 5. The metadata lengths are
        // inventoried with saturating arithmetic BEFORE any character comparison is performed, and the
        // tier is decided from the mode and the retained reference so the two tiers can be charged
        // separately (R-3a). An explicit ConsistencyPredicate request always pays the predicate tier,
        // even when the retained source is the supplied object (condition B).
        ObservationSet? retained = fit.Source;
        bool identitySubsumes = mode != CurveSourceVerificationMode.ConsistencyPredicate
            && retained is not null
            && ReferenceEquals(retained, observations);
        bool predicateTier = sourceDependent && !identitySubsumes;
        long unitCharactersCompared = SaturatingAdd(
            SaturatingAdd(observations.IndependentUnit.Length, observations.DependentUnit.Length),
            SaturatingAdd(fit.IndependentUnit.Length, fit.DependentUnit.Length));
        long estimatedWork = CurveResourceEstimator.AnalysisWorkUnits(
            observationCount,
            unitCharactersCompared,
            selection,
            predicateTier);
        long estimatedMemory = CurveResourceEstimator.AnalysisMemoryBytes(selection);

        NumericResult<bool>? admission = CheckExecution(context, stopwatch, "resource admission");
        if (admission is not null)
        {
            return Fail(admission);
        }

        if (estimatedWork > context.Budget.MaxIterations)
        {
            return Failure(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated analysis work v{CurveResourceEstimator.AnalysisEstimateVersion} "
                + $"{estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long memoryBudgetBytes = SaturatingMultiply(context.Budget.MaxMemoryMegabytes, BytesPerMegabyte);
        if (estimatedMemory > memoryBudgetBytes)
        {
            return Failure(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated analysis memory v{CurveResourceEstimator.AnalysisEstimateVersion} "
                + $"{estimatedMemory} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        // P-12 steps 5, 6 and 7 share the single `compatibility validation` checkpoint site.
        NumericResult<bool>? compatibility = CheckExecution(context, stopwatch, "compatibility validation");
        if (compatibility is not null)
        {
            return Fail(compatibility);
        }

        // P-12 step 5: fit invariants, in this order. Both are defensive: the accepted CurveFitResult
        // constructor is internal and enforces one-to-one alignment and Count >= max(2, degree + 1).
        if (fit.ResidualValues.Length != observationCount || fit.FittedValues.Length != observationCount)
        {
            return Failure(
                CurveModelErrorCodes.ResidualSequenceMisaligned,
                "The stored residual or fitted sequence of the fit does not align one-to-one with its count.");
        }

        if (sourceDependent && observationCount < 2)
        {
            return Failure(
                CurveFitErrorCodes.InsufficientSamples,
                "A source-dependent goodness-of-fit metric requires at least two observations, reusing the "
                + "accepted analysis.insufficient_observations guard.");
        }

        // P-12 step 6: applicable source compatibility, only when a source-dependent metric is selected,
        // in the order count, both units, then the ordered bitwise coordinate comparison. A count
        // disagreement is this step, never the misalignment guard above (F165, F167).
        if (sourceDependent)
        {
            if (observations.Count != observationCount)
            {
                return Failure(
                    CurveModelErrorCodes.SourceSeriesMismatch,
                    $"The supplied observation count {observations.Count} does not match the fit count "
                    + $"{observationCount}; the comparison is made before any observation is read.");
            }

            if (!string.Equals(observations.IndependentUnit, fit.IndependentUnit, StringComparison.Ordinal))
            {
                return Failure(
                    CurveModelErrorCodes.SourceSeriesMismatch,
                    "The supplied independent-unit spelling differs from the unit the fit was trained on.");
            }

            if (!string.Equals(observations.DependentUnit, fit.DependentUnit, StringComparison.Ordinal))
            {
                return Failure(
                    CurveModelErrorCodes.SourceSeriesMismatch,
                    "The supplied dependent-unit spelling differs from the unit the fit was trained on.");
            }

            if (!identitySubsumes)
            {
                // The ordered bitwise coordinate comparison, subsumed only when the mode actually uses
                // identity. The comparison is bitwise, not ==, so an observation coordinate -0.0 against a
                // stored coordinate +0.0 is a mismatch (P-16a).
                ImmutableArray<double> observationCoordinates = observations.IndependentValues;
                ImmutableArray<double> storedCoordinates = fit.IndependentValues;
                for (int index = 0; index < observationCount; index++)
                {
                    if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                    {
                        NumericResult<bool>? interval = CheckExecution(context, stopwatch, "compatibility validation");
                        if (interval is not null)
                        {
                            return Fail(interval);
                        }
                    }

                    if (BitConverter.DoubleToInt64Bits(observationCoordinates[index])
                        != BitConverter.DoubleToInt64Bits(storedCoordinates[index]))
                    {
                        return Failure(
                            CurveModelErrorCodes.SourceSeriesMismatch,
                            $"The observation coordinate at index {index} is not bit-for-bit equal to the stored "
                            + "coordinate the fit was trained on; signed zero is not a don't-care on this surface.");
                    }
                }
            }
        }

        // P-12 step 7: applicable finiteness validation, in the order observations, stored fitted values,
        // stored residual values, each scan running only for the selections that need it (F167).
        if (sourceDependent)
        {
            ImmutableArray<double> observationValues = observations.DependentValues;
            for (int index = 0; index < observationCount; index++)
            {
                if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                {
                    NumericResult<bool>? interval = CheckExecution(context, stopwatch, "compatibility validation");
                    if (interval is not null)
                    {
                        return Fail(interval);
                    }
                }

                if (!double.IsFinite(observationValues[index]))
                {
                    return Failure(
                        CurveFitErrorCodes.NonFiniteInput,
                        $"Goodness-of-fit analysis requires finite observations; observation {index} is not finite.");
                }
            }
        }

        if (residualSquarePath)
        {
            ImmutableArray<double> fittedValues = fit.FittedValues;
            for (int index = 0; index < observationCount; index++)
            {
                if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                {
                    NumericResult<bool>? interval = CheckExecution(context, stopwatch, "compatibility validation");
                    if (interval is not null)
                    {
                        return Fail(interval);
                    }
                }

                if (!double.IsFinite(fittedValues[index]))
                {
                    return Failure(
                        CurveFitErrorCodes.NonFiniteInput,
                        $"Goodness-of-fit analysis requires finite stored fitted values; index {index} is not finite.");
                }
            }
        }

        if (sumOfResidualSquares || coefficientOfDetermination || meanAbsoluteError)
        {
            ImmutableArray<double> residualValues = fit.ResidualValues;
            for (int index = 0; index < observationCount; index++)
            {
                if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                {
                    NumericResult<bool>? interval = CheckExecution(context, stopwatch, "compatibility validation");
                    if (interval is not null)
                    {
                        return Fail(interval);
                    }
                }

                if (!double.IsFinite(residualValues[index]))
                {
                    return Failure(
                        CurveFitErrorCodes.NonFiniteInput,
                        $"Goodness-of-fit analysis requires finite stored residuals; residual {index} is not finite.");
                }
            }
        }

        // P-12 step 8: source verification, which runs only when a source-dependent metric is selected (S-5).
        CurveSourceVerificationVerdict verdict = CurveSourceVerificationVerdict.NotRequested;
        if (sourceDependent)
        {
            NumericResult<bool>? verificationSite = CheckExecution(context, stopwatch, "verification predicate");
            if (verificationSite is not null)
            {
                return Fail(verificationSite);
            }

            if (identitySubsumes)
            {
                verdict = CurveSourceVerificationVerdict.VerifiedByRetention;
            }
            else
            {
                // S-4b: only ReferenceIdentity demands identity, so only it rejects a missing retained
                // reference; Automatic is the mode that may fall back to the predicate, and it does so
                // precisely when nothing was retained at all. A retained reference that is not the supplied
                // object rejects under both identity modes rather than being weakened (F160). The predicate
                // is not attempted in either case.
                if (mode == CurveSourceVerificationMode.ReferenceIdentity && retained is null)
                {
                    return Failure(
                        CurveModelErrorCodes.SourceSeriesMismatch,
                        "Reference-identity source verification failed because the fit did not retain its consumed "
                        + "ObservationSet; the predicate is not attempted.");
                }

                if (mode != CurveSourceVerificationMode.ConsistencyPredicate
                    && retained is not null
                    && !ReferenceEquals(retained, observations))
                {
                    return Failure(
                        CurveModelErrorCodes.SourceSeriesMismatch,
                        "The supplied ObservationSet is not the immutable instance the fit retained, so the requested "
                        + "source identity does not exist; the verification is not weakened.");
                }

                // The accepted residual-consistency predicate, bitwise (S-2). It is a strong necessary
                // condition and is never described as identity.
                ImmutableArray<double> observationValues = observations.DependentValues;
                ImmutableArray<double> fittedValues = fit.FittedValues;
                ImmutableArray<double> residualValues = fit.ResidualValues;
                for (int index = 0; index < observationCount; index++)
                {
                    if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                    {
                        NumericResult<bool>? interval = CheckExecution(context, stopwatch, "verification predicate");
                        if (interval is not null)
                        {
                            return Fail(interval);
                        }
                    }

                    double recomputed = observationValues[index] - fittedValues[index];
                    if (BitConverter.DoubleToInt64Bits(recomputed)
                        != BitConverter.DoubleToInt64Bits(residualValues[index]))
                    {
                        return Failure(
                            CurveModelErrorCodes.SourceSeriesMismatch,
                            $"Residual-consistency verification failed at index {index}: the supplied observations "
                            + "are not consistent with the fit's stored residuals.");
                    }
                }

                verdict = CurveSourceVerificationVerdict.ConsistentNotVerified;
            }
        }

        // The warnings established before any metric is processed (P-17, canonical order of P-17c).
        bool sourceIdentityUnverified = verdict == CurveSourceVerificationVerdict.ConsistentNotVerified;

        // P-12 step 9: selected-metric accumulation and conversion. Verification precedes accumulation,
        // so a rejected source accumulates nothing (F167).
        AnalysisMetric publishedSumOfResidualSquares = default;
        AnalysisMetric publishedTotalSumOfSquares = default;
        AnalysisMetric publishedCoefficientOfDetermination = default;
        AnalysisMetric publishedMeanAbsoluteError = default;
        bool exactRSquaredNumeratorNegative = false;
        bool nonzeroUnderflow = false;

        if (anySelected)
        {
            NumericResult<bool>? accumulationSite = CheckExecution(context, stopwatch, "metric accumulation");
            if (accumulationSite is not null)
            {
                return FailInMetrics(accumulationSite, sourceIdentityUnverified);
            }

            CurveFitQualityArithmeticWorkspace workspace = new();
            workspace.Reset();

            // Accumulation is organised by selected path (§4.4a); the conversions below always run in the
            // declared order SSE, SST, R-squared, MAE, so the first unrepresentable selected metric is the
            // one that aborts publication (N-11, N-12a).
            if (sourceMomentPath)
            {
                ImmutableArray<double> observationValues = observations.DependentValues;
                for (int index = 0; index < observationCount; index++)
                {
                    if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                    {
                        NumericResult<bool>? interval = CheckExecution(context, stopwatch, "metric accumulation");
                        if (interval is not null)
                        {
                            return FailInMetrics(interval, sourceIdentityUnverified);
                        }
                    }

                    double observation = observationValues[index];
                    if (!workspace.SourceSum.TryAdd(observation)
                        || !FixedBinary64Math.TryAddSquare(workspace.SourceSquares, observation))
                    {
                        return NumericalFailure(
                            "moment accumulator capacity",
                            "The exact source moment exceeded its proven fixed-width capacity.",
                            sourceIdentityUnverified,
                            false,
                            false);
                    }
                }
            }

            if (residualSquarePath || meanAbsoluteError)
            {
                ImmutableArray<double> residualValues = fit.ResidualValues;
                for (int index = 0; index < observationCount; index++)
                {
                    if (index != 0 && (index & (CheckpointInterval - 1)) == 0)
                    {
                        NumericResult<bool>? interval = CheckExecution(context, stopwatch, "metric accumulation");
                        if (interval is not null)
                        {
                            return FailInMetrics(interval, sourceIdentityUnverified);
                        }
                    }

                    double residual = residualValues[index];
                    if (residualSquarePath
                        && !FixedBinary64Math.TryAddSquare(workspace.ResidualSquares, residual))
                    {
                        return NumericalFailure(
                            "moment accumulator capacity",
                            "The exact squared norm of the stored residuals exceeded its proven fixed-width "
                            + "capacity.",
                            sourceIdentityUnverified,
                            false,
                            false);
                    }

                    if (meanAbsoluteError
                        && !FixedBinary64Math.TryAddAbsoluteValue(workspace.AbsoluteResiduals, residual))
                    {
                        return NumericalFailure(
                            "sum accumulator capacity",
                            "The exact absolute residual total exceeded its proven fixed-width capacity.",
                            sourceIdentityUnverified,
                            false,
                            false);
                    }
                }
            }

            // SSE: one correctly rounded conversion of B / 2^2148 over the fit's own stored residuals (N-2,
            // never recomputed residuals).
            if (sumOfResidualSquares)
            {
                double sseValue;
                if (!FixedBinary64Math.TryRoundRationalToDouble(
                        workspace.ResidualSquares,
                        1UL,
                        1_074,
                        workspace.RationalConversionWorkspace,
                        out sseValue))
                {
                    return NumericalFailure(
                        "sse not representable",
                        "The exact sum of squared residuals is not representable as a finite binary64 value.",
                        sourceIdentityUnverified,
                        false,
                        false);
                }

                publishedSumOfResidualSquares = AnalysisMetric.Available(sseValue);
                if (sseValue == 0 && !FixedBinary64Math.IsZero(workspace.ResidualSquares))
                {
                    nonzeroUnderflow = true;
                }
            }

            // SST: the accepted central-moment composition C = N*Q - S^2, then C / (N * 2^2148) (N-3). No
            // mean-subtraction form appears (I-6).
            if (totalSumOfSquares)
            {
                if (!FixedBinary64Math.TryMultiplyByUInt64(
                        workspace.SourceSquares,
                        (ulong)observationCount,
                        workspace.CentralProduct)
                    || !FixedBinary64Math.TryMultiply(
                        workspace.SourceSum.Magnitude,
                        workspace.SourceSum.Magnitude,
                        workspace.CentralMoment)
                    || !FixedBinary64Math.TrySubtract(
                        workspace.CentralProduct,
                        workspace.CentralMoment,
                        workspace.CentralMoment))
                {
                    return NumericalFailure(
                        "moment accumulator capacity",
                        "The exact source central-moment numerator violated its nonnegative fixed-width invariant.",
                        sourceIdentityUnverified,
                        false,
                        false);
                }

                if (FixedBinary64Math.IsZero(workspace.CentralMoment))
                {
                    // N-8: C is exactly zero precisely when every observation equals every other, so this is
                    // an exact integer test and SST publishes exactly zero.
                    publishedTotalSumOfSquares = AnalysisMetric.Available(0);
                }
                else
                {
                    double sstValue;
                    if (!FixedBinary64Math.TryRoundRationalToDouble(
                            workspace.CentralMoment,
                            (ulong)observationCount,
                            1_074,
                            workspace.RationalConversionWorkspace,
                            out sstValue))
                    {
                        return NumericalFailure(
                            "sst not representable",
                            "The exact total sum of squares is not representable as a finite binary64 value.",
                            sourceIdentityUnverified,
                            false,
                            false);
                    }

                    publishedTotalSumOfSquares = AnalysisMetric.Available(sstValue);
                    if (sstValue == 0)
                    {
                        nonzeroUnderflow = true;
                    }
                }
            }

            // R-squared: the accepted owner, which forms C itself from the same S/Q/B buffers (F168, I-21). It
            // is never called before the SST conversion above, so when both quantities are unrepresentable the
            // SST reason is the one published (SST-AND-R2-BOTH-UNREPRESENTABLE).
            if (coefficientOfDetermination)
            {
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
                        out publishedCoefficientOfDetermination,
                        out int exactNumeratorSign,
                        out bool rSquaredNonzeroUnderflow))
                {
                    return NumericalFailure(
                        "r-squared rational not representable",
                        "The exact R-squared rational or its single correctly rounded conversion failed.",
                        sourceIdentityUnverified,
                        exactRSquaredNumeratorNegative,
                        nonzeroUnderflow);
                }

                // N-10/N-13a: a negative numerator sign is retained, never clamped, and a negative magnitude
                // that rounds to zero keeps its sign, so the published value can be -0.0.
                exactRSquaredNumeratorNegative = exactNumeratorSign < 0;
                if (rSquaredNonzeroUnderflow)
                {
                    nonzeroUnderflow = true;
                }
            }

            // MAE: A / (N * 2^1074) through the accepted absolute-value accumulator (N-7, I-9).
            if (meanAbsoluteError)
            {
                double maeValue;
                if (!FixedBinary64Math.TryRoundRationalToDouble(
                        workspace.AbsoluteResiduals,
                        (ulong)observationCount,
                        0,
                        workspace.RationalConversionWorkspace,
                        out maeValue))
                {
                    return NumericalFailure(
                        "mae not representable",
                        "The exact mean absolute error is not representable as a finite binary64 value.",
                        sourceIdentityUnverified,
                        exactRSquaredNumeratorNegative,
                        nonzeroUnderflow);
                }

                publishedMeanAbsoluteError = AnalysisMetric.Available(maeValue);
                if (maeValue == 0 && !FixedBinary64Math.IsZero(workspace.AbsoluteResiduals))
                {
                    nonzeroUnderflow = true;
                }
            }
        }

        // P-12 step 10: the complete immutable result and its immutable warning wrapper are constructed
        // before the final checkpoint (accepted T2.6 final-publication discipline). The order below is the
        // canonical order of P-17c on every path, and each warning appears at most once (P-17, P-17b).
        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        if (sourceIdentityUnverified)
        {
            warnings.Add(new NumericWarning(
                CurveModelErrorCodes.SourceIdentityUnverified,
                "Source-dependent goodness-of-fit metrics were published under the residual-consistency tier, "
                + "so the source series identity is unestablished."));
        }

        if (exactRSquaredNumeratorNegative)
        {
            warnings.Add(new NumericWarning(
                CurveModelErrorCodes.RSquaredBelowZero,
                "The exact R-squared numerator is negative; the value is retained without clamping."));
        }

        if (nonzeroUnderflow)
        {
            warnings.Add(new NumericWarning(
                CurveModelErrorCodes.NonzeroUnderflow,
                "A selected nonzero goodness-of-fit value rounded to signed zero."));
        }

        // P-11/I-8: the residual root-mean-square is copied from the fit, never recomputed and never re-derived
        // from the published SSE (N-6).
        CurveFitQualityResult result = new(
            options,
            publishedSumOfResidualSquares,
            publishedTotalSumOfSquares,
            publishedCoefficientOfDetermination,
            publishedMeanAbsoluteError,
            verdict,
            observationCount,
            fit.Degree,
            fit.ResidualRootMeanSquare,
            fit.Diagnostics);

        NumericResult<CurveFitQualityResult> published = NumericResult<CurveFitQualityResult>.Success(
            result,
            warnings.ToImmutable());

        // P-12 step 11: the final publication checkpoint. A cancellation or an expired deadline here discards
        // the completed result and its warning collection and publishes a failure with no metric, so no partial
        // metric set is ever observable (P-18, P-17b).
        NumericResult<bool>? publication = CheckExecution(context, stopwatch, "analysis result publication");
        return publication is null ? published : Fail(publication);
    }

    // The accepted exact scratch shape, extended only by the 34-limb absolute-residual accumulator the MAE
    // path needs. Every buffer is pairwise non-overlapping, as TrendR2Calculator.TryEvaluate asserts, and
    // no per-observation allocation is made (R-2: memory is independent of N).
    private sealed class CurveFitQualityArithmeticWorkspace
    {
        internal ExactBinary64Accumulator SourceSum { get; } = new();

        internal ulong[] SourceSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] ResidualSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] AbsoluteResiduals { get; } = new ulong[FixedBinary64Math.SumLimbCount];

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
            Array.Clear(AbsoluteResiduals);
            Array.Clear(CentralProduct);
            Array.Clear(CentralMoment);
            Array.Clear(ScaledResidualSquares);
            Array.Clear(NumeratorMagnitude);
            Array.Clear(RationalConversionWorkspace);
        }
    }

    private NumericResult<CurveFitQualityResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<CurveFitQualityResult>.Failure(
            failure.ErrorCode,
            failure.ErrorMessage,
            failure.Warnings);
    }

    // A validation-stage failure publishes no warning: no verification and no rounding has run (P-17a).
    private NumericResult<CurveFitQualityResult> Failure(string errorCode, string message)
    {
        return NumericResult<CurveFitQualityResult>.Failure(errorCode, message);
    }

    // P-17a: a failure inside the metric phase publishes the warnings already established before the failing
    // step and no others, in the canonical order of P-17c.
    private NumericResult<CurveFitQualityResult> FailInMetrics(
        NumericResult<bool> failure,
        bool sourceIdentityUnverified)
    {
        return NumericResult<CurveFitQualityResult>.Failure(
            failure.ErrorCode,
            failure.ErrorMessage,
            BuildWarningSet(sourceIdentityUnverified, false, false));
    }

    private NumericResult<CurveFitQualityResult> NumericalFailure(
        string reason,
        string message,
        bool sourceIdentityUnverified,
        bool rSquaredBelowZero,
        bool underflow)
    {
        return NumericResult<CurveFitQualityResult>.Failure(
            CurveFitErrorCodes.NumericalFailure,
            $"Goodness-of-fit analysis failed ({reason}): {message}",
            BuildWarningSet(sourceIdentityUnverified, rSquaredBelowZero, underflow));
    }

    private static ImmutableArray<NumericWarning> BuildWarningSet(
        bool sourceIdentityUnverified,
        bool rSquaredBelowZero,
        bool underflow)
    {
        ImmutableArray<NumericWarning>.Builder builder = ImmutableArray.CreateBuilder<NumericWarning>();
        if (sourceIdentityUnverified)
        {
            builder.Add(new NumericWarning(
                CurveModelErrorCodes.SourceIdentityUnverified,
                "Source-dependent goodness-of-fit metrics were published under the residual-consistency tier, "
                + "so the source series identity is unestablished."));
        }

        if (rSquaredBelowZero)
        {
            builder.Add(new NumericWarning(
                CurveModelErrorCodes.RSquaredBelowZero,
                "The exact R-squared numerator is negative; the value is retained without clamping."));
        }

        if (underflow)
        {
            builder.Add(new NumericWarning(
                CurveModelErrorCodes.NonzeroUnderflow,
                "A selected nonzero goodness-of-fit value rounded to signed zero."));
        }

        return builder.ToImmutable();
    }

    // R-6: the six named sites, each checked once, plus the bounded-interval re-checks inside every
    // comparison, predicate and accumulation loop, which reuse the enclosing site name.
    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        _checkpointObserver?.Invoke(phase);
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                CurveModelErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    CurveModelErrorCodes.TimeBudgetExceeded,
                    $"The configured wall-clock budget was exceeded during {phase}.");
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
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }
}
