using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Diagnostics;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Pipeline;

public sealed class SignalProcessingPipeline
{
    public static AlgorithmDescriptor AlgorithmDescriptor { get; } = new(
        "tensorspace.signal-processing.pipeline",
        new Version(1, 0, 0),
        AlgorithmCapability.Decompose,
        "Uniform sampling with an explicit positive sample interval and unit",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    private readonly SignalPreprocessor _preprocessor = new();
    private readonly SpectralEstimator _spectralEstimator = new();
    private readonly SpectralPeakDetector _peakDetector = new();

    public NumericResult<SignalProcessingPipelineResult> Analyze(
        SampledSeries input,
        SignalProcessingPipelineOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "pipeline preflight");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        long estimatedWork = EstimateWork(input.Count, options.PreprocessingMethod);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return NumericResult<SignalProcessingPipelineResult>.Failure(
                SignalProcessingErrorCodes.ResourceBudgetExceeded,
                $"Estimated end-to-end work {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = EstimateAdditionalMemory(input.Count);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<SignalProcessingPipelineResult>.Failure(
                SignalProcessingErrorCodes.ResourceBudgetExceeded,
                $"Estimated end-to-end additional memory {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        SampledSeries preprocessedSeries = input;
        MeanRemovalResult? meanRemoval = null;
        LinearDetrendResult? linearDetrend = null;
        ImmutableArray<NumericWarning> preprocessingWarnings = ImmutableArray<NumericWarning>.Empty;

        switch (options.PreprocessingMethod)
        {
            case SignalPreprocessingMethod.None:
                break;
            case SignalPreprocessingMethod.RemoveMean:
            {
                NumericContext stageContext = CreateStageContext(context, stopwatch, out executionFailure);
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                NumericResult<MeanRemovalResult> result = _preprocessor.RemoveMean(input, stageContext);
                if (!result.IsSuccess)
                {
                    return FailStage<SignalProcessingPipelineResult, MeanRemovalResult>("Mean removal", result);
                }

                meanRemoval = result.Value;
                preprocessingWarnings = result.Warnings;
                preprocessedSeries = meanRemoval.ResidualSeries;
                executionFailure = CheckExecution(context, stopwatch, "mean-removal completion");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                break;
            }
            case SignalPreprocessingMethod.DetrendLinear:
            {
                NumericContext stageContext = CreateStageContext(context, stopwatch, out executionFailure);
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                NumericResult<LinearDetrendResult> result = _preprocessor.DetrendLinear(input, stageContext);
                if (!result.IsSuccess)
                {
                    return FailStage<SignalProcessingPipelineResult, LinearDetrendResult>("Linear detrending", result);
                }

                linearDetrend = result.Value;
                preprocessingWarnings = result.Warnings;
                preprocessedSeries = linearDetrend.ResidualSeries;
                executionFailure = CheckExecution(context, stopwatch, "linear-detrending completion");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(options), "Unsupported preprocessing method.");
        }

        executionFailure = CheckExecution(context, stopwatch, "window coefficient generation");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        WindowDefinition window = WindowFunction.Create(input.Count, options.WindowType, options.WindowConvention);
        executionFailure = CheckExecution(context, stopwatch, "window coefficient generation");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericContext windowContext = CreateStageContext(context, stopwatch, out executionFailure);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericResult<WindowApplicationResult> windowResult = WindowFunction.Apply(preprocessedSeries, window, windowContext);
        if (!windowResult.IsSuccess)
        {
            return FailStage<SignalProcessingPipelineResult, WindowApplicationResult>("Window application", windowResult);
        }

        executionFailure = CheckExecution(context, stopwatch, "window-application completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericContext spectralContext = CreateStageContext(context, stopwatch, out executionFailure);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericResult<SpectrumResult> spectrumResult = _spectralEstimator.Estimate(windowResult.Value, spectralContext);
        if (!spectrumResult.IsSuccess)
        {
            return FailStage<SignalProcessingPipelineResult, SpectrumResult>("Spectral estimation", spectrumResult);
        }

        executionFailure = CheckExecution(context, stopwatch, "spectral-estimation completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericContext peakContext = CreateStageContext(context, stopwatch, out executionFailure);
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        NumericResult<PeakDetectionResult> peakResult = _peakDetector.DetectPeaks(
            spectrumResult.Value,
            options.PeakDetectionOptions,
            peakContext);
        if (!peakResult.IsSuccess)
        {
            return FailStage<SignalProcessingPipelineResult, PeakDetectionResult>("Peak detection", peakResult);
        }

        executionFailure = CheckExecution(context, stopwatch, "peak-detection completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        warnings.AddRange(preprocessingWarnings);
        warnings.AddRange(windowResult.Warnings);
        warnings.AddRange(spectrumResult.Warnings);
        warnings.AddRange(peakResult.Warnings);

        double? removedMean = meanRemoval?.Mean;
        double? trendIntercept = linearDetrend?.Intercept;
        double? trendSlope = linearDetrend?.Slope;
        double? residualRms = meanRemoval?.ResidualRootMeanSquare ?? linearDetrend?.ResidualRootMeanSquare;
        ImmutableArray<NumericWarning> immutableWarnings = warnings.ToImmutable();
        SignalProcessingDiagnostics diagnostics = new(
            AlgorithmDescriptor,
            options,
            spectrumResult.Value,
            peakResult.Value,
            removedMean,
            trendIntercept,
            trendSlope,
            residualRms,
            immutableWarnings);
        SignalProcessingPipelineResult pipelineResult = new(
            preprocessedSeries,
            meanRemoval,
            linearDetrend,
            windowResult.Value,
            spectrumResult.Value,
            peakResult.Value,
            diagnostics);

        executionFailure = CheckExecution(context, stopwatch, "diagnostic construction");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        return NumericResult<SignalProcessingPipelineResult>.Success(pipelineResult, immutableWarnings);
    }

    private static long EstimateWork(int sampleCount, SignalPreprocessingMethod preprocessingMethod)
    {
        long preprocessingPasses = preprocessingMethod switch
        {
            SignalPreprocessingMethod.None => 0,
            SignalPreprocessingMethod.RemoveMean => 5,
            SignalPreprocessingMethod.DetrendLinear => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(preprocessingMethod), preprocessingMethod, "Unsupported preprocessing method."),
        };

        int binCount = (sampleCount / 2) + 1;
        return ((long)sampleCount * preprocessingPasses)
            + ((long)sampleCount * 2)
            + ((long)sampleCount * (GetCeilingLog2(sampleCount) + 3L))
            + ((long)binCount * (GetCeilingLog2(binCount) + 4L));
    }

    private static long EstimateAdditionalMemory(int sampleCount)
    {
        int binCount = (sampleCount / 2) + 1;
        return ((long)sampleCount * 56) + ((long)binCount * 256) + 1536;
    }

    private static int GetCeilingLog2(int value)
    {
        int stages = 0;
        long powerOfTwo = 1;
        while (powerOfTwo < value)
        {
            powerOfTwo <<= 1;
            stages++;
        }

        return stages;
    }

    private static NumericContext CreateStageContext(
        NumericContext context,
        Stopwatch stopwatch,
        out NumericResult<bool>? failure)
    {
        failure = CheckExecution(context, stopwatch, "stage dispatch");
        if (failure is not null || !context.Budget.MaxWallClockTime.HasValue)
        {
            return context;
        }

        TimeSpan remaining = context.Budget.MaxWallClockTime.Value - stopwatch.Elapsed;
        if (remaining <= TimeSpan.Zero)
        {
            failure = NumericResult<bool>.Failure(
                SignalProcessingErrorCodes.TimeBudgetExceeded,
                "The pipeline MaxWallClockTime was exceeded before stage dispatch.");
            return context;
        }

        return new NumericContext(
            context.Seed,
            context.RelativeTolerance,
            context.AbsoluteTolerance,
            new NumericBudget(context.Budget.MaxIterations, context.Budget.MaxMemoryMegabytes, remaining),
            context.MissingValuePolicy,
            context.InfiniteValuePolicy,
            context.CancellationToken);
    }

    private static NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                SignalProcessingErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                SignalProcessingErrorCodes.TimeBudgetExceeded,
                $"The pipeline MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static NumericResult<TOuter> FailStage<TOuter, TStage>(string stage, NumericResult<TStage> failure)
    {
        return NumericResult<TOuter>.Failure(failure.ErrorCode, $"{stage} failed: {failure.ErrorMessage}", failure.Warnings);
    }

    private static NumericResult<SignalProcessingPipelineResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<SignalProcessingPipelineResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
