namespace TensorSpace.SignalProcessing.CurveFitting;

// F127/F130: the inventories below are engineering estimates of the expected cost of the
// operation for the given sample count, not guaranteed allocator ceilings. Version 2
// reconciles the memory inventories with the allocation plan actually performed by the
// shared kernel, including the late numerical-failure and interrupted-publication paths;
// the itemized inventory is recorded in docs/T7.1-R2-REVIEW-REFINEMENT.md.
internal static class CurveResourceEstimator
{
    internal const int EstimateVersion = 3;

    internal const int FrozenEstimateVersion = 2;

    // §4.2: the fit/attempt surface selects the frozen accepted v2 model from degree and retention
    // only, so every accepted T7.1 boundary test still observes the accepted version and figures.
    internal static bool FrozenFitModelSelected(int degree, CurveSingularValueRetention retention)
    {
        return degree == 1 && retention == CurveSingularValueRetention.None;
    }

    internal static int SelectedFitVersion(int degree, CurveSingularValueRetention retention)
    {
        return FrozenFitModelSelected(degree, retention) ? FrozenEstimateVersion : EstimateVersion;
    }

    // §4.2: the evaluation surface selects from the available model metadata, independently of
    // retention, because the singular-value diagnostics are deliberately not part of the snapshot.
    internal static int SelectedEvaluationVersion(int degree)
    {
        return degree == 1 ? FrozenEstimateVersion : EstimateVersion;
    }

    internal static long FitWork(int sampleCount, int degree = 1, CurveSingularValueRetention retention = CurveSingularValueRetention.None)
    {
        if (FrozenFitModelSelected(degree, retention))
        {
            try
            {
                return checked((108L * sampleCount) + 254L);
            }
            catch (OverflowException)
            {
                return long.MaxValue;
            }
        }

        try
        {
            return checked(
                checked(PerSampleWorkUnits(degree) * sampleCount)
                + checked(FixedWorkUnits(degree) + RetentionWorkCharge(degree, retention)));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long AttemptWork(int sampleCount, int degree = 1, CurveSingularValueRetention retention = CurveSingularValueRetention.None)
    {
        if (FrozenFitModelSelected(degree, retention))
        {
            try
            {
                return checked((110L * sampleCount) + 292L);
            }
            catch (OverflowException)
            {
                return long.MaxValue;
            }
        }

        try
        {
            return checked(
                checked(PerSampleAttemptWorkUnits(degree) * sampleCount)
                + checked(FixedAttemptWorkUnits(degree) + RetentionWorkCharge(degree, retention)));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long FitMemoryBytes(int sampleCount, int degree = 1, CurveSingularValueRetention retention = CurveSingularValueRetention.None)
    {
        if (FrozenFitModelSelected(degree, retention))
        {
            try
            {
                return checked((112L * sampleCount) + 2488L);
            }
            catch (OverflowException)
            {
                return long.MaxValue;
            }
        }

        try
        {
            return checked(
                checked(PerSampleMemoryBytes(degree) * sampleCount)
                + checked(FixedMemoryBytes(degree) + RetentionMemoryCharge(degree, retention)));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long AttemptMemoryBytes(int sampleCount, int degree = 1, CurveSingularValueRetention retention = CurveSingularValueRetention.None)
    {
        if (FrozenFitModelSelected(degree, retention))
        {
            try
            {
                return checked((112L * sampleCount) + 3288L);
            }
            catch (OverflowException)
            {
                return long.MaxValue;
            }
        }

        try
        {
            return checked(
                checked(PerSampleMemoryBytes(degree) * sampleCount)
                + checked(FixedAttemptMemoryBytes(degree) + RetentionMemoryCharge(degree, retention)));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarEvaluationWork(int degree = 1)
    {
        try
        {
            return checked(2L * (degree + 1L) + 5L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long BatchEvaluationWork(int coordinateCount, int degree = 1)
    {
        try
        {
            return checked(ScalarEvaluationWork(degree) * coordinateCount + 32L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarEvaluationMemoryBytes()
    {
        return 480;
    }

    internal static long BatchEvaluationMemoryBytes(int coordinateCount)
    {
        try
        {
            return checked((32L * coordinateCount) + 304L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    // T7.3 R-1: EstimateVersion stays 3 and FrozenEstimateVersion stays 2, and every accepted fit,
    // attempt, scalar-evaluation and batch-evaluation figure above is unchanged byte-for-byte.
    // T7.3 R-2/R-3: the derivative surface and the opt-in extrapolation path are estimated at a NEW
    // marker, version 4, so no accepted boundary test observes a changed version or figure.
    internal const int DerivativeEstimateVersion = 4;

    // R-3 (F155): the +4 per coordinate charges the overflow-aware normalization probe of X-9, and the
    // +64 charges the bounded warning object and warning collection of R-6.
    internal const int ExtrapolationExtraWorkPerCoordinate = 4;

    internal const int WarningInventoryBytes = 64;

    // R-2: the derivative-only rows of the R-5 inventory are stated once so the closed forms below are
    // the sum of that inventory by construction rather than a restatement of it.
    internal static long RetainedDerivativeTerms(int degree, int order)
    {
        if (degree < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(degree), degree, "Estimate degree must be non-negative.");
        }

        if (order < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(order), order, "Estimate order must be non-negative.");
        }

        long terms = (long)degree + 1L - order;
        return terms > 0 ? terms : 0L;
    }

    internal static long DerivativeDeltaWork(int degree, int order)
    {
        long retained = RetainedDerivativeTerms(degree, order);
        try
        {
            return checked(checked(7L * retained) + checked(4L * order + 11L));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    // F158: the simultaneous allocation plan on the derivative surface is the unscaled derivative
    // coefficient sequence AND the prescaled sequence the bounded attempt of N-6 builds, i.e. two
    // arrays of max(0, p - k) doubles. The unscaled retry of N-6r reuses the unscaled sequence and
    // adds no allocation, so the plan stays at two sequences for every degree and order.
    internal const int RetainedDerivativeSequences = 2;

    internal static long DerivativeDeltaMemoryBytes(int degree, int order)
    {
        long retained = RetainedDerivativeTerms(degree, order);
        try
        {
            return checked(
                checked(checked(8L * RetainedDerivativeSequences) * retained)
                + WarningInventoryBytes);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarDerivativeWork(int degree, int order)
    {
        try
        {
            return checked(ScalarEvaluationWork(degree) + DerivativeDeltaWork(degree, order));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarDerivativeMemoryBytes(int degree, int order)
    {
        try
        {
            return checked(ScalarEvaluationMemoryBytes() + DerivativeDeltaMemoryBytes(degree, order));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    // R-3: the opt-in extrapolation figures are derived from the accepted ones, so the delta is the
    // stated charge rather than a restated constant.
    internal static long ScalarExtrapolationWork(int degree)
    {
        try
        {
            return checked(ScalarEvaluationWork(degree) + ExtrapolationExtraWorkPerCoordinate);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long ScalarExtrapolationMemoryBytes()
    {
        return checked(ScalarEvaluationMemoryBytes() + WarningInventoryBytes);
    }

    internal static long BatchExtrapolationWork(int coordinateCount, int degree = 1)
    {
        try
        {
            return checked(checked(ScalarEvaluationWork(degree) + ExtrapolationExtraWorkPerCoordinate) * coordinateCount + 32L);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    internal static long BatchExtrapolationMemoryBytes(int coordinateCount)
    {
        try
        {
            return checked(BatchEvaluationMemoryBytes(coordinateCount) + WarningInventoryBytes);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    // R-3: version selection. The value path with the default policy keeps the accepted v2/v3 rule
    // exactly; a derivative request or an explicitly allowed extrapolation selects version 4.
    internal static int SelectedEstimateVersion(int degree, int order, bool allowExtrapolation)
    {
        if (order > 0 || allowExtrapolation)
        {
            return DerivativeEstimateVersion;
        }

        return SelectedEvaluationVersion(degree);
    }

    // §4.4 per-sample total (14p + 26)N plus the itemized backend allowance (3p² + 3p + 49)N,
    // which is (3p² + 17p + 75)N.
    private static long PerSampleWorkUnits(int degree)
    {
        long p = degree + 1L;
        return checked(checked(checked(3L * checked(p * p)) + checked(17L * p)) + 75L);
    }

    // §4.4 fixed units 6p³ + 3p² + 11p + 147.
    private static long FixedWorkUnits(int degree)
    {
        long p = degree + 1L;
        long p2 = checked(p * p);
        return checked(checked(checked(6L * checked(p2 * p)) + checked(3L * p2)) + checked(checked(11L * p) + 147L));
    }

    // W_attempt(N, p) = W_fit(N, p) + 2N + 38.
    private static long PerSampleAttemptWorkUnits(int degree)
    {
        return checked(PerSampleWorkUnits(degree) + 2L);
    }

    private static long FixedAttemptWorkUnits(int degree)
    {
        return checked(FixedWorkUnits(degree) + 38L);
    }

    // §4.3 success total 88N + 24Np + 40p² + 104p + 2296.
    private static long PerSampleMemoryBytes(int degree)
    {
        long p = degree + 1L;
        return checked(88L + checked(24L * p));
    }

    private static long FixedMemoryBytes(int degree)
    {
        long p = degree + 1L;
        return checked(checked(checked(40L * checked(p * p)) + checked(104L * p)) + 2296L);
    }

    // M_attempt(N, p) = M_fit(N, p) + 800.
    private static long FixedAttemptMemoryBytes(int degree)
    {
        return checked(FixedMemoryBytes(degree) + 800L);
    }

    // §4.3 retention memory surcharges: Extrema 112 (two doubles plus the carrier object),
    // FullArray 8p + 128 (array payload, header and carrier object).
    private static long RetentionMemoryCharge(int degree, CurveSingularValueRetention retention)
    {
        return retention switch
        {
            CurveSingularValueRetention.Extrema => 112L,
            CurveSingularValueRetention.FullArray => checked(checked(8L * (degree + 1L)) + 128L),
            _ => 0L,
        };
    }

    // §4.3 retention work surcharges: the p - 1 descending-order validations of P-9 whenever
    // retention is not None, plus the p copy units of the FullArray publication.
    private static long RetentionWorkCharge(int degree, CurveSingularValueRetention retention)
    {
        long p = degree + 1L;
        return retention switch
        {
            CurveSingularValueRetention.Extrema => checked(p - 1L),
            CurveSingularValueRetention.FullArray => checked(checked(2L * p) - 1L),
            _ => 0L,
        };
    }

    // ---------------------------------------------------------------- T7.4 goodness-of-fit diagnostics (design §6 R-1…R-9)
    //
    // R-1: EstimateVersion stays 3, FrozenEstimateVersion stays 2 and DerivativeEstimateVersion
    // stays 4; every accepted fit, attempt, evaluation, derivative and extrapolation figure above is
    // byte-identical. The analysis introduces exactly one new marker, AnalysisEstimateVersion = 5,
    // and the closed forms below are sums of the itemized inventory that condition C of the T7.4
    // implementation directive reconciles against the accepted primitives.
    internal const int AnalysisEstimateVersion = 5;

    // Fixed allowance: descriptor, capability and options probes, the null/enum/mask validation,
    // the source-dependency conflict probe, the execution preflight and the result wrapper.
    internal const long AnalysisFixedWorkUnits = 96L;

    // One ordinal comparison per unit spelling pair, charged at two code units per character of the
    // four spellings (observations independent, observations dependent, fit independent, fit dependent),
    // with the accepted saturating arithmetic and no length cap.
    internal const long AnalysisWorkUnitsPerUnitCharacter = 2L;

    // Finiteness scans of the two stored sequences: one check, one branch and one loop step, twice per
    // element.
    internal const long AnalysisStoredFinitenessWorkUnitsPerElement = 6L;

    // Finiteness scan of the observation sequence: one check, one branch and one loop step.
    internal const long AnalysisObservationScanWorkUnitsPerElement = 3L;

    // Ordered bitwise coordinate comparison: one encode, one compare and one loop step per element.
    internal const long AnalysisCoordinateComparisonWorkUnitsPerElement = 3L;

    // Residual consistency predicate: one subtract, one bitwise compare and one loop step per element.
    internal const long AnalysisPredicateWorkUnitsPerElement = 3L;

    // Residual-square accumulation into the 67-limb SSE accumulator through TryAddSquare.
    internal const long AnalysisResidualSquareWorkUnitsPerElement = 69L;

    // Condition C: the signed source-moment charge is derived from the accepted helpers' bounded
    // operations rather than from their limb counts alone. ExactBinary64Accumulator.TryAdd costs one
    // decode, 34 term-buffer zeroings and 2 term-limb writes, one sign decode and negate, the worst-case
    // opposite-sign arm (34 CompareMagnitude, 34 SubtractMagnitude and 34 copy) and one loop step, which
    // is 141; FixedBinary64Math.TryAddSquare adds one decode, one mantissa square and 67 accumulation
    // limbs, which is 69. The per-element charge is therefore 210, not the CP0-R3 figure of 104.
    internal const long AnalysisSourceMomentWorkUnitsPerElement = 210L;

    // Absolute-value accumulation into the 34-limb MAE accumulator through TryAddAbsoluteValue.
    internal const long AnalysisAbsoluteDeviationWorkUnitsPerElement = 35L;

    // Central-moment composition C = N*Q - S^2: TryMultiplyByUInt64 67 + TryMultiply 4489 + TrySubtract 67.
    internal const long AnalysisCentralMomentCompositionWorkUnits = 4_623L;

    // R-squared numerator formation C - N*B: TryMultiplyByUInt64 67 + CompareMagnitude 67 + TrySubtract 67.
    internal const long AnalysisR2NumeratorWorkUnits = 201L;

    // Condition C: the unsigned rational conversion charge is derived from the bounded search, comparison
    // and limb-processing operations of FixedBinary64Math.TryRoundRationalToDouble rather than from the
    // 68-limb workspace length. FindRationalFloor runs at most 63 iterations over [0, MaximumFiniteBits],
    // each costing one component decode, three MultiplyUInt128ByUInt64 limb writes, 68 SetShiftedWords
    // writes, 68 CompareMagnitude reads and one loop step (141), and CompareRationalWithUpperMidpoint
    // adds one further decode, three limb writes, 68 writes and 68 reads (140).
    internal const long AnalysisUnsignedRationalConversionWorkUnits = 9_023L;

    // Condition C: the signed conversion used for R-squared, TryRoundSignedRationalToDouble, runs at most
    // 63 iterations of one decode, 67 TryMultiplyByUInt64 limbs, 68 CompareShiftedMagnitude reads and one
    // loop step (137), plus one midpoint comparison of 136.
    internal const long AnalysisSignedRationalConversionWorkUnits = 8_767L;

    // Up to three NumericWarning objects and the immutable collection that carries them.
    internal const long AnalysisWarningCollectionWorkUnits = 12L;

    internal const long AnalysisPreflightMemoryBytes = 480L;

    // The immutable result carrier and its four metric slots; an interrupted publication is charged the
    // same allowance because the failure carrier has the same shape.
    internal const long AnalysisPublicationMemoryBytes = 256L;

    // Three NumericWarning records at the accepted 320-byte ceiling plus the 64-byte collection.
    internal const long AnalysisWarningMemoryBytes = 1_024L;

    // Condition C: the 67-limb SSE accumulator (536) plus the 16-byte stackalloc ulong[2] scratch that
    // TryAddSquare uses to publish its shifted words.
    internal const long AnalysisResidualSquareMemoryBytes = 552L;

    // Condition C: the 67-limb source-square accumulator (536), the 34-limb signed source magnitude (272),
    // the 16-byte TryAddSquare scratch and the two potentially simultaneous 34-limb stackalloc buffers
    // inside ExactBinary64Accumulator.Update (term at line 73 and difference at line 114, 544 bytes
    // together), which the CP0-R3 inventory omitted.
    internal const long AnalysisSourceMomentMemoryBytes = 1_368L;

    // CentralProduct and CentralMoment, charged whenever SST or R-squared is selected.
    internal const long AnalysisCentralMomentScratchMemoryBytes = 1_072L;

    // ScaledResidualSquares and NumeratorMagnitude, charged only when R-squared is selected.
    internal const long AnalysisR2ScratchMemoryBytes = 1_072L;

    // The 34-limb MAE accumulator (272) plus the 8-byte stackalloc ulong[1] scratch of TryAddAbsoluteValue.
    internal const long AnalysisAbsoluteDeviationMemoryBytes = 280L;

    // Condition C: the 68-limb rational conversion workspace (544) plus the 24-byte stackalloc ulong[3]
    // scratch that CompareRationalCandidate and CompareRationalWithUpperMidpoint use for the shifted
    // denominator words.
    internal const long AnalysisConversionWorkspaceMemoryBytes = 568L;

    // R-2: the work closed form. Every conditional term is gated by the same predicate as the itemized
    // inventory, and N is always fit.Count (N-17), never a caller sequence length.
    internal static long AnalysisWorkUnits(
        int observationCount,
        long unitCharacterTotal,
        CurveFitQualitySelection selection,
        bool predicateTier)
    {
        if (observationCount < 0 || unitCharacterTotal < 0)
        {
            return long.MaxValue;
        }

        bool any = selection != CurveFitQualitySelection.None;
        bool sumOfSquares = (selection & CurveFitQualitySelection.SumOfResidualSquares) != 0;
        bool totalSumOfSquares = (selection & CurveFitQualitySelection.TotalSumOfSquares) != 0;
        bool coefficientOfDetermination = (selection & CurveFitQualitySelection.CoefficientOfDetermination) != 0;
        bool meanAbsoluteError = (selection & CurveFitQualitySelection.MeanAbsoluteError) != 0;
        bool sourceDependent = totalSumOfSquares || coefficientOfDetermination;
        bool residualSquarePath = sumOfSquares || coefficientOfDetermination;
        bool sourceMomentPath = totalSumOfSquares || coefficientOfDetermination;

        try
        {
            long n = observationCount;
            long work = AnalysisFixedWorkUnits;
            if (sourceDependent)
            {
                work = checked(work + checked(AnalysisWorkUnitsPerUnitCharacter * unitCharacterTotal));
                work = checked(work + checked(AnalysisObservationScanWorkUnitsPerElement * n));
                work = checked(work + AnalysisCentralMomentCompositionWorkUnits);
            }

            if (any)
            {
                work = checked(work + checked(AnalysisStoredFinitenessWorkUnitsPerElement * n));
                work = checked(work + AnalysisWarningCollectionWorkUnits);
            }

            if (predicateTier)
            {
                work = checked(work + checked(AnalysisCoordinateComparisonWorkUnitsPerElement * n));
                work = checked(work + checked(AnalysisPredicateWorkUnitsPerElement * n));
            }

            if (residualSquarePath)
            {
                work = checked(work + checked(AnalysisResidualSquareWorkUnitsPerElement * n));
            }

            if (sourceMomentPath)
            {
                work = checked(work + checked(AnalysisSourceMomentWorkUnitsPerElement * n));
            }

            if (meanAbsoluteError)
            {
                work = checked(work + checked(AnalysisAbsoluteDeviationWorkUnitsPerElement * n));
            }

            if (totalSumOfSquares && coefficientOfDetermination)
            {
                work = checked(work + AnalysisCentralMomentCompositionWorkUnits);
            }

            if (coefficientOfDetermination)
            {
                work = checked(work + AnalysisR2NumeratorWorkUnits);
                work = checked(work + AnalysisSignedRationalConversionWorkUnits);
            }

            int unsignedConversions = (sumOfSquares ? 1 : 0)
                + (totalSumOfSquares ? 1 : 0)
                + (meanAbsoluteError ? 1 : 0);
            work = checked(work + checked(AnalysisUnsignedRationalConversionWorkUnits * unsignedConversions));
            return work;
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    // R-2: the memory closed form, in bytes. Memory is independent of N: the operation allocates fixed-size
    // limb buffers only and never allocates per observation.
    internal static long AnalysisMemoryBytes(CurveFitQualitySelection selection)
    {
        bool any = selection != CurveFitQualitySelection.None;
        bool sumOfSquares = (selection & CurveFitQualitySelection.SumOfResidualSquares) != 0;
        bool totalSumOfSquares = (selection & CurveFitQualitySelection.TotalSumOfSquares) != 0;
        bool coefficientOfDetermination = (selection & CurveFitQualitySelection.CoefficientOfDetermination) != 0;
        bool meanAbsoluteError = (selection & CurveFitQualitySelection.MeanAbsoluteError) != 0;

        try
        {
            long memory = checked(AnalysisPreflightMemoryBytes + AnalysisPublicationMemoryBytes);
            if (any)
            {
                memory = checked(memory + AnalysisWarningMemoryBytes);
                memory = checked(memory + AnalysisConversionWorkspaceMemoryBytes);
            }

            if (sumOfSquares || coefficientOfDetermination)
            {
                memory = checked(memory + AnalysisResidualSquareMemoryBytes);
            }

            if (totalSumOfSquares || coefficientOfDetermination)
            {
                memory = checked(memory + AnalysisSourceMomentMemoryBytes);
                memory = checked(memory + AnalysisCentralMomentScratchMemoryBytes);
            }

            if (coefficientOfDetermination)
            {
                memory = checked(memory + AnalysisR2ScratchMemoryBytes);
            }

            if (meanAbsoluteError)
            {
                memory = checked(memory + AnalysisAbsoluteDeviationMemoryBytes);
            }

            return memory;
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }
}
