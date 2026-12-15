using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.Residual;

public sealed class ResidualDescriber
{
    private const long FixedAdditionalMemoryBytes = 4_096;
    private const long BytesPerLimb = sizeof(ulong);
    private const long Megabyte = 1_048_576;

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.analysis.residual.description",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "Finite residual observations on their existing uniform or timestamped axis",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public ResidualDescriber()
    {
    }

    internal ResidualDescriber(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<ResidualDescription> Describe(
        SampledSeries residuals,
        ResidualDescriptionOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(residuals);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);
        return DescribeCore(residuals, options, context, fit: null);
    }

    public NumericResult<ResidualDescription> Describe(
        HarmonicFitResult fit,
        ResidualDescriptionOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);
        return DescribeCore(fit.ResidualSeries, options, context, fit);
    }

    internal static long EstimateWorkUnits(
        int observationCount,
        DescriptiveStatisticSelection effectiveSelection,
        bool includeEnergy,
        bool adaptAuthoritativeRms)
    {
        if (observationCount <= 0
            || (effectiveSelection & ~(DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue)) != 0)
        {
            return long.MaxValue;
        }

        bool needsExtrema = HasAny(effectiveSelection,
            DescriptiveStatisticSelection.Minimum | DescriptiveStatisticSelection.Maximum | DescriptiveStatisticSelection.Range);
        bool needsCentralMoment = IsSelected(effectiveSelection, DescriptiveStatisticSelection.PopulationVariance)
            || IsSelected(effectiveSelection, DescriptiveStatisticSelection.PopulationStandardDeviation)
            || (observationCount > 1 && HasAny(effectiveSelection,
                DescriptiveStatisticSelection.SampleVariance | DescriptiveStatisticSelection.SampleStandardDeviation));
        bool needsMean = IsSelected(effectiveSelection, DescriptiveStatisticSelection.Mean);
        bool needsRms = IsSelected(effectiveSelection, DescriptiveStatisticSelection.RootMeanSquare);
        bool needsMad = IsSelected(effectiveSelection, DescriptiveStatisticSelection.MeanAbsoluteDeviation);
        bool needsNetChange = IsSelected(effectiveSelection, DescriptiveStatisticSelection.NetChange);
        bool needsMae = IsSelected(effectiveSelection, DescriptiveStatisticSelection.MeanAbsoluteValue);
        bool hasAggregatePass = needsMean || needsCentralMoment || needsRms || needsMad || needsMae;
        long statisticsWork = SaturatingAdd(
            DescriptiveStatisticsAnalyzer.EstimateWorkUnits(
                observationCount,
                needsExtrema,
                hasAggregatePass,
                needsMad,
                needsNetChange),
            DescriptiveStatisticsAnalyzer.EstimateMeanAbsoluteValueWorkUnits(observationCount, needsMae));

        long work = SaturatingAdd(statisticsWork, includeEnergy ? observationCount : 0);
        work = SaturatingAdd(work, includeEnergy ? 1 : 0);
        work = SaturatingAdd(work, 3);
        return SaturatingAdd(work, adaptAuthoritativeRms ? 1 : 0);
    }

    internal static long EstimateAdditionalMemoryBytes(
        DescriptiveStatisticSelection effectiveSelection,
        int observationCount,
        bool includeEnergy,
        int valueUnitLength,
        int fitWarningCount = 0)
    {
        if (observationCount <= 0
            || valueUnitLength < 0
            || fitWarningCount < 0
            || (effectiveSelection & ~(DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue)) != 0)
        {
            return long.MaxValue;
        }

        bool includeRange = IsSelected(effectiveSelection, DescriptiveStatisticSelection.Range);
        bool includeNetChange = IsSelected(effectiveSelection, DescriptiveStatisticSelection.NetChange);
        long statisticsMemory = DescriptiveStatisticsAnalyzer.EstimateAdditionalMemoryBytes(
            effectiveSelection,
            observationCount,
            includeRange,
            includeNetChange);
        long estimate = SaturatingAdd(statisticsMemory, FixedAdditionalMemoryBytes);
        if (includeEnergy)
        {
            estimate = SaturatingAdd(estimate, FixedBinary64Math.MomentLimbCount * BytesPerLimb);
            estimate = SaturatingAdd(estimate, 816);
        }

        long warningReferenceCount = SaturatingAdd(fitWarningCount, 2);
        estimate = SaturatingAdd(estimate, SaturatingMultiply(
            SaturatingMultiply(2, warningReferenceCount),
            IntPtr.Size));
        long energyUnitLength = SaturatingAdd(SaturatingMultiply(2, valueUnitLength), 1);
        return SaturatingAdd(estimate, SaturatingAdd(32, SaturatingMultiply(2, energyUnitLength)));
    }

    private NumericResult<ResidualDescription> DescribeCore(
        SampledSeries residuals,
        ResidualDescriptionOptions options,
        NumericContext context,
        HarmonicFitResult? fit)
    {
        ImmutableArray<NumericWarning> fitWarnings = fit is null || fit.Diagnostics.Warnings.IsDefault
            ? ImmutableArray<NumericWarning>.Empty
            : fit.Diagnostics.Warnings;
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial preflight");
        if (initialCheck is not null)
        {
            return Fail(initialCheck, fitWarnings);
        }

        int observationCount = residuals.Count;
        bool fitOverload = fit is not null;
        bool rmsSelected = IsSelected(options.Statistics.Metrics, DescriptiveStatisticSelection.RootMeanSquare);
        if (fit is not null && !HasValidFitResidualAlignment(fit))
        {
            return NumericResult<ResidualDescription>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "The harmonic fit residual series is inconsistent with its fitted sample and interval metadata.",
                fitWarnings);
        }

        if (fit is not null
            && rmsSelected
            && (!double.IsFinite(fit.ResidualRootMeanSquare) || fit.ResidualRootMeanSquare < 0))
        {
            return NumericalFailure("The authoritative harmonic-fit residual RMS is not finite and nonnegative.", fitWarnings);
        }

        if (fit is not null && fitWarnings.Length > (long)fit.Components.Length + 2)
        {
            return NumericalFailure("The harmonic-fit warning count exceeds the T2 warning contract.", fitWarnings);
        }

        bool adaptAuthoritativeRms = fitOverload && rmsSelected;
        DescriptiveStatisticSelection effectiveSelection = options.Statistics.Metrics;
        if (fitOverload)
        {
            effectiveSelection &= ~DescriptiveStatisticSelection.RootMeanSquare;
        }

        DescriptiveStatisticsOptions effectiveOptions = fitOverload && rmsSelected
            ? new DescriptiveStatisticsOptions(effectiveSelection)
            : options.Statistics;
        long statisticsWorkUnits = EstimateStatisticsWorkUnits(observationCount, effectiveSelection);
        long estimatedWorkUnits = EstimateWorkUnits(
            observationCount,
            effectiveSelection,
            options.IncludeEnergy,
            adaptAuthoritativeRms);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(
            effectiveSelection,
            observationCount,
            options.IncludeEnergy,
            residuals.ValueUnit.Length,
            fitWarnings.Length);
        long statisticsMemoryBytes = DescriptiveStatisticsAnalyzer.EstimateAdditionalMemoryBytes(
            effectiveSelection,
            observationCount,
            IsSelected(effectiveSelection, DescriptiveStatisticSelection.Range),
            IsSelected(effectiveSelection, DescriptiveStatisticSelection.NetChange));
        long memoryBudgetBytes = BudgetBytes(context.Budget);
        long minimumOuterMemoryMegabytes = MinimumOuterMemoryMegabytes(
            estimatedAdditionalMemoryBytes,
            statisticsMemoryBytes);
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return ResourceBudgetFailure(
                estimatedWorkUnits,
                estimatedAdditionalMemoryBytes,
                estimatedAdditionalMemoryBytes > memoryBudgetBytes ? minimumOuterMemoryMegabytes : null,
                fitWarnings);
        }

        if (context.Budget.MaxMemoryMegabytes < minimumOuterMemoryMegabytes)
        {
            return ResourceBudgetFailure(estimatedWorkUnits, estimatedAdditionalMemoryBytes, minimumOuterMemoryMegabytes, fitWarnings);
        }

        NumericResult<bool>? preflightCheck = CheckExecution(context, stopwatch, "resource preflight completion");
        if (preflightCheck is not null)
        {
            return Fail(preflightCheck, fitWarnings);
        }

        NumericResult<NestedStatisticsContext> nestedContext = CreateNestedStatisticsContext(
            context,
            stopwatch,
            estimatedAdditionalMemoryBytes,
            statisticsMemoryBytes,
            statisticsWorkUnits,
            "nested descriptive statistics");
        if (!nestedContext.IsSuccess)
        {
            return NumericResult<ResidualDescription>.Failure(
                nestedContext.ErrorCode,
                nestedContext.ErrorMessage,
                CombineWarnings(fitWarnings, nestedContext.Warnings));
        }

        NumericResult<bool>? beforeStatistics = CheckExecution(context, stopwatch, "before nested descriptive statistics");
        if (beforeStatistics is not null)
        {
            return Fail(beforeStatistics, fitWarnings);
        }

        DescriptiveStatisticsAnalyzer statisticsAnalyzer = new(
            phase => _checkpointObserver?.Invoke(phase),
            phase =>
            {
                TimeSpan elapsed = ReadElapsed(stopwatch, phase);
                return elapsed >= nestedContext.Value.ElapsedOrigin
                    ? elapsed - nestedContext.Value.ElapsedOrigin
                    : TimeSpan.Zero;
            });
        NumericResult<DescriptiveStatisticsResult> statisticsResult = statisticsAnalyzer.Analyze(
            residuals,
            effectiveOptions,
            nestedContext.Value.Context);
        if (!statisticsResult.IsSuccess)
        {
            return NumericResult<ResidualDescription>.Failure(
                statisticsResult.ErrorCode,
                statisticsResult.ErrorMessage,
                CombineWarnings(fitWarnings, statisticsResult.Warnings));
        }

        NumericResult<bool>? afterStatistics = CheckExecution(context, stopwatch, "after nested descriptive statistics");
        if (afterStatistics is not null)
        {
            return Fail(afterStatistics, CombineWarnings(fitWarnings, statisticsResult.Warnings));
        }

        DescriptiveStatisticsResult statistics = statisticsResult.Value;
        if (adaptAuthoritativeRms)
        {
            statistics = CopyStatisticsWithRms(
                statistics,
                options.Statistics,
                AnalysisMetric.Available(fit!.ResidualRootMeanSquare));
        }

        int fitWarningCount = fitWarnings.Length;
        ImmutableArray<NumericWarning>.Builder warningBuilder = ImmutableArray.CreateBuilder<NumericWarning>(
            fitWarningCount + statisticsResult.Warnings.Length + 1);
        if (fitWarningCount > 0)
        {
            warningBuilder.AddRange(fitWarnings);
        }

        warningBuilder.AddRange(statisticsResult.Warnings);

        AnalysisMetric energy = default;
        bool energyUnderflow = false;
        if (options.IncludeEnergy)
        {
            NumericResult<bool>? energyStart = CheckExecution(context, stopwatch, "exact residual-energy accumulation");
            if (energyStart is not null)
            {
                return Fail(energyStart, warningBuilder);
            }

            ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];
            for (int i = 0; i < observationCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact residual-energy accumulation");
                if (failure is not null)
                {
                return Fail(failure, warningBuilder);
                }

                double value = residuals[i];
                if (!double.IsFinite(value))
                {
                    return NumericResult<ResidualDescription>.Failure(
                        AnalysisErrorCodes.NonFiniteInput,
                        $"Residual energy requires finite observations; sample {i} is not finite.",
                        warningBuilder);
                }

                if (!FixedBinary64Math.TryAddSquare(sumSquares, value))
                {
                    return NumericalFailure("The exact residual-energy sum exceeded its proven fixed-width capacity.", warningBuilder);
                }
            }

            NumericResult<bool>? energyConversionCheck = CheckExecution(context, stopwatch, "residual-energy conversion");
            if (energyConversionCheck is not null)
            {
                return Fail(energyConversionCheck, warningBuilder);
            }

            if (!TryConvertEnergy(sumSquares, out energy, out energyUnderflow))
            {
                return NumericalFailure("Residual energy overflowed finite binary64 representation or exact conversion failed.", warningBuilder);
            }
        }

        if (energyUnderflow)
        {
            warningBuilder.Add(new NumericWarning(
                AnalysisWarningCodes.NonzeroUnderflow,
                "The selected nonzero residual energy rounded to +0."));
        }

        ImmutableArray<NumericWarning> warnings = warningBuilder.ToImmutable();
        string energyUnit = $"{residuals.ValueUnit}^2";
        ResidualDescriptionDiagnostics diagnostics = new(
            Descriptor,
            observationCount,
            residuals.Axis.Kind,
            residuals.ValueUnit,
            energyUnit,
            options.IncludeEnergy,
            fitOverload,
            fit?.Diagnostics,
            statisticsWorkUnits,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes);
        ResidualDescription description = new(options, statistics, energy, diagnostics);
        NumericResult<ResidualDescription> result = NumericResult<ResidualDescription>.Success(description, warnings);
        NumericResult<bool>? publicationCheck = CheckExecution(context, stopwatch, "final publication");
        return publicationCheck is null ? result : Fail(publicationCheck, warnings);
    }

    private NumericResult<NestedStatisticsContext> CreateNestedStatisticsContext(
        NumericContext outerContext,
        Stopwatch stopwatch,
        long aggregateMemoryEstimate,
        long statisticsMemoryEstimate,
        long statisticsWorkEstimate,
        string phase)
    {
        NumericResult<bool>? executionFailure = CheckExecution(outerContext, stopwatch, $"{phase} resource reservation");
        if (executionFailure is not null)
        {
            return NumericResult<NestedStatisticsContext>.Failure(executionFailure.ErrorCode, executionFailure.ErrorMessage, executionFailure.Warnings);
        }

        if (statisticsWorkEstimate > int.MaxValue)
        {
            return NumericResult<NestedStatisticsContext>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"The required nested descriptive-statistics work {statisticsWorkEstimate} cannot be represented by Core's integer iteration budget.");
        }

        long retainedEstimate = aggregateMemoryEstimate - statisticsMemoryEstimate;
        long availableStatisticsBytes = BudgetBytes(outerContext.Budget) - retainedEstimate;
        long nestedMemoryMegabytes = availableStatisticsBytes / Megabyte;
        if (nestedMemoryMegabytes <= 0 || nestedMemoryMegabytes > int.MaxValue)
        {
            long minimumOuterMemoryMegabytes = MinimumOuterMemoryMegabytes(aggregateMemoryEstimate, statisticsMemoryEstimate);
            return NumericResult<NestedStatisticsContext>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"The remaining outer memory reservation cannot express a valid nested T5.1 budget during {phase}; configure at least {minimumOuterMemoryMegabytes} MiB for this operation.");
        }

        TimeSpan elapsedOrigin = ReadElapsed(stopwatch, $"{phase} elapsed-time origin");
        TimeSpan? remainingTime = null;
        if (outerContext.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan remaining = outerContext.Budget.MaxWallClockTime.Value - elapsedOrigin;
            if (remaining <= TimeSpan.Zero)
            {
                return NumericResult<NestedStatisticsContext>.Failure(
                    AnalysisErrorCodes.TimeBudgetExceeded,
                    $"The operation wall-clock budget expired before {phase}.");
            }

            remainingTime = remaining;
        }

        NumericBudget nestedBudget = new(
            (int)statisticsWorkEstimate,
            (int)nestedMemoryMegabytes,
            remainingTime);
        NumericContext nestedContext = new(
            outerContext.Seed,
            outerContext.RelativeTolerance,
            outerContext.AbsoluteTolerance,
            nestedBudget,
            outerContext.MissingValuePolicy,
            outerContext.InfiniteValuePolicy,
            outerContext.CancellationToken);
        return NumericResult<NestedStatisticsContext>.Success(new NestedStatisticsContext(nestedContext, elapsedOrigin));
    }

    private readonly record struct NestedStatisticsContext(NumericContext Context, TimeSpan ElapsedOrigin);

    private static long EstimateStatisticsWorkUnits(int observationCount, DescriptiveStatisticSelection metrics)
    {
        bool needsExtrema = HasAny(metrics,
            DescriptiveStatisticSelection.Minimum | DescriptiveStatisticSelection.Maximum | DescriptiveStatisticSelection.Range);
        bool needsCentralMoment = IsSelected(metrics, DescriptiveStatisticSelection.PopulationVariance)
            || IsSelected(metrics, DescriptiveStatisticSelection.PopulationStandardDeviation)
            || (observationCount > 1 && HasAny(metrics,
                DescriptiveStatisticSelection.SampleVariance | DescriptiveStatisticSelection.SampleStandardDeviation));
        bool needsAggregate = IsSelected(metrics, DescriptiveStatisticSelection.Mean)
            || needsCentralMoment
            || IsSelected(metrics, DescriptiveStatisticSelection.RootMeanSquare)
            || IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteDeviation)
            || IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteValue);
        return SaturatingAdd(
            DescriptiveStatisticsAnalyzer.EstimateWorkUnits(
                observationCount,
                needsExtrema,
                needsAggregate,
                IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteDeviation),
                IsSelected(metrics, DescriptiveStatisticSelection.NetChange)),
            DescriptiveStatisticsAnalyzer.EstimateMeanAbsoluteValueWorkUnits(
                observationCount,
                IsSelected(metrics, DescriptiveStatisticSelection.MeanAbsoluteValue)));
    }

    private static bool TryConvertEnergy(
        ReadOnlySpan<ulong> sumSquares,
        out AnalysisMetric energy,
        out bool nonzeroUnderflow)
    {
        energy = default;
        nonzeroUnderflow = false;
        if (FixedBinary64Math.IsZero(sumSquares))
        {
            energy = AnalysisMetric.Available(0);
            return true;
        }

        Span<ulong> denominator = stackalloc ulong[FixedBinary64Math.SumLimbCount];
        denominator.Clear();
        denominator[2_148 / 64] = 1UL << (2_148 % 64);
        Span<ulong> conversionWorkspace = stackalloc ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        if (!FixedBinary64Math.TryRoundSignedRationalToDouble(
                sumSquares,
                sign: 1,
                denominator,
                conversionWorkspace,
                out double value,
                out nonzeroUnderflow))
        {
            return false;
        }

        energy = AnalysisMetric.Available(value);
        return true;
    }

    private static DescriptiveStatisticsResult CopyStatisticsWithRms(
        DescriptiveStatisticsResult source,
        DescriptiveStatisticsOptions options,
        AnalysisMetric authoritativeRms)
    {
        return new DescriptiveStatisticsResult(
            source.ObservationCount,
            source.InputAxisKind,
            source.ValueUnit,
            options,
            source.AlgorithmDescriptor,
            source.EstimatedWorkUnits,
            source.EstimatedAdditionalMemoryBytes,
            source.Minimum,
            source.Maximum,
            source.Range,
            source.Mean,
            source.PopulationVariance,
            source.SampleVariance,
            source.PopulationStandardDeviation,
            source.SampleStandardDeviation,
            authoritativeRms,
            source.MeanAbsoluteDeviation,
            source.NetChange,
            source.MeanAbsoluteValue);
    }

    private static bool HasValidFitResidualAlignment(HarmonicFitResult fit)
    {
        SampledSeries residuals = fit.ResidualSeries;
        SampledSeries reconstructed = fit.ReconstructedSeries;
        HarmonicFitDiagnostics diagnostics = fit.Diagnostics;
        return residuals.Count > 0
            && residuals.Count == reconstructed.Count
            && residuals.Count == diagnostics.SampleCount
            && residuals.Axis.TryGetUniformSampleInterval(out double interval, out string? intervalUnit)
            && double.IsFinite(interval)
            && interval > 0
            && double.IsFinite(diagnostics.SampleInterval)
            && diagnostics.SampleInterval > 0
            && !string.IsNullOrWhiteSpace(diagnostics.SampleIntervalUnit)
            && interval == diagnostics.SampleInterval
            && string.Equals(intervalUnit, diagnostics.SampleIntervalUnit, StringComparison.Ordinal)
            && residuals.Axis.Kind == reconstructed.Axis.Kind
            && string.Equals(residuals.ValueUnit, reconstructed.ValueUnit, StringComparison.Ordinal);
    }

    private static long MinimumOuterMemoryMegabytes(long aggregateMemoryEstimate, long nestedMemoryEstimate)
    {
        if (aggregateMemoryEstimate <= 0 || nestedMemoryEstimate <= 0 || nestedMemoryEstimate > aggregateMemoryEstimate)
        {
            return long.MaxValue;
        }

        long retainedEstimate = aggregateMemoryEstimate - nestedMemoryEstimate;
        long nestedMinimumMegabytes = CeilingDivide(nestedMemoryEstimate, Megabyte);
        long requiredBytes = SaturatingAdd(retainedEstimate, SaturatingMultiply(nestedMinimumMegabytes, Megabyte));
        return CeilingDivide(requiredBytes, Megabyte);
    }

    private static long BudgetBytes(NumericBudget budget)
    {
        return (long)budget.MaxMemoryMegabytes * Megabyte;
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

        if (context.Budget.MaxWallClockTime.HasValue
            && ReadElapsed(stopwatch, phase) >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                AnalysisErrorCodes.TimeBudgetExceeded,
                $"The configured wall-clock budget was exceeded during {phase}.");
        }

        return null;
    }

    private TimeSpan ReadElapsed(Stopwatch stopwatch, string phase)
    {
        return _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
    }

    private static bool IsSelected(DescriptiveStatisticSelection metrics, DescriptiveStatisticSelection metric)
    {
        return (metrics & metric) != 0;
    }

    private static bool HasAny(DescriptiveStatisticSelection metrics, DescriptiveStatisticSelection selected)
    {
        return (metrics & selected) != 0;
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

    private static long CeilingDivide(long value, long divisor)
    {
        return value / divisor + (value % divisor == 0 ? 0 : 1);
    }

    private static NumericResult<ResidualDescription> ResourceBudgetFailure(
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes,
        long? minimumOuterMemoryMegabytes,
        IEnumerable<NumericWarning>? warnings = null)
    {
        string minimumMessage = minimumOuterMemoryMegabytes.HasValue
            ? $" At least {minimumOuterMemoryMegabytes.Value} MiB is required for the nested T5.1 memory reservation."
            : string.Empty;
        return NumericResult<ResidualDescription>.Failure(
            AnalysisErrorCodes.ResourceBudgetExceeded,
            $"Residual description requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.{minimumMessage}",
            warnings);
    }

    private static NumericResult<ResidualDescription> NumericalFailure(
        string message,
        IEnumerable<NumericWarning>? warnings = null)
    {
        return NumericResult<ResidualDescription>.Failure(AnalysisErrorCodes.NumericalFailure, message, warnings);
    }

    private static NumericResult<ResidualDescription> Fail(
        NumericResult<bool> failure,
        IEnumerable<NumericWarning>? precedingWarnings = null)
    {
        IEnumerable<NumericWarning> warnings = precedingWarnings is null
            ? failure.Warnings
            : CombineWarnings(precedingWarnings, failure.Warnings);
        return NumericResult<ResidualDescription>.Failure(failure.ErrorCode, failure.ErrorMessage, warnings);
    }

    private static ImmutableArray<NumericWarning> CombineWarnings(
        IEnumerable<NumericWarning> first,
        IEnumerable<NumericWarning> second)
    {
        ImmutableArray<NumericWarning>.Builder builder = ImmutableArray.CreateBuilder<NumericWarning>();
        builder.AddRange(first);
        builder.AddRange(second);
        return builder.ToImmutable();
    }

}
