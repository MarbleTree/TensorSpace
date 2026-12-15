using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.Statistics;

public sealed class DescriptiveStatisticsAnalyzer
{
    private const long FixedMemoryAllowanceBytes = 1_368;
    private const long BytesPerLimb = sizeof(ulong);

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.analysis.statistics.descriptive",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "Finite observations on uniform or timestamped axes; spacing is not used",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public DescriptiveStatisticsAnalyzer()
    {
    }

    internal DescriptiveStatisticsAnalyzer(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public AlgorithmDescriptor AlgorithmDescriptor => Descriptor;

    public NumericResult<DescriptiveStatisticsResult> Analyze(
        SampledSeries input,
        DescriptiveStatisticsOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial preflight");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        int observationCount = input.Count;
        DescriptiveStatisticSelection metrics = options.Metrics;
        bool needsExtrema = HasAny(metrics,
            DescriptiveStatisticSelection.Minimum | DescriptiveStatisticSelection.Maximum | DescriptiveStatisticSelection.Range);
        bool needsCentralMoment = NeedsCentralMoment(metrics, observationCount);
        bool needsMean = IsSelected(metrics, DescriptiveStatisticSelection.Mean);
        bool needsRms = IsSelected(metrics, DescriptiveStatisticSelection.RootMeanSquare);
        bool needsMad = IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteDeviation);
        bool needsNetChange = IsSelected(metrics, DescriptiveStatisticSelection.NetChange);
        bool needsMae = IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteValue);
        bool needsRange = IsSelected(metrics, DescriptiveStatisticSelection.Range);
        bool hasAggregatePass = needsMean || needsCentralMoment || needsRms || needsMad || needsMae;
        long estimatedWorkUnits = SaturatingAdd(
            EstimateWorkUnits(
                observationCount,
                needsExtrema,
                hasAggregatePass,
                needsMad,
                needsNetChange),
            EstimateMeanAbsoluteValueWorkUnits(observationCount, needsMae));
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(
            metrics,
            observationCount,
            needsRange,
            needsNetChange);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<DescriptiveStatisticsResult>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Descriptive statistics requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        NumericResult<bool>? preflightCheck = CheckExecution(context, stopwatch, "resource preflight completion");
        if (preflightCheck is not null)
        {
            return Fail(preflightCheck);
        }

        for (int i = 0; i < observationCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "finite-input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<DescriptiveStatisticsResult>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Descriptive statistics requires finite observations; sample {i} is not finite.");
            }
        }

        NumericResult<bool>? validationCompletion = CheckExecution(context, stopwatch, "finite-input validation completion");
        if (validationCompletion is not null)
        {
            return Fail(validationCompletion);
        }

        NumericResult<bool>? allocationCheck = CheckExecution(context, stopwatch, "arithmetic workspace allocation");
        if (allocationCheck is not null)
        {
            return Fail(allocationCheck);
        }

        ExactBinary64Accumulator? exactSum = hasAggregatePass && (needsMean || needsCentralMoment || needsMad)
            ? new ExactBinary64Accumulator()
            : null;
        ulong[] sumSquares = needsCentralMoment || needsRms
            ? new ulong[FixedBinary64Math.MomentLimbCount]
            : Array.Empty<ulong>();
        ulong[] centralProduct = needsCentralMoment
            ? new ulong[FixedBinary64Math.MomentLimbCount]
            : Array.Empty<ulong>();
        ulong[] centralMoment = needsCentralMoment
            ? new ulong[FixedBinary64Math.MomentLimbCount]
            : Array.Empty<ulong>();
        ulong[] absoluteDeviationSum = needsMad ? new ulong[FixedBinary64Math.SumLimbCount] : Array.Empty<ulong>();
        ulong[] exactTerm = needsMad ? new ulong[FixedBinary64Math.SumLimbCount] : Array.Empty<ulong>();
        ulong[] absoluteValueSum = needsMae ? new ulong[FixedBinary64Math.SumLimbCount] : Array.Empty<ulong>();
        bool needsRationalConversion = needsCentralMoment || needsRms || needsMad || needsMae;
        ulong[] conversionWorkspace = needsRationalConversion
            ? new ulong[FixedBinary64Math.MomentLimbCount]
            : Array.Empty<ulong>();

        double minimumValue = 0;
        double maximumValue = 0;
        AnalysisMetric minimum = default;
        AnalysisMetric maximum = default;
        AnalysisMetric range = default;
        AnalysisMetric mean = default;
        AnalysisMetric populationVariance = default;
        AnalysisMetric sampleVariance = default;
        AnalysisMetric populationStandardDeviation = default;
        AnalysisMetric sampleStandardDeviation = default;
        AnalysisMetric rootMeanSquare = default;
        AnalysisMetric meanAbsoluteDeviation = default;
        AnalysisMetric netChange = default;
        AnalysisMetric meanAbsoluteValue = default;

        if (needsExtrema)
        {
            NumericResult<bool>? extremaCheck = CheckExecution(context, stopwatch, "extrema scan");
            if (extremaCheck is not null)
            {
                return Fail(extremaCheck);
            }

            minimumValue = input[0];
            maximumValue = input[0];
            for (int i = 1; i < observationCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "extrema scan");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                double value = input[i];
                if (value < minimumValue || (value == 0 && minimumValue == 0 && IsNegativeZero(value)))
                {
                    minimumValue = value;
                }

                if (value > maximumValue || (value == 0 && maximumValue == 0 && !IsNegativeZero(value)))
                {
                    maximumValue = value;
                }
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.Minimum))
            {
                minimum = AnalysisMetric.Available(minimumValue);
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.Maximum))
            {
                maximum = AnalysisMetric.Available(maximumValue);
            }
        }

        if (hasAggregatePass)
        {
            NumericResult<bool>? accumulationStart = CheckExecution(context, stopwatch, "exact accumulation");
            if (accumulationStart is not null)
            {
                return Fail(accumulationStart);
            }

            for (int i = 0; i < observationCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact accumulation");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                double value = input[i];
                if (exactSum is not null && !exactSum.TryAdd(value))
                {
                    return NumericalFailure("The exact signed sum exceeded its proven fixed-width capacity.");
                }

                if ((needsCentralMoment || needsRms) && !FixedBinary64Math.TryAddSquare(sumSquares, value))
                {
                    return NumericalFailure("The exact sum of squares exceeded its proven fixed-width capacity.");
                }

                if (needsMae && !FixedBinary64Math.TryAddAbsoluteValue(absoluteValueSum, value))
                {
                    return NumericalFailure("The exact absolute-value sum exceeded its proven fixed-width capacity.");
                }
            }

            if (exactSum is not null && exactSum.TermCount != observationCount)
            {
                return NumericalFailure("The exact signed sum observation count invariant failed.");
            }
        }

        int exactAggregateSumSign = exactSum?.Sign ?? 0;

        if (needsMean)
        {
            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            if (exactSum is null
                || !CorrectlyRoundedMeanConverter.TryConvert(
                    exactSum.Magnitude,
                    exactSum.Sign,
                    observationCount,
                    out double value))
            {
                return NumericalFailure("The exact arithmetic mean could not be represented as a finite correctly rounded binary64 value.");
            }

            mean = AnalysisMetric.Available(value);
        }

        if (needsCentralMoment)
        {
            if (exactSum is null
                || !FixedBinary64Math.TryMultiplyByUInt64(sumSquares, (ulong)observationCount, centralProduct)
                || !FixedBinary64Math.TryMultiply(exactSum.Magnitude, exactSum.Magnitude, centralMoment)
                || !FixedBinary64Math.TrySubtract(centralProduct, centralMoment, centralMoment))
            {
                return NumericalFailure("The exact central-moment numerator violated its nonnegative fixed-width invariant.");
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.PopulationVariance))
            {
                NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
                if (conversionCheck is not null)
                {
                    return Fail(conversionCheck);
                }

                if (!FixedBinary64Math.TryRoundRationalToDouble(
                        centralMoment,
                        (ulong)observationCount * (ulong)observationCount,
                        1_074,
                        conversionWorkspace,
                        out double value))
                {
                    return NumericalFailure("Population variance overflowed finite binary64 representation.");
                }

                populationVariance = AnalysisMetric.Available(value);
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.SampleVariance))
            {
                if (observationCount == 1)
                {
                    sampleVariance = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.InsufficientObservations);
                }
                else
                {
                    NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
                    if (conversionCheck is not null)
                    {
                        return Fail(conversionCheck);
                    }

                    ulong denominator = (ulong)observationCount * (ulong)(observationCount - 1);
                    if (!FixedBinary64Math.TryRoundRationalToDouble(centralMoment, denominator, 1_074, conversionWorkspace, out double sampleVarianceValue))
                    {
                        return NumericalFailure("Sample variance overflowed finite binary64 representation.");
                    }

                    sampleVariance = AnalysisMetric.Available(sampleVarianceValue);
                }
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.PopulationStandardDeviation))
            {
                NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
                if (conversionCheck is not null)
                {
                    return Fail(conversionCheck);
                }

                ulong denominator = (ulong)observationCount * (ulong)observationCount;
                if (!FixedBinary64Math.TryRoundSquareRootRatioToDouble(centralMoment, denominator, conversionWorkspace, out double value))
                {
                    return NumericalFailure("Population standard deviation overflowed finite binary64 representation.");
                }

                populationStandardDeviation = AnalysisMetric.Available(value);
            }

            if (IsSelected(metrics, DescriptiveStatisticSelection.SampleStandardDeviation))
            {
                if (observationCount == 1)
                {
                    sampleStandardDeviation = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.InsufficientObservations);
                }
                else
                {
                    NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
                    if (conversionCheck is not null)
                    {
                        return Fail(conversionCheck);
                    }

                    ulong denominator = (ulong)observationCount * (ulong)(observationCount - 1);
                    if (!FixedBinary64Math.TryRoundSquareRootRatioToDouble(centralMoment, denominator, conversionWorkspace, out double value))
                    {
                        return NumericalFailure("Sample standard deviation overflowed finite binary64 representation.");
                    }

                    sampleStandardDeviation = AnalysisMetric.Available(value);
                }
            }
        }

        if (IsSelected(metrics, DescriptiveStatisticSelection.SampleVariance) && observationCount == 1)
        {
            sampleVariance = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.InsufficientObservations);
        }

        if (IsSelected(metrics, DescriptiveStatisticSelection.SampleStandardDeviation) && observationCount == 1)
        {
            sampleStandardDeviation = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.InsufficientObservations);
        }

        if (needsRms)
        {
            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            if (!FixedBinary64Math.TryRoundSquareRootRatioToDouble(
                    sumSquares,
                    (ulong)observationCount,
                    conversionWorkspace,
                    out double value))
            {
                return NumericalFailure("Root mean square overflowed finite binary64 representation.");
            }

            rootMeanSquare = AnalysisMetric.Available(value);
        }

        if (needsMad)
        {
            NumericResult<bool>? madStart = CheckExecution(context, stopwatch, "mean absolute deviation pass");
            if (madStart is not null)
            {
                return Fail(madStart);
            }

            if (exactSum is null)
            {
                return NumericalFailure("The exact mean accumulator required by mean absolute deviation was unavailable.");
            }

            for (int i = 0; i < observationCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "mean absolute deviation pass");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                if (!FixedBinary64Math.TryAddCenteredAbsoluteDeviation(
                        absoluteDeviationSum,
                        exactTerm,
                        exactSum.Magnitude,
                        exactSum.Sign,
                        input[i],
                        observationCount))
                {
                    return NumericalFailure("The exact mean absolute deviation numerator exceeded its proven fixed-width capacity.");
                }
            }

            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            ulong madDenominator = (ulong)observationCount * (ulong)observationCount;
            if (!FixedBinary64Math.TryRoundRationalToDouble(absoluteDeviationSum, madDenominator, 0, conversionWorkspace, out double madValue))
            {
                return NumericalFailure("Mean absolute deviation overflowed finite binary64 representation.");
            }

            meanAbsoluteDeviation = AnalysisMetric.Available(madValue);
        }

        if (needsMae)
        {
            NumericResult<bool>? maeConversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (maeConversionCheck is not null)
            {
                return Fail(maeConversionCheck);
            }

            if (!FixedBinary64Math.TryRoundRationalToDouble(
                    absoluteValueSum,
                    (ulong)observationCount,
                    0,
                    conversionWorkspace,
                    out double meanAbsoluteValueResult))
            {
                return NumericalFailure("Mean absolute value overflowed finite binary64 representation.");
            }

            meanAbsoluteValue = AnalysisMetric.Available(meanAbsoluteValueResult);
        }

        ExactBinary64Accumulator? differenceAccumulator = exactSum;
        if (needsRange || needsNetChange)
        {
            differenceAccumulator ??= new ExactBinary64Accumulator();
        }

        bool rangeNonzeroUnderflow = false;
        if (needsRange)
        {
            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            differenceAccumulator!.Reset();
            if (!differenceAccumulator.TryAdd(maximumValue) || !differenceAccumulator.TryRemove(minimumValue)
                || !CorrectlyRoundedMeanConverter.TryConvert(
                    differenceAccumulator.Magnitude,
                    differenceAccumulator.Sign,
                    divisor: 1,
                    out double rangeValue))
            {
                return NumericalFailure("Range overflowed finite binary64 representation or exact conversion failed.");
            }

            range = AnalysisMetric.Available(rangeValue);
            rangeNonzeroUnderflow = rangeValue == 0 && differenceAccumulator.Sign != 0;
        }

        bool netChangeNonzeroUnderflow = false;
        if (needsNetChange)
        {
            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            differenceAccumulator!.Reset();
            if (!differenceAccumulator.TryAdd(input[observationCount - 1])
                || !differenceAccumulator.TryRemove(input[0])
                || !CorrectlyRoundedMeanConverter.TryConvert(
                    differenceAccumulator.Magnitude,
                    differenceAccumulator.Sign,
                    divisor: 1,
                    out double netChangeValue))
            {
                return NumericalFailure("Net change overflowed finite binary64 representation or exact conversion failed.");
            }

            netChange = AnalysisMetric.Available(netChangeValue);
            netChangeNonzeroUnderflow = netChangeValue == 0 && differenceAccumulator.Sign != 0;
        }

        bool hasNonzeroUnderflow = false;
        hasNonzeroUnderflow |= needsMean && mean.Value == 0 && exactAggregateSumSign != 0;
        hasNonzeroUnderflow |= IsSelected(metrics, DescriptiveStatisticSelection.PopulationVariance)
            && !FixedBinary64Math.IsZero(centralMoment) && populationVariance.Value == 0;
        hasNonzeroUnderflow |= IsSelected(metrics, DescriptiveStatisticSelection.SampleVariance)
            && observationCount > 1 && !FixedBinary64Math.IsZero(centralMoment) && sampleVariance.Value == 0;
        hasNonzeroUnderflow |= IsSelected(metrics, DescriptiveStatisticSelection.PopulationStandardDeviation)
            && !FixedBinary64Math.IsZero(centralMoment) && populationStandardDeviation.Value == 0;
        hasNonzeroUnderflow |= IsSelected(metrics, DescriptiveStatisticSelection.SampleStandardDeviation)
            && observationCount > 1 && !FixedBinary64Math.IsZero(centralMoment) && sampleStandardDeviation.Value == 0;
        hasNonzeroUnderflow |= needsRms && !FixedBinary64Math.IsZero(sumSquares) && rootMeanSquare.Value == 0;
        hasNonzeroUnderflow |= needsMad && !FixedBinary64Math.IsZero(absoluteDeviationSum) && meanAbsoluteDeviation.Value == 0;
        hasNonzeroUnderflow |= needsMae && !FixedBinary64Math.IsZero(absoluteValueSum) && meanAbsoluteValue.Value == 0;
        hasNonzeroUnderflow |= rangeNonzeroUnderflow;
        hasNonzeroUnderflow |= netChangeNonzeroUnderflow;

        NumericResult<bool>? constructionCheck = CheckExecution(context, stopwatch, "result construction");
        if (constructionCheck is not null)
        {
            return Fail(constructionCheck);
        }

        NumericWarning[] warnings = hasNonzeroUnderflow
            ? [new NumericWarning(
                AnalysisWarningCodes.NonzeroUnderflow,
                "At least one requested nonzero statistic rounded to signed zero.")]
            : [];
        DescriptiveStatisticsResult result = new(
            observationCount,
            input.Axis.Kind,
            input.ValueUnit,
            options,
            Descriptor,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes,
            minimum,
            maximum,
            range,
            mean,
            populationVariance,
            sampleVariance,
            populationStandardDeviation,
            sampleStandardDeviation,
            rootMeanSquare,
            meanAbsoluteDeviation,
            netChange,
            meanAbsoluteValue);

        // F84: the complete successful result, including its immutable warning
        // storage, is constructed before the final publication checkpoint. If that
        // checkpoint reports cancellation or an expired deadline the completed result
        // is discarded and only the execution-control failure is returned.
        NumericResult<DescriptiveStatisticsResult> success = NumericResult<DescriptiveStatisticsResult>.Success(
            result,
            warnings);

        NumericResult<bool>? publicationCheck = CheckExecution(context, stopwatch, "final publication");
        if (publicationCheck is not null)
        {
            return Fail(publicationCheck);
        }

        return success;
    }

    internal static long EstimateWorkUnits(
        int observationCount,
        bool includeExtrema,
        bool includeAggregate,
        bool includeMad,
        bool includeNetChange)
    {
        long count = observationCount;
        long work = count;
        if (includeExtrema)
        {
            work = SaturatingAdd(work, count);
        }

        if (includeAggregate)
        {
            work = SaturatingAdd(work, count);
        }

        if (includeMad)
        {
            work = SaturatingAdd(work, count);
        }

        if (includeNetChange)
        {
            work = SaturatingAdd(work, 2);
        }

        return work;
    }

    // T2.6.2 (Q3): the additive MAE work charge. Selecting the new flag costs one
    // absolute-value accumulation unit per observation; the aggregate pass itself is
    // already charged by EstimateWorkUnits above, so a selection that is alone adds
    // 2N and a selection alongside another aggregate adds N.
    internal static long EstimateMeanAbsoluteValueWorkUnits(int observationCount, bool includeMeanAbsoluteValue)
    {
        return includeMeanAbsoluteValue ? SaturatingAdd(0, observationCount) : 0;
    }

    internal static long EstimateAdditionalMemoryBytes(
        DescriptiveStatisticSelection metrics,
        int observationCount,
        bool includeRange,
        bool includeNetChange)
    {
        bool central = NeedsCentralMoment(metrics, observationCount);
        bool mean = IsSelected(metrics, DescriptiveStatisticSelection.Mean);
        bool rms = IsSelected(metrics, DescriptiveStatisticSelection.RootMeanSquare);
        bool mad = IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteDeviation);
        bool mae = IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteValue);
        bool needsSum = mean || central || mad || includeRange || includeNetChange;
        bool needsSquares = central || rms;
        bool hasRationalOutput = central || rms || mad || mae;
        long limbs = 0;
        if (needsSum)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.SumLimbCount);
        }

        if (needsSquares)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.MomentLimbCount);
        }

        if (central)
        {
            limbs = SaturatingAdd(limbs, 2L * FixedBinary64Math.MomentLimbCount);
        }

        if (mad)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.SumLimbCount);
        }

        // F86: the MAE memory inventory is the absolute-value accumulator (one
        // SumLimbCount buffer, charged here), the rational conversion workspace
        // (already charged by hasRationalOutput below, which includes mae), the
        // additional AnalysisMetric result member, the underflow warning object and
        // the completed NumericResult publication. The member, warning and wrapper
        // costs fall inside the accepted 1 368-byte fixed engineering allowance
        // (664-byte measured cumulative non-limb managed allocation including the
        // outer stopwatch, 544-byte simultaneous accumulator stack buffers and the
        // 160-byte warning/result-wrapper diagnostic allowance); only the two
        // fixed-width buffers are limb-sized and are therefore charged explicitly.
        if (mae)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.SumLimbCount);
        }

        if (needsSum || mad)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.SumLimbCount);
        }

        if (hasRationalOutput)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.MomentLimbCount);
        }
        else if (needsSum)
        {
            limbs = SaturatingAdd(limbs, FixedBinary64Math.SumLimbCount);
        }

        return SaturatingAdd(FixedMemoryAllowanceBytes, SaturatingMultiply(limbs, BytesPerLimb));
    }

    private static bool NeedsCentralMoment(DescriptiveStatisticSelection metrics, int observationCount)
    {
        return IsSelected(metrics, DescriptiveStatisticSelection.PopulationVariance)
            || IsSelected(metrics, DescriptiveStatisticSelection.PopulationStandardDeviation)
            || (observationCount > 1 && HasAny(metrics,
                DescriptiveStatisticSelection.SampleVariance | DescriptiveStatisticSelection.SampleStandardDeviation));
    }

    private static bool IsSelected(DescriptiveStatisticSelection metrics, DescriptiveStatisticSelection metric)
    {
        return (metrics & metric) != 0;
    }

    private static bool HasAny(DescriptiveStatisticSelection metrics, DescriptiveStatisticSelection selected)
    {
        return (metrics & selected) != 0;
    }

    private static bool IsNegativeZero(double value)
    {
        return value == 0 && BitConverter.DoubleToInt64Bits(value) < 0;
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

    private static NumericResult<DescriptiveStatisticsResult> NumericalFailure(string message)
    {
        return NumericResult<DescriptiveStatisticsResult>.Failure(AnalysisErrorCodes.NumericalFailure, message);
    }

    private static NumericResult<DescriptiveStatisticsResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<DescriptiveStatisticsResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
