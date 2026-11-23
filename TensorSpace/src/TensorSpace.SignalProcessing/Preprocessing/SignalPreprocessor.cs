using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.Preprocessing;

public sealed class SignalPreprocessor
{
    public NumericResult<MeanRemovalResult> RemoveMean(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        NumericResult<bool>? validationFailure = ValidateInput(input, context);
        if (validationFailure is not null)
        {
            return NumericResult<MeanRemovalResult>.Failure(validationFailure.ErrorCode, validationFailure.ErrorMessage, validationFailure.Warnings);
        }

        int sampleCount = input.Count;
        double[] residual = new double[sampleCount];

        double mean = ComputeKahanMean(input.Values);

        for (int i = 0; i < sampleCount; i++)
        {
            if (context.CancellationToken.IsCancellationRequested)
            {
                return NumericResult<MeanRemovalResult>.Failure(
                    PreprocessingErrorCodes.CancellationRequested,
                    "Cancellation was requested during mean removal.");
            }

            residual[i] = input[i] - mean;
        }

        double residualRms = ComputeRootMeanSquare(residual);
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

        return NumericResult<MeanRemovalResult>.Success(result);
    }

    public NumericResult<LinearDetrendResult> DetrendLinear(SampledSeries input, NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        NumericResult<bool>? validationFailure = ValidateInput(input, context);
        if (validationFailure is not null)
        {
            return NumericResult<LinearDetrendResult>.Failure(validationFailure.ErrorCode, validationFailure.ErrorMessage, validationFailure.Warnings);
        }

        int sampleCount = input.Count;
        double[] residual = new double[sampleCount];

        if (sampleCount == 1)
        {
            residual[0] = 0;
            TimeAxis singleAxis = TimeAxis.CreateUniform(1, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit);
            SampledSeries singleResidualSeries = new(
                residual,
                singleAxis,
                input.ValueUnit,
                missingValuePolicy: input.MissingValuePolicy,
                infiniteValuePolicy: input.InfiniteValuePolicy);

            LinearDetrendResult singlePointResult = new(
                singleResidualSeries,
                Intercept: input[0],
                Slope: 0,
                ResidualRootMeanSquare: 0,
                SampleCount: 1,
                SampleInterval: input.Axis.SampleInterval,
                SampleIntervalUnit: input.Axis.SampleIntervalUnit,
                UsedCenteredCoordinates: true);

            return NumericResult<LinearDetrendResult>.Success(singlePointResult, [new NumericWarning("preprocessing.short_series", "Linear detrending on a single sample returns zero slope and zero residual.")]);
        }

        double centeredIndexMean = (sampleCount - 1) / 2d;
        double meanValue = ComputeKahanMean(input.Values);
        double sxy = 0;
        double sxx = 0;

        for (int i = 0; i < sampleCount; i++)
        {
            if (context.CancellationToken.IsCancellationRequested)
            {
                return NumericResult<LinearDetrendResult>.Failure(
                    PreprocessingErrorCodes.CancellationRequested,
                    "Cancellation was requested during linear detrending.");
            }

            double centeredIndex = i - centeredIndexMean;
            double centeredValue = input[i] - meanValue;
            sxy += centeredIndex * centeredValue;
            sxx += centeredIndex * centeredIndex;
        }

        double slope = sxx == 0 ? 0 : sxy / sxx;
        double intercept = meanValue - (slope * centeredIndexMean);

        for (int i = 0; i < sampleCount; i++)
        {
            if (context.CancellationToken.IsCancellationRequested)
            {
                return NumericResult<LinearDetrendResult>.Failure(
                    PreprocessingErrorCodes.CancellationRequested,
                    "Cancellation was requested during linear detrending.");
            }

            double trend = intercept + (slope * i);
            residual[i] = input[i] - trend;
        }

        double residualRms = ComputeRootMeanSquare(residual);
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

        return NumericResult<LinearDetrendResult>.Success(result);
    }

    private static NumericResult<bool>? ValidateInput(SampledSeries input, NumericContext context)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.CancellationRequested,
                "Cancellation was requested before preprocessing started.");
        }

        if (input.Count > context.Budget.MaxIterations)
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.ResourceBudgetExceeded,
                $"Sample count {input.Count} exceeds budget MaxIterations {context.Budget.MaxIterations}.");
        }

        if (!input.Axis.TryGetUniformSampleInterval(out _, out _))
        {
            return NumericResult<bool>.Failure(
                PreprocessingErrorCodes.InvalidAxisKind,
                "Signal preprocessing requires a uniform time axis.");
        }

        for (int i = 0; i < input.Count; i++)
        {
            if (context.CancellationToken.IsCancellationRequested)
            {
                return NumericResult<bool>.Failure(
                    PreprocessingErrorCodes.CancellationRequested,
                    "Cancellation was requested during preprocessing input validation.");
            }

            double value = input[i];
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return NumericResult<bool>.Failure(
                    PreprocessingErrorCodes.NonFiniteInput,
                    "Signal preprocessing requires finite input values; missing values and infinities are not supported.");
            }
        }

        return null;
    }

    private static double ComputeKahanMean(IReadOnlyList<double> values)
    {
        double sum = 0;
        double compensation = 0;

        for (int i = 0; i < values.Count; i++)
        {
            double y = values[i] - compensation;
            double t = sum + y;
            compensation = (t - sum) - y;
            sum = t;
        }

        return sum / values.Count;
    }

    private static double ComputeRootMeanSquare(IReadOnlyList<double> values)
    {
        double sum = 0;
        for (int i = 0; i < values.Count; i++)
        {
            double squared = values[i] * values[i];
            sum += squared;
        }

        return Math.Sqrt(sum / values.Count);
    }
}
