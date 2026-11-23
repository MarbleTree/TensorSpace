using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.Preprocessing;

public sealed class SignalPreprocessor
{
    private const long EstimatedOutputOverheadBytes = 256;

    public NumericResult<MeanRemovalResult> RemoveMean(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        NumericResult<bool>? validationFailure = ValidateInput(input, context, iterationPasses: 5, out Stopwatch stopwatch, out double inputScale);
        if (validationFailure is not null)
        {
            return Fail<MeanRemovalResult>(validationFailure);
        }

        int sampleCount = input.Count;
        double[] residual = new double[sampleCount];
        double scaledSum = 0;
        double compensation = 0;

        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "mean calculation");
            if (failure is not null)
            {
                return Fail<MeanRemovalResult>(failure);
            }

            double normalizedValue = inputScale == 0 ? 0 : input[i] / inputScale;
            AddCompensated(normalizedValue, ref scaledSum, ref compensation);
        }

        double normalizedMean = Math.Clamp(scaledSum / sampleCount, -1, 1);
        double mean = normalizedMean * inputScale;
        if (!double.IsFinite(mean))
        {
            return NumericalFailure<MeanRemovalResult>("Mean removal produced a non-finite mean.");
        }

        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "residual calculation");
            if (failure is not null)
            {
                return Fail<MeanRemovalResult>(failure);
            }

            double normalizedResidual = (inputScale == 0 ? 0 : input[i] / inputScale) - normalizedMean;
            double value = normalizedResidual * inputScale;
            if (!double.IsFinite(value))
            {
                return NumericalFailure<MeanRemovalResult>("Mean removal produced a non-finite residual.");
            }

            residual[i] = value;
        }

        NumericResult<double>? rmsFailure = ComputeRootMeanSquare(residual, context, stopwatch, out double residualRms);
        if (rmsFailure is not null)
        {
            return Fail<MeanRemovalResult>(rmsFailure);
        }

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "result construction");
        if (finalCheck is not null)
        {
            return Fail<MeanRemovalResult>(finalCheck);
        }

        TimeAxis axis = TimeAxis.CreateUniform(sampleCount, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit);
        SampledSeries residualSeries = new(
            residual,
            axis,
            input.ValueUnit,
            missingValuePolicy: input.MissingValuePolicy,
            infiniteValuePolicy: input.InfiniteValuePolicy);

        MeanRemovalResult result = new(
            residualSeries,
            mean,
            residualRms,
            sampleCount,
            input.Axis.SampleInterval,
            input.Axis.SampleIntervalUnit);

        finalCheck = CheckExecution(context, stopwatch, "result finalization");
        if (finalCheck is not null)
        {
            return Fail<MeanRemovalResult>(finalCheck);
        }

        return NumericResult<MeanRemovalResult>.Success(result);
    }

    public NumericResult<LinearDetrendResult> DetrendLinear(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        NumericResult<bool>? validationFailure = ValidateInput(input, context, iterationPasses: 6, out Stopwatch stopwatch, out double inputScale);
        if (validationFailure is not null)
        {
            return Fail<LinearDetrendResult>(validationFailure);
        }

        int sampleCount = input.Count;
        double[] residual = new double[sampleCount];
        double centeredIndexMean = (sampleCount - 1) / 2d;

        if (inputScale == 0)
        {
            return CreateZeroDetrendResult(input, residual, context, stopwatch);
        }

        if (sampleCount == 1)
        {
            return CreateSinglePointDetrendResult(input, residual, context, stopwatch);
        }

        double normalizedSum = 0;
        double meanCompensation = 0;
        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "trend mean calculation");
            if (failure is not null)
            {
                return Fail<LinearDetrendResult>(failure);
            }

            AddCompensated(input[i] / inputScale, ref normalizedSum, ref meanCompensation);
        }

        double normalizedMean = Math.Clamp(normalizedSum / sampleCount, -1, 1);
        double covariance = 0;
        double covarianceCompensation = 0;
        double indexSumSquares = 0;
        double indexCompensation = 0;

        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "centered trend fit");
            if (failure is not null)
            {
                return Fail<LinearDetrendResult>(failure);
            }

            double centeredIndex = i - centeredIndexMean;
            double centeredValue = (input[i] / inputScale) - normalizedMean;
            AddCompensated(centeredIndex * centeredValue, ref covariance, ref covarianceCompensation);
            AddCompensated(centeredIndex * centeredIndex, ref indexSumSquares, ref indexCompensation);
        }

        double normalizedSlope = covariance / indexSumSquares;
        double normalizedIntercept = normalizedMean - (normalizedSlope * centeredIndexMean);
        double slope = normalizedSlope * inputScale;
        double intercept = normalizedIntercept * inputScale;
        if (!double.IsFinite(normalizedSlope) || !double.IsFinite(normalizedIntercept) || !double.IsFinite(slope) || !double.IsFinite(intercept))
        {
            return NumericalFailure<LinearDetrendResult>("Linear detrending produced a non-finite fitted parameter.");
        }

        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "trend residual calculation");
            if (failure is not null)
            {
                return Fail<LinearDetrendResult>(failure);
            }

            double centeredIndex = i - centeredIndexMean;
            double normalizedTrend = normalizedMean + (normalizedSlope * centeredIndex);
            double value = ((input[i] / inputScale) - normalizedTrend) * inputScale;
            if (!double.IsFinite(normalizedTrend) || !double.IsFinite(value))
            {
                return NumericalFailure<LinearDetrendResult>("Linear detrending produced a non-finite residual.");
            }

            residual[i] = value;
        }

        NumericResult<double>? rmsFailure = ComputeRootMeanSquare(residual, context, stopwatch, out double residualRms);
        if (rmsFailure is not null)
        {
            return Fail<LinearDetrendResult>(rmsFailure);
        }

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "result construction");
        if (finalCheck is not null)
        {
            return Fail<LinearDetrendResult>(finalCheck);
        }

        TimeAxis axis = TimeAxis.CreateUniform(sampleCount, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit);
        SampledSeries residualSeries = new(
            residual,
            axis,
            input.ValueUnit,
            missingValuePolicy: input.MissingValuePolicy,
            infiniteValuePolicy: input.InfiniteValuePolicy);

        LinearDetrendResult result = new(
            residualSeries,
            intercept,
            slope,
            residualRms,
            sampleCount,
            input.Axis.SampleInterval,
            input.Axis.SampleIntervalUnit,
            UsedCenteredCoordinates: true);

        finalCheck = CheckExecution(context, stopwatch, "result finalization");
        if (finalCheck is not null)
        {
            return Fail<LinearDetrendResult>(finalCheck);
        }

        return NumericResult<LinearDetrendResult>.Success(result);
    }

    private static NumericResult<LinearDetrendResult> CreateSinglePointDetrendResult(
        SampledSeries input,
        double[] residual,
        NumericContext context,
        Stopwatch stopwatch)
    {
        NumericResult<bool>? failure = CheckExecution(context, stopwatch, "single-sample detrending");
        if (failure is not null)
        {
            return Fail<LinearDetrendResult>(failure);
        }

        TimeAxis axis = TimeAxis.CreateUniform(1, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit);
        SampledSeries residualSeries = new(
            residual,
            axis,
            input.ValueUnit,
            missingValuePolicy: input.MissingValuePolicy,
            infiniteValuePolicy: input.InfiniteValuePolicy);
        LinearDetrendResult result = new(
            residualSeries,
            Intercept: input[0],
            Slope: 0,
            ResidualRootMeanSquare: 0,
            SampleCount: 1,
            SampleInterval: input.Axis.SampleInterval,
            SampleIntervalUnit: input.Axis.SampleIntervalUnit,
            UsedCenteredCoordinates: true);

        failure = CheckExecution(context, stopwatch, "single-sample result finalization");
        if (failure is not null)
        {
            return Fail<LinearDetrendResult>(failure);
        }

        return NumericResult<LinearDetrendResult>.Success(
            result,
            [new NumericWarning("preprocessing.short_series", "Linear detrending on a single sample returns zero slope and zero residual.")]);
    }

    private static NumericResult<LinearDetrendResult> CreateZeroDetrendResult(
        SampledSeries input,
        double[] residual,
        NumericContext context,
        Stopwatch stopwatch)
    {
        for (int i = 0; i < input.Count; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "zero-signal detrending");
            if (failure is not null)
            {
                return Fail<LinearDetrendResult>(failure);
            }
        }

        TimeAxis axis = TimeAxis.CreateUniform(input.Count, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit);
        SampledSeries residualSeries = new(
            residual,
            axis,
            input.ValueUnit,
            missingValuePolicy: input.MissingValuePolicy,
            infiniteValuePolicy: input.InfiniteValuePolicy);

        LinearDetrendResult result = new(
            residualSeries,
            Intercept: 0,
            Slope: 0,
            ResidualRootMeanSquare: 0,
            SampleCount: input.Count,
            SampleInterval: input.Axis.SampleInterval,
            SampleIntervalUnit: input.Axis.SampleIntervalUnit,
            UsedCenteredCoordinates: true);

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "zero-signal result finalization");
        if (finalCheck is not null)
        {
            return Fail<LinearDetrendResult>(finalCheck);
        }

        return NumericResult<LinearDetrendResult>.Success(result);
    }

    private static NumericResult<bool>? ValidateInput(
        SampledSeries input,
        NumericContext context,
        int iterationPasses,
        out Stopwatch stopwatch,
        out double inputScale)
    {
        stopwatch = Stopwatch.StartNew();
        inputScale = 0;

        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "input validation");
        if (initialCheck is not null)
        {
            return initialCheck;
        }

        if (!input.Axis.TryGetUniformSampleInterval(out _, out _))
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.InvalidAxisKind,
                "Signal preprocessing requires a uniform time axis.");
        }

        long requiredIterations = (long)input.Count * iterationPasses;
        if (requiredIterations > context.Budget.MaxIterations)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.ResourceBudgetExceeded,
                $"Operation requires {requiredIterations} sample iterations, exceeding MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedAdditionalBytes = ((long)input.Count * sizeof(double) * 2) + EstimatedOutputOverheadBytes;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedAdditionalBytes > memoryBudgetBytes)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.ResourceBudgetExceeded,
                $"Estimated additional output memory {estimatedAdditionalBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        for (int i = 0; i < input.Count; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "input validation");
            if (failure is not null)
            {
                return failure;
            }

            double value = input[i];
            if (!double.IsFinite(value))
            {
                return NumericResult<bool>.Failure(
                    PreprocessingErrorCodes.NonFiniteInput,
                    "Signal preprocessing requires finite input values; missing values and infinities are not supported.");
            }

            inputScale = Math.Max(inputScale, Math.Abs(value));
        }

        return CheckExecution(context, stopwatch, "input validation");
    }

    private static NumericResult<double>? ComputeRootMeanSquare(
        IReadOnlyList<double> values,
        NumericContext context,
        Stopwatch stopwatch,
        out double rms)
    {
        rms = 0;
        double scale = 0;

        for (int i = 0; i < values.Count; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "residual RMS scaling");
            if (failure is not null)
            {
                return NumericResult<double>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
            }

            double value = values[i];
            if (!double.IsFinite(value))
            {
                return NumericResult<double>.Failure(
                    PreprocessingErrorCodes.NumericalFailure,
                    "Residual RMS received a non-finite residual.");
            }

            scale = Math.Max(scale, Math.Abs(value));
        }

        if (scale == 0)
        {
            return null;
        }

        double sumSquares = 0;
        double compensation = 0;
        for (int i = 0; i < values.Count; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "residual RMS accumulation");
            if (failure is not null)
            {
                return NumericResult<double>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
            }

            double normalized = values[i] / scale;
            AddCompensated(normalized * normalized, ref sumSquares, ref compensation);
        }

        double normalizedMeanSquare = Math.Clamp(sumSquares / values.Count, 0, 1);
        rms = scale * Math.Sqrt(normalizedMeanSquare);
        if (!double.IsFinite(rms))
        {
            return NumericResult<double>.Failure(
                PreprocessingErrorCodes.NumericalFailure,
                "Residual RMS calculation produced a non-finite result.");
        }

        return null;
    }

    private static NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.TimeBudgetExceeded,
                $"MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static void AddCompensated(double value, ref double sum, ref double compensation)
    {
        double corrected = value - compensation;
        double updated = sum + corrected;
        compensation = (updated - sum) - corrected;
        sum = updated;
    }

    private static NumericResult<T> Fail<T>(NumericResult<bool> failure)
    {
        return NumericResult<T>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static NumericResult<T> Fail<T>(NumericResult<double> failure)
    {
        return NumericResult<T>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static NumericResult<T> NumericalFailure<T>(string message)
    {
        return NumericResult<T>.Failure(PreprocessingErrorCodes.NumericalFailure, message);
    }
}
