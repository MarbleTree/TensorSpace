using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

public sealed class TrendAnalyzer
{
    private static readonly HarmonicFitOptions LinearTrendFitOptions = new(
        Array.Empty<double>(),
        includeLinearTrend: true);

    private static readonly AlgorithmDescriptor GlobalDescriptor = new(
        "tensorspace.signal.analysis.trends.global-linear",
        new Version(1, 0, 0),
        AlgorithmCapability.Fit,
        "Whole-record centered linear regression on finite uniformly sampled observations",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private static readonly AlgorithmDescriptor TrailingDescriptor = new(
        "tensorspace.signal.analysis.trends.trailing-linear",
        new Version(1, 0, 0),
        AlgorithmCapability.Fit,
        "Complete trailing-window centered linear regression on finite uniformly sampled observations",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public TrendAnalyzer()
    {
    }

    internal TrendAnalyzer(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public static AlgorithmDescriptor GlobalAlgorithmDescriptor => GlobalDescriptor;

    public static AlgorithmDescriptor TrailingAlgorithmDescriptor => TrailingDescriptor;

    public NumericResult<LinearTrendResult> AnalyzeGlobal(
        SampledSeries input,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "global preflight");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        if (!TryGetSampling(input, out double sampleInterval, out string? sampleIntervalUnit))
        {
            return NumericResult<LinearTrendResult>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "Global trends require a uniform axis with a positive finite sample interval and explicit unit.");
        }

        int observationCount = input.Count;
        if (observationCount < 2)
        {
            return NumericResult<LinearTrendResult>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                "Global linear trends require at least two observations.");
        }

        long estimatedWorkUnits = TrendResourceEstimator.EstimateGlobalWork(observationCount);
        long estimatedAdditionalMemoryBytes = TrendResourceEstimator.EstimateGlobalMemory(
            observationCount,
            input.ValueUnit.Length,
            sampleIntervalUnit!.Length);
        long t2MemoryBytes = TrendResourceEstimator.EstimateT2Memory(observationCount);
        long minimumOuterMemoryMegabytes = TrendResourceEstimator.MinimumOuterMemoryMegabytes(
            estimatedAdditionalMemoryBytes,
            t2MemoryBytes);
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > BudgetBytes(context.Budget)
            || context.Budget.MaxMemoryMegabytes < minimumOuterMemoryMegabytes)
        {
            return NumericResult<LinearTrendResult>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Global trend analysis requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, and at least {minimumOuterMemoryMegabytes} MiB configured memory to reserve the nested T2 fit; the configured work or memory budget is insufficient.");
        }

        executionFailure = CheckExecution(context, stopwatch, "global resource preflight completion");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        for (int i = 0; i < observationCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "global finite-input validation");
            if (executionFailure is not null)
            {
                return Fail<LinearTrendResult>(executionFailure);
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<LinearTrendResult>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Global trend analysis requires finite observations; sample {i} is not finite.");
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "global validation completion");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        executionFailure = CheckExecution(context, stopwatch, "global workspace allocation");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        TrendArithmeticWorkspace workspace = new();
        TrendWarningAccumulator warnings = new();
        NumericResult<NumericContext> nestedContext = CreateNestedFitContext(
            context,
            stopwatch,
            estimatedAdditionalMemoryBytes,
            t2MemoryBytes,
            observationCount,
            "global T2 fit");
        if (!nestedContext.IsSuccess)
        {
            return Failure<LinearTrendResult>(nestedContext, warnings);
        }

        TimeSpan currentFitStart = TimeSpan.Zero;
        HarmonicRegressor regressor = CreateRegressor(stopwatch, () => currentFitStart);
        executionFailure = CheckExecution(context, stopwatch, "before global T2 fit");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        currentFitStart = ReadElapsed(stopwatch, "global T2 fit start");
        NumericResult<HarmonicFitResult> fit = regressor.Fit(input, LinearTrendFitOptions, nestedContext.Value);
        if (!fit.IsSuccess)
        {
            return NumericResult<LinearTrendResult>.Failure(fit.ErrorCode, fit.ErrorMessage, fit.Warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "after global T2 fit");
        if (executionFailure is not null)
        {
            return Fail<LinearTrendResult>(executionFailure);
        }

        if (!AddWarnings(warnings, fit.Warnings, warningIndex: null))
        {
            return NumericalFailure<LinearTrendResult>("The bounded trend-warning aggregation capacity was exceeded.", warnings);
        }

        HarmonicFitResult fitResult = fit.Value;
        if (!fitResult.LinearTrendSlopePerSample.HasValue)
        {
            return NumericalFailure<LinearTrendResult>("The reused T2 linear-trend fit did not return its required sample slope.", warnings);
        }

        double regressionSlopePerSample = fitResult.LinearTrendSlopePerSample.Value;
        double regressionSlopePerInterval = regressionSlopePerSample / sampleInterval;
        if (!double.IsFinite(regressionSlopePerInterval))
        {
            return NumericalFailure<LinearTrendResult>("The regression slope per declared sample interval is not representable as a finite double.", warnings);
        }

        if (regressionSlopePerSample != 0 && regressionSlopePerInterval == 0
            && !warnings.TryAdd(
                AnalysisWarningCodes.NonzeroUnderflow,
                "The nonzero regression slope per declared sample interval rounded to signed zero.",
                warningIndex: null))
        {
            return NumericalFailure<LinearTrendResult>("The bounded trend-warning aggregation capacity was exceeded.", warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "global endpoint arithmetic");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        if (!TryComputeEndpointMetrics(
                input,
                sampleInterval,
                workspace,
                out double endpointNetChange,
                out double endpointSlopePerSample,
                out double endpointSlopePerInterval,
                out int endpointUnderflowCount,
                out string? firstEndpointUnderflowMetric))
        {
            return NumericalFailure<LinearTrendResult>("A required exact endpoint metric overflowed finite binary64 representation.", warnings);
        }

        if (endpointUnderflowCount > 0
            && !warnings.TryAdd(
                AnalysisWarningCodes.NonzeroUnderflow,
                $"{endpointUnderflowCount} nonzero endpoint metric(s) rounded to signed zero; first affected metric is {firstEndpointUnderflowMetric}.",
                warningIndex: null,
                occurrenceCount: endpointUnderflowCount))
        {
            return NumericalFailure<LinearTrendResult>("The bounded trend-warning aggregation capacity was exceeded.", warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "global source and residual metric allocation");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        workspace.ResetR2();
        for (int i = 0; i < observationCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "global exact source-moment pass");
            if (executionFailure is not null)
            {
                return Failure<LinearTrendResult>(executionFailure, warnings);
            }

            if (!workspace.SourceSum.TryAdd(input[i])
                || !FixedBinary64Math.TryAddSquare(workspace.SourceSquares, input[i]))
            {
                return NumericalFailure<LinearTrendResult>("The exact source moment exceeded its proven fixed-width capacity.", warnings);
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "global source-moment pass completion");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        for (int i = 0; i < observationCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "global exact residual-norm pass");
            if (executionFailure is not null)
            {
                return Failure<LinearTrendResult>(executionFailure, warnings);
            }

            double residual = fitResult.ResidualSeries[i];
            if (!double.IsFinite(residual) || !FixedBinary64Math.TryAddSquare(workspace.ResidualSquares, residual))
            {
                return NumericalFailure<LinearTrendResult>("The exact squared norm of the returned T2 residuals exceeded its proven fixed-width capacity.", warnings);
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "global residual-norm pass completion");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "global R-squared rational conversion");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        if (!TrendR2Calculator.TryEvaluate(
                observationCount,
                workspace.SourceSum.Magnitude,
                workspace.SourceSum.Sign,
                workspace.SourceSquares,
                workspace.ResidualSquares,
                workspace.CentralProduct,
                workspace.CentralMoment,
                workspace.ScaledResidualSquares,
                workspace.R2Numerator,
                workspace.RationalConversionWorkspace,
                out AnalysisMetric coefficientOfDetermination,
                out int exactRSquaredNumeratorSign,
                out bool rSquaredNonzeroUnderflow))
        {
            return NumericalFailure<LinearTrendResult>("Exact R-squared arithmetic or its correctly rounded conversion failed.", warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "global R-squared conversion completion");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        if (exactRSquaredNumeratorSign < 0
            && !warnings.TryAdd(
                AnalysisWarningCodes.RSquaredBelowZero,
                "The exact R-squared numerator is negative; the value is retained without clamping.",
                warningIndex: null))
        {
            return NumericalFailure<LinearTrendResult>("The bounded trend-warning aggregation capacity was exceeded.", warnings);
        }

        if (rSquaredNonzeroUnderflow
            && !warnings.TryAdd(
                AnalysisWarningCodes.NonzeroUnderflow,
                "The nonzero exact R-squared value rounded to signed zero.",
                warningIndex: null))
        {
            return NumericalFailure<LinearTrendResult>("The bounded trend-warning aggregation capacity was exceeded.", warnings);
        }

        executionFailure = CheckExecution(context, stopwatch, "global typed-result construction");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        TrendFitDiagnostics fitDiagnostics = CopyFitDiagnostics(fitResult.Diagnostics);
        LinearTrendResult result = new(
            observationCount,
            input.ValueUnit,
            sampleIntervalUnit!,
            sampleInterval,
            (observationCount - 1) / 2d,
            endpointNetChange,
            endpointSlopePerSample,
            endpointSlopePerInterval,
            fitResult.InterceptAtCenter,
            regressionSlopePerSample,
            regressionSlopePerInterval,
            fitResult.ResidualRootMeanSquare,
            coefficientOfDetermination,
            fitDiagnostics,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes);

        NumericResult<LinearTrendResult> success = NumericResult<LinearTrendResult>.Success(
            result,
            warnings.ToImmutableArray());
        executionFailure = CheckExecution(context, stopwatch, "global final publication");
        if (executionFailure is not null)
        {
            return Failure<LinearTrendResult>(executionFailure, warnings);
        }

        return success;
    }

    public NumericResult<RollingTrendResult> AnalyzeTrailing(
        SampledSeries input,
        TrailingTrendOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "trailing preflight");
        if (executionFailure is not null)
        {
            return Fail<RollingTrendResult>(executionFailure);
        }

        if (!TryGetSampling(input, out double sampleInterval, out string? sampleIntervalUnit))
        {
            return NumericResult<RollingTrendResult>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "Trailing trends require a uniform axis with a positive finite sample interval and explicit unit.");
        }

        int observationCount = input.Count;
        if (observationCount < 2)
        {
            return NumericResult<RollingTrendResult>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                "Trailing linear trends require at least two observations.");
        }

        int windowLength = options.WindowLength;
        if (windowLength > observationCount)
        {
            return NumericResult<RollingTrendResult>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                $"Trailing window length {windowLength} exceeds the {observationCount} available observations.");
        }

        int outputCount = observationCount - windowLength + 1;
        int summarySizeBytes = TrendResourceEstimator.TrendWindowSummarySizeBytes;
        long estimatedWorkUnits = TrendResourceEstimator.EstimateTrailingWork(observationCount, windowLength);
        long estimatedAdditionalMemoryBytes = TrendResourceEstimator.EstimateTrailingMemory(
            observationCount,
            windowLength,
            summarySizeBytes,
            input.ValueUnit.Length,
            sampleIntervalUnit!.Length);
        long t2MemoryBytes = TrendResourceEstimator.EstimateT2Memory(windowLength);
        long minimumOuterMemoryMegabytes = TrendResourceEstimator.MinimumOuterMemoryMegabytes(
            estimatedAdditionalMemoryBytes,
            t2MemoryBytes);
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > BudgetBytes(context.Budget)
            || context.Budget.MaxMemoryMegabytes < minimumOuterMemoryMegabytes)
        {
            return NumericResult<RollingTrendResult>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Trailing trend analysis requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, and at least {minimumOuterMemoryMegabytes} MiB configured memory to reserve the nested T2 fit; the configured work or memory budget is insufficient.");
        }

        executionFailure = CheckExecution(context, stopwatch, "trailing resource preflight completion");
        if (executionFailure is not null)
        {
            return Fail<RollingTrendResult>(executionFailure);
        }

        for (int i = 0; i < observationCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "trailing finite-input validation");
            if (executionFailure is not null)
            {
                return Fail<RollingTrendResult>(executionFailure);
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<RollingTrendResult>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Trailing trend analysis requires finite observations; sample {i} is not finite.");
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "trailing validation completion");
        if (executionFailure is not null)
        {
            return Fail<RollingTrendResult>(executionFailure);
        }

        executionFailure = CheckExecution(context, stopwatch, "trailing workspace allocation");
        if (executionFailure is not null)
        {
            return Fail<RollingTrendResult>(executionFailure);
        }

        double[] windowBuffer = new double[windowLength];
        TrendWindowSummary[] summaryBuffer = new TrendWindowSummary[outputCount];
        TrendArithmeticWorkspace workspace = new();
        TrendWarningAccumulator warnings = new();
        TimeSpan currentFitStart = TimeSpan.Zero;
        HarmonicRegressor regressor = CreateRegressor(stopwatch, () => currentFitStart);

        for (int outputIndex = 0; outputIndex < outputCount; outputIndex++)
        {
            executionFailure = CheckExecution(context, stopwatch, "before trailing window copy");
            if (executionFailure is not null)
            {
                return Failure<RollingTrendResult>(executionFailure, warnings);
            }

            NumericResult<bool>? copyFailure = CopyWindow(
                input,
                outputIndex,
                windowBuffer,
                context,
                stopwatch);
            if (copyFailure is not null)
            {
                return Failure<RollingTrendResult>(copyFailure, warnings);
            }

            executionFailure = CheckExecution(context, stopwatch, "immutable trailing-window construction");
            if (executionFailure is not null)
            {
                return Failure<RollingTrendResult>(executionFailure, warnings);
            }

            SampledSeries windowSeries = new(
                windowBuffer,
                TimeAxis.CreateUniform(windowLength, sampleInterval, sampleIntervalUnit!),
                input.ValueUnit);
            executionFailure = CheckExecution(context, stopwatch, "immutable trailing-window validation completion");
            if (executionFailure is not null)
            {
                return Failure<RollingTrendResult>(executionFailure, warnings);
            }

            NumericResult<NumericContext> nestedContext = CreateNestedFitContext(
                context,
                stopwatch,
                estimatedAdditionalMemoryBytes,
                t2MemoryBytes,
                windowLength,
                $"trailing window {outputIndex} T2 fit");
            if (!nestedContext.IsSuccess)
            {
                return Failure<RollingTrendResult>(nestedContext, warnings);
            }

            executionFailure = CheckExecution(context, stopwatch, $"before T2 fit for trailing window {outputIndex}");
            if (executionFailure is not null)
            {
                return Failure<RollingTrendResult>(executionFailure, warnings);
            }

            currentFitStart = ReadElapsed(stopwatch, $"T2 fit start for trailing window {outputIndex}");
            NumericResult<TrendWindowSummary> summary = AnalyzeWindow(
                windowSeries,
                outputIndex,
                sampleInterval,
                context,
                nestedContext.Value,
                stopwatch,
                regressor,
                workspace,
                warnings);
            if (!summary.IsSuccess)
            {
                return Failure<RollingTrendResult, TrendWindowSummary>(summary, warnings);
            }

            summaryBuffer[outputIndex] = summary.Value;
            executionFailure = CheckExecution(context, stopwatch, $"trailing summary construction for window {outputIndex}");
            if (executionFailure is not null)
            {
                return Failure<RollingTrendResult>(executionFailure, warnings);
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "trailing immutable publication");
        if (executionFailure is not null)
        {
            return Failure<RollingTrendResult>(executionFailure, warnings);
        }

        ImmutableArray<TrendWindowSummary> immutableWindows = ImmutableArray.CreateRange(summaryBuffer);
        executionFailure = CheckExecution(context, stopwatch, "trailing immutable publication completion");
        if (executionFailure is not null)
        {
            return Failure<RollingTrendResult>(executionFailure, warnings);
        }

        RollingTrendResult result = new(
            observationCount,
            windowLength,
            input.ValueUnit,
            sampleIntervalUnit!,
            sampleInterval,
            immutableWindows,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes);

        NumericResult<RollingTrendResult> success = NumericResult<RollingTrendResult>.Success(
            result,
            warnings.ToImmutableArray());
        executionFailure = CheckExecution(context, stopwatch, "trailing final publication");
        if (executionFailure is not null)
        {
            return Failure<RollingTrendResult>(executionFailure, warnings);
        }

        return success;
    }

    private NumericResult<TrendWindowSummary> AnalyzeWindow(
        SampledSeries windowSeries,
        int outputIndex,
        double sampleInterval,
        NumericContext outerContext,
        NumericContext nestedContext,
        Stopwatch stopwatch,
        HarmonicRegressor regressor,
        TrendArithmeticWorkspace workspace,
        TrendWarningAccumulator warnings)
    {
        int windowLength = windowSeries.Count;
        int inputEndpointIndex = outputIndex + windowLength - 1;
        NumericResult<bool>? executionFailure = CheckExecution(
            outerContext,
            stopwatch,
            $"before T2 fit for trailing window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        NumericResult<HarmonicFitResult> fit = regressor.Fit(windowSeries, LinearTrendFitOptions, nestedContext);
        if (!fit.IsSuccess)
        {
            if (!AddWarnings(warnings, fit.Warnings, outputIndex))
            {
                return NumericalFailure<TrendWindowSummary>("The bounded trend-warning aggregation capacity was exceeded.");
            }

            return NumericResult<TrendWindowSummary>.Failure(
                fit.ErrorCode,
                $"Trailing trend window {outputIndex} (input samples {outputIndex} through {inputEndpointIndex}) failed in the reused T2 fit: {fit.ErrorMessage}",
                warnings.ToImmutableArray());
        }

        executionFailure = CheckExecution(outerContext, stopwatch, $"after T2 fit for trailing window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        if (!AddWarnings(warnings, fit.Warnings, outputIndex))
        {
            return NumericalFailure<TrendWindowSummary>("The bounded trend-warning aggregation capacity was exceeded.");
        }

        HarmonicFitResult fitResult = fit.Value;
        if (!fitResult.LinearTrendSlopePerSample.HasValue)
        {
            return NumericalFailure<TrendWindowSummary>("The reused T2 window fit did not return its required sample slope.");
        }

        double regressionSlopePerSample = fitResult.LinearTrendSlopePerSample.Value;
        double regressionSlopePerInterval = regressionSlopePerSample / sampleInterval;
        if (!double.IsFinite(regressionSlopePerInterval))
        {
            return NumericalFailure<TrendWindowSummary>("The regression slope per declared sample interval is not representable as a finite double.");
        }

        if (regressionSlopePerSample != 0 && regressionSlopePerInterval == 0
            && !warnings.TryAdd(
                AnalysisWarningCodes.NonzeroUnderflow,
                "The nonzero regression slope per declared sample interval rounded to signed zero.",
                outputIndex))
        {
            return NumericalFailure<TrendWindowSummary>("The bounded trend-warning aggregation capacity was exceeded.");
        }

        workspace.ResetR2();
        for (int i = 0; i < windowLength; i++)
        {
            executionFailure = CheckExecution(outerContext, stopwatch, $"exact source moments for trailing window {outputIndex}");
            if (executionFailure is not null)
            {
                return Fail<TrendWindowSummary>(executionFailure);
            }

            double value = windowSeries[i];
            if (!workspace.SourceSum.TryAdd(value)
                || !FixedBinary64Math.TryAddSquare(workspace.SourceSquares, value))
            {
                return NumericalFailure<TrendWindowSummary>("The exact source moment exceeded its proven fixed-width capacity.");
            }
        }

        executionFailure = CheckExecution(outerContext, stopwatch, $"source-moment pass completion for trailing window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        for (int i = 0; i < windowLength; i++)
        {
            executionFailure = CheckExecution(outerContext, stopwatch, $"exact residual norm for trailing window {outputIndex}");
            if (executionFailure is not null)
            {
                return Fail<TrendWindowSummary>(executionFailure);
            }

            double residual = fitResult.ResidualSeries[i];
            if (!double.IsFinite(residual) || !FixedBinary64Math.TryAddSquare(workspace.ResidualSquares, residual))
            {
                return NumericalFailure<TrendWindowSummary>("The exact squared norm of the returned T2 residuals exceeded its proven fixed-width capacity.");
            }
        }

        executionFailure = CheckExecution(outerContext, stopwatch, $"R-squared conversion for trailing window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        if (!TrendR2Calculator.TryEvaluate(
                windowLength,
                workspace.SourceSum.Magnitude,
                workspace.SourceSum.Sign,
                workspace.SourceSquares,
                workspace.ResidualSquares,
                workspace.CentralProduct,
                workspace.CentralMoment,
                workspace.ScaledResidualSquares,
                workspace.R2Numerator,
                workspace.RationalConversionWorkspace,
                out AnalysisMetric coefficientOfDetermination,
                out int exactRSquaredNumeratorSign,
                out bool rSquaredNonzeroUnderflow))
        {
            return NumericalFailure<TrendWindowSummary>("Exact R-squared arithmetic or its correctly rounded conversion failed.");
        }

        executionFailure = CheckExecution(outerContext, stopwatch, $"R-squared conversion completion for trailing window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        if (exactRSquaredNumeratorSign < 0
            && !warnings.TryAdd(
                AnalysisWarningCodes.RSquaredBelowZero,
                "The exact R-squared numerator is negative; the value is retained without clamping.",
                outputIndex))
        {
            return NumericalFailure<TrendWindowSummary>("The bounded trend-warning aggregation capacity was exceeded.");
        }

        if (rSquaredNonzeroUnderflow
            && !warnings.TryAdd(
                AnalysisWarningCodes.NonzeroUnderflow,
                "The nonzero exact R-squared value rounded to signed zero.",
                outputIndex))
        {
            return NumericalFailure<TrendWindowSummary>("The bounded trend-warning aggregation capacity was exceeded.");
        }

        executionFailure = CheckExecution(outerContext, stopwatch, $"trend summary construction for window {outputIndex}");
        if (executionFailure is not null)
        {
            return Fail<TrendWindowSummary>(executionFailure);
        }

        TrendWindowSummary summary = new(
            outputIndex,
            outputIndex,
            inputEndpointIndex,
            outputIndex + ((windowLength - 1) / 2d),
            inputEndpointIndex,
            fitResult.InterceptAtCenter,
            regressionSlopePerSample,
            regressionSlopePerInterval,
            fitResult.ResidualRootMeanSquare,
            coefficientOfDetermination,
            CopyFitDiagnostics(fitResult.Diagnostics));

        return NumericResult<TrendWindowSummary>.Success(summary);
    }

    private NumericResult<bool>? CopyWindow(
        SampledSeries input,
        int outputIndex,
        double[] destination,
        NumericContext context,
        Stopwatch stopwatch)
    {
        for (int i = 0; i < destination.Length; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, $"trailing window copy {outputIndex}");
            if (failure is not null)
            {
                return failure;
            }

            destination[i] = input[outputIndex + i];
        }

        return CheckExecution(context, stopwatch, $"trailing window copy completion {outputIndex}");
    }

    private NumericResult<NumericContext> CreateNestedFitContext(
        NumericContext outerContext,
        Stopwatch stopwatch,
        long aggregateMemoryEstimate,
        long fitMemoryEstimate,
        int fitObservationCount,
        string phase)
    {
        NumericResult<bool>? executionFailure = CheckExecution(outerContext, stopwatch, $"{phase} resource reservation");
        if (executionFailure is not null)
        {
            return NumericResult<NumericContext>.Failure(executionFailure.ErrorCode, executionFailure.ErrorMessage, executionFailure.Warnings);
        }

        long fitWorkEstimate = TrendResourceEstimator.EstimateT2Work(fitObservationCount);
        if (fitWorkEstimate > int.MaxValue)
        {
            return NumericResult<NumericContext>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"The required nested T2 fit work {fitWorkEstimate} cannot be represented by Core's integer iteration budget.");
        }

        long retainedEstimate = aggregateMemoryEstimate - fitMemoryEstimate;
        long availableFitBytes = BudgetBytes(outerContext.Budget) - retainedEstimate;
        int nestedMemoryMegabytes = TrendResourceEstimator.NestedFitMemoryMegabytes(availableFitBytes, fitMemoryEstimate);
        if (nestedMemoryMegabytes == 0)
        {
            long minimumOuterMemoryMegabytes = TrendResourceEstimator.MinimumOuterMemoryMegabytes(
                aggregateMemoryEstimate,
                fitMemoryEstimate);
            return NumericResult<NumericContext>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"The remaining outer memory reservation cannot express a valid nested T2 budget during {phase}; configure at least {minimumOuterMemoryMegabytes} MiB for this operation.");
        }

        TimeSpan? remainingTime = null;
        if (outerContext.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan remaining = outerContext.Budget.MaxWallClockTime.Value - ReadElapsed(stopwatch, $"{phase} remaining-time calculation");
            if (remaining <= TimeSpan.Zero)
            {
                return NumericResult<NumericContext>.Failure(
                    AnalysisErrorCodes.TimeBudgetExceeded,
                    $"The operation wall-clock budget expired before {phase}.");
            }

            remainingTime = remaining;
        }

        NumericBudget nestedBudget = new(
            (int)fitWorkEstimate,
            nestedMemoryMegabytes,
            remainingTime);
        NumericContext nestedContext = new(
            outerContext.Seed,
            outerContext.RelativeTolerance,
            outerContext.AbsoluteTolerance,
            nestedBudget,
            outerContext.MissingValuePolicy,
            outerContext.InfiniteValuePolicy,
            outerContext.CancellationToken);
        return NumericResult<NumericContext>.Success(nestedContext);
    }

    private HarmonicRegressor CreateRegressor(Stopwatch stopwatch, Func<TimeSpan> fitStartProvider)
    {
        return new HarmonicRegressor(phase =>
        {
            string? nestedPhase = null;
            if (_checkpointObserver is not null || _elapsedTimeProvider is not null)
            {
                nestedPhase = $"nested T2 {phase}";
                _checkpointObserver?.Invoke(nestedPhase);
            }

            TimeSpan elapsed = nestedPhase is null
                ? stopwatch.Elapsed
                : ReadElapsed(stopwatch, nestedPhase);
            TimeSpan fitStart = fitStartProvider();
            return elapsed >= fitStart ? elapsed - fitStart : TimeSpan.Zero;
        });
    }

    private bool TryComputeEndpointMetrics(
        SampledSeries input,
        double sampleInterval,
        TrendArithmeticWorkspace workspace,
        out double netChange,
        out double slopePerSample,
        out double slopePerInterval,
        out int nonzeroUnderflowCount,
        out string? firstNonzeroUnderflowMetric)
    {
        netChange = 0;
        slopePerSample = 0;
        slopePerInterval = 0;
        nonzeroUnderflowCount = 0;
        firstNonzeroUnderflowMetric = null;
        int observationCount = input.Count;
        workspace.SourceSum.Reset();
        if (!workspace.SourceSum.TryAdd(input[observationCount - 1])
            || !workspace.SourceSum.TryRemove(input[0]))
        {
            return false;
        }

        if (!TryRoundSignedDyadic(
                workspace.SourceSum,
                1,
                unitScaleDown: 0,
                workspace.SourceSquares,
                out netChange,
                out bool netChangeUnderflow))
        {
            return false;
        }

        CountUnderflow(netChangeUnderflow, "endpoint net change", ref nonzeroUnderflowCount, ref firstNonzeroUnderflowMetric);
        if (!TryRoundSignedDyadic(
                workspace.SourceSum,
                (UInt128)(observationCount - 1),
                unitScaleDown: 0,
                workspace.SourceSquares,
                out slopePerSample,
                out bool sampleSlopeUnderflow))
        {
            return false;
        }

        CountUnderflow(sampleSlopeUnderflow, "endpoint slope per sample", ref nonzeroUnderflowCount, ref firstNonzeroUnderflowMetric);
        BinaryInterval interval = DecodeInterval(sampleInterval);
        UInt128 physicalDenominator = (UInt128)(uint)(observationCount - 1) * interval.Significand;
        if (interval.Shift >= 1_074)
        {
            if (!TryRoundSignedDyadic(
                    workspace.SourceSum,
                    physicalDenominator,
                    interval.Shift - 1_074,
                    workspace.SourceSquares,
                    out slopePerInterval,
                    out bool physicalSlopeUnderflow))
            {
                return false;
            }

            CountUnderflow(physicalSlopeUnderflow, "endpoint slope per declared interval", ref nonzeroUnderflowCount, ref firstNonzeroUnderflowMetric);
            return true;
        }

        if (!FixedBinary64Math.TryShiftLeft(
                workspace.SourceSum.Magnitude,
                1_074 - interval.Shift,
                workspace.R2Numerator)
            || !TryRoundSignedMagnitude(
                workspace.R2Numerator,
                workspace.SourceSum.Sign,
                physicalDenominator,
                unitScaleDown: 0,
                workspace.SourceSquares,
                out slopePerInterval,
                out bool shiftedPhysicalSlopeUnderflow))
        {
            return false;
        }

        CountUnderflow(shiftedPhysicalSlopeUnderflow, "endpoint slope per declared interval", ref nonzeroUnderflowCount, ref firstNonzeroUnderflowMetric);
        return true;
    }

    private static bool TryRoundSignedDyadic(
        ExactBinary64Accumulator accumulator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> conversionWorkspace,
        out double result,
        out bool nonzeroUnderflow)
    {
        return TryRoundSignedMagnitude(
            accumulator.Magnitude,
            accumulator.Sign,
            denominator,
            unitScaleDown,
            conversionWorkspace,
            out result,
            out nonzeroUnderflow);
    }

    private static bool TryRoundSignedMagnitude(
        ReadOnlySpan<ulong> magnitude,
        int sign,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> conversionWorkspace,
        out double result,
        out bool nonzeroUnderflow)
    {
        result = 0;
        nonzeroUnderflow = false;
        if (sign == 0)
        {
            return FixedBinary64Math.IsZero(magnitude);
        }

        if (!FixedBinary64Math.TryRoundRationalToDouble(
                magnitude,
                denominator,
                unitScaleDown,
                conversionWorkspace,
                out double positiveResult))
        {
            return false;
        }

        result = sign < 0 ? -positiveResult : positiveResult;
        nonzeroUnderflow = positiveResult == 0;
        return double.IsFinite(result);
    }

    private static BinaryInterval DecodeInterval(double interval)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(interval));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        int shift;
        if (exponent == 0)
        {
            shift = 0;
        }
        else
        {
            significand |= 1UL << 52;
            shift = exponent - 1;
        }

        int trailingZeroCount = System.Numerics.BitOperations.TrailingZeroCount(significand);
        return new BinaryInterval(significand >> trailingZeroCount, shift + trailingZeroCount);
    }

    private static void CountUnderflow(
        bool underflow,
        string metricName,
        ref int count,
        ref string? firstMetricName)
    {
        if (!underflow)
        {
            return;
        }

        count++;
        firstMetricName ??= metricName;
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

    private static bool TryGetSampling(SampledSeries input, out double sampleInterval, out string? sampleIntervalUnit)
    {
        if (!input.Axis.TryGetUniformSampleInterval(out sampleInterval, out sampleIntervalUnit)
            || string.IsNullOrWhiteSpace(sampleIntervalUnit)
            || !double.IsFinite(sampleInterval)
            || sampleInterval <= 0)
        {
            sampleInterval = default;
            sampleIntervalUnit = null;
            return false;
        }

        return true;
    }

    private static long BudgetBytes(NumericBudget budget)
    {
        return (long)budget.MaxMemoryMegabytes * 1_024 * 1_024;
    }

    private static TrendFitDiagnostics CopyFitDiagnostics(HarmonicFitDiagnostics diagnostics)
    {
        return new TrendFitDiagnostics(
            diagnostics.ParameterCount,
            diagnostics.NumericalRank,
            diagnostics.RankTolerance,
            diagnostics.ConditionNumber,
            diagnostics.IllConditioningPolicy);
    }

    private static bool AddWarnings(
        TrendWarningAccumulator destination,
        IEnumerable<NumericWarning> warnings,
        int? warningIndex)
    {
        foreach (NumericWarning warning in warnings)
        {
            if (!destination.TryAdd(warning.Code, warning.Message, warningIndex))
            {
                return false;
            }
        }

        return true;
    }

    private static NumericResult<T> Failure<T>(
        NumericResult<NumericContext> failure,
        TrendWarningAccumulator warnings)
    {
        return NumericResult<T>.Failure(failure.ErrorCode, failure.ErrorMessage, warnings.ToImmutableArray());
    }

    private static NumericResult<TTarget> Failure<TTarget, TSource>(
        NumericResult<TSource> failure,
        TrendWarningAccumulator warnings)
    {
        return NumericResult<TTarget>.Failure(failure.ErrorCode, failure.ErrorMessage, warnings.ToImmutableArray());
    }

    private static NumericResult<T> Failure<T>(
        NumericResult<bool> failure,
        TrendWarningAccumulator warnings)
    {
        ImmutableArray<NumericWarning> aggregated = warnings.ToImmutableArray();
        if (aggregated.IsEmpty)
        {
            return NumericResult<T>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
        }

        return NumericResult<T>.Failure(
            failure.ErrorCode,
            failure.ErrorMessage,
            aggregated.AddRange(failure.Warnings));
    }

    private static NumericResult<T> Fail<T>(NumericResult<bool> failure)
    {
        return NumericResult<T>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static NumericResult<T> NumericalFailure<T>(string message, TrendWarningAccumulator warnings)
    {
        return NumericResult<T>.Failure(AnalysisErrorCodes.NumericalFailure, message, warnings.ToImmutableArray());
    }

    private static NumericResult<T> NumericalFailure<T>(string message)
    {
        return NumericResult<T>.Failure(AnalysisErrorCodes.NumericalFailure, message);
    }

    private readonly record struct BinaryInterval(ulong Significand, int Shift);

    private sealed class TrendArithmeticWorkspace
    {
        internal ExactBinary64Accumulator SourceSum { get; } = new();

        internal ulong[] SourceSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] ResidualSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] CentralProduct { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] CentralMoment { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] ScaledResidualSquares { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] R2Numerator { get; } = new ulong[FixedBinary64Math.MomentLimbCount];

        internal ulong[] RationalConversionWorkspace { get; } = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];

        internal void ResetR2()
        {
            SourceSum.Reset();
            Array.Clear(SourceSquares);
            Array.Clear(ResidualSquares);
            Array.Clear(CentralProduct);
            Array.Clear(CentralMoment);
            Array.Clear(ScaledResidualSquares);
            Array.Clear(R2Numerator);
            Array.Clear(RationalConversionWorkspace);
        }
    }

    private sealed class TrendWarningAccumulator
    {
        private const int MaximumWarningCategories = 8;
        private readonly WarningEntry[] _entries = new WarningEntry[MaximumWarningCategories];
        private int _count;

        internal bool TryAdd(
            string code,
            string message,
            int? warningIndex,
            long occurrenceCount = 1)
        {
            if (occurrenceCount <= 0)
            {
                return false;
            }

            for (int i = 0; i < _count; i++)
            {
                if (string.Equals(_entries[i].Code, code, StringComparison.Ordinal))
                {
                    _entries[i] = _entries[i] with
                    {
                        Occurrences = _entries[i].Occurrences > long.MaxValue - occurrenceCount
                            ? long.MaxValue
                            : _entries[i].Occurrences + occurrenceCount
                    };
                    return true;
                }
            }

            if (_count == _entries.Length)
            {
                return false;
            }

            _entries[_count++] = new WarningEntry(code, message, warningIndex, occurrenceCount);
            return true;
        }

        internal ImmutableArray<NumericWarning> ToImmutableArray()
        {
            if (_count == 0)
            {
                return ImmutableArray<NumericWarning>.Empty;
            }

            ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>(_count);
            for (int i = 0; i < _count; i++)
            {
                WarningEntry entry = _entries[i];
                string message = entry.Occurrences == 1
                    ? entry.Message
                    : $"{entry.Message} Occurred {entry.Occurrences} times; first affected window index is {entry.FirstWindowIndex?.ToString() ?? "global"}.";
                warnings.Add(new NumericWarning(entry.Code, message));
            }

            return warnings.ToImmutable();
        }

        private readonly record struct WarningEntry(
            string Code,
            string Message,
            int? FirstWindowIndex,
            long Occurrences);
    }
}
