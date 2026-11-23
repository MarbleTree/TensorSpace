using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicModelEvaluator
{
    private const int ResourceEstimateVersion = 1;
    private const long BytesPerMegabyte = 1024L * 1024L;
    private const double MaximumPhaseCycles = 4_503_599_627_370_496d;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public HarmonicModelEvaluator()
    {
    }

    internal HarmonicModelEvaluator(Func<string, TimeSpan> elapsedTimeProvider)
    {
        ArgumentNullException.ThrowIfNull(elapsedTimeProvider);
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<double> Evaluate(
        HarmonicModelSnapshot model,
        double sampleIndex,
        NumericContext context,
        HarmonicEvaluationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);
        options ??= HarmonicEvaluationOptions.Default;

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<HarmonicEvaluationResult> batchResult = EvaluateManyCore(
            model,
            new SingleCoordinateList(sampleIndex),
            context,
            options,
            stopwatch);

        if (!batchResult.IsSuccess)
        {
            return NumericResult<double>.Failure(batchResult.ErrorCode, batchResult.ErrorMessage, batchResult.Warnings);
        }

        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "scalar result construction");
        if (executionFailure is not null)
        {
            return NumericResult<double>.Failure(executionFailure.ErrorCode, executionFailure.ErrorMessage);
        }

        NumericResult<double> result = NumericResult<double>.Success(batchResult.Value.Values[0], batchResult.Warnings);
        executionFailure = CheckExecution(context, stopwatch, "scalar result completion");
        return executionFailure is null
            ? result
            : NumericResult<double>.Failure(executionFailure.ErrorCode, executionFailure.ErrorMessage);
    }

    public NumericResult<HarmonicEvaluationResult> EvaluateMany(
        HarmonicModelSnapshot model,
        IReadOnlyList<double> sampleIndices,
        NumericContext context,
        HarmonicEvaluationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(sampleIndices);
        ArgumentNullException.ThrowIfNull(context);
        options ??= HarmonicEvaluationOptions.Default;

        return EvaluateManyCore(model, sampleIndices, context, options, Stopwatch.StartNew());
    }

    private NumericResult<HarmonicEvaluationResult> EvaluateManyCore(
        HarmonicModelSnapshot model,
        IReadOnlyList<double> sampleIndices,
        NumericContext context,
        HarmonicEvaluationOptions options,
        Stopwatch stopwatch)
    {
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "evaluation preflight");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        int coordinateCount = sampleIndices.Count;
        if (coordinateCount < 0)
        {
            return Failure(HarmonicModelErrorCodes.InvalidCoordinate, "The coordinate collection reported a negative count.");
        }

        int harmonicCount = model.Parameters.Harmonics.Length;
        long estimatedWork = EstimateWork(coordinateCount, harmonicCount, model.Parameters.LinearTrendSlopePerSample.HasValue);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return Failure(
                HarmonicModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated evaluation work v{ResourceEstimateVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = EstimateAdditionalMemory(coordinateCount);
        long memoryBudgetBytes = SaturatingMultiply(context.Budget.MaxMemoryMegabytes, BytesPerMegabyte);
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return Failure(
                HarmonicModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated evaluation memory v{ResourceEstimateVersion} {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        executionFailure = CheckExecution(context, stopwatch, "coordinate allocation");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ImmutableArray<double>.Builder coordinates = ImmutableArray.CreateBuilder<double>(coordinateCount);
        int extrapolatedCoordinateCount = 0;
        double maximumTrainingIndex = model.Parameters.TrainingSampleCount - 1d;
        for (int i = 0; i < coordinateCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coordinate validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double coordinate = sampleIndices[i];
            if (!double.IsFinite(coordinate))
            {
                return Failure(HarmonicModelErrorCodes.InvalidCoordinate, $"Sample index at position {i} must be finite.");
            }

            bool isExtrapolated = coordinate < 0 || coordinate > maximumTrainingIndex;
            if (isExtrapolated && !options.AllowExtrapolation)
            {
                return Failure(
                    HarmonicModelErrorCodes.ExtrapolationNotAllowed,
                    $"Sample index {coordinate:R} at position {i} is outside the training interval [0, {maximumTrainingIndex:R}].");
            }

            coordinates.Add(coordinate);
            if (isExtrapolated)
            {
                extrapolatedCoordinateCount++;
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "coordinate validation completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        executionFailure = CheckExecution(context, stopwatch, "value allocation");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ImmutableArray<double>.Builder values = ImmutableArray.CreateBuilder<double>(coordinateCount);
        HarmonicModelParameters parameters = model.Parameters;
        for (int coordinateIndex = 0; coordinateIndex < coordinateCount; coordinateIndex++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coordinate evaluation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double sampleIndex = coordinates[coordinateIndex];
            double centeredIndex = sampleIndex - parameters.CenterSampleIndex;
            if (!double.IsFinite(centeredIndex))
            {
                return Failure(HarmonicModelErrorCodes.NumericalFailure, $"Centered coordinate at position {coordinateIndex} is not finite.");
            }

            ScaledCompensatedSum accumulator = new();
            if (!accumulator.TryAddProduct(parameters.InterceptAtCenter, 1))
            {
                return Failure(HarmonicModelErrorCodes.NumericalFailure, $"The intercept at coordinate position {coordinateIndex} could not be represented.");
            }

            if (parameters.LinearTrendSlopePerSample is double slope && !accumulator.TryAddProduct(slope, centeredIndex))
            {
                return Failure(HarmonicModelErrorCodes.NumericalFailure, $"The trend contribution at coordinate position {coordinateIndex} could not be represented.");
            }

            for (int componentIndex = 0; componentIndex < harmonicCount; componentIndex++)
            {
                executionFailure = CheckExecution(context, stopwatch, "harmonic evaluation");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                HarmonicModelComponent component = parameters.Harmonics[componentIndex];
                double cycles = component.FrequencyCyclesPerSample * centeredIndex;
                if (!double.IsFinite(cycles))
                {
                    return Failure(
                        HarmonicModelErrorCodes.NumericalFailure,
                        $"The phase cycles for component {componentIndex} at coordinate position {coordinateIndex} are not finite.");
                }

                if (Math.Abs(cycles) >= MaximumPhaseCycles)
                {
                    return Failure(
                        HarmonicModelErrorCodes.NumericalFailure,
                        $"The phase cycles for component {componentIndex} at coordinate position {coordinateIndex} reach the 2^52 precision limit.");
                }

                double reducedCycles = cycles % 1d;
                double angle = reducedCycles * (2 * Math.PI);
                if (!double.IsFinite(angle))
                {
                    return Failure(
                        HarmonicModelErrorCodes.NumericalFailure,
                        $"The reduced phase angle for component {componentIndex} at coordinate position {coordinateIndex} is not finite.");
                }

                (double Sin, double Cos) sinCos = Math.SinCos(angle);
                if (!double.IsFinite(sinCos.Sin)
                    || !double.IsFinite(sinCos.Cos)
                    || !accumulator.TryAddProduct(component.CosineCoefficient, sinCos.Cos)
                    || !accumulator.TryAddProduct(component.SineCoefficient, sinCos.Sin))
                {
                    return Failure(
                        HarmonicModelErrorCodes.NumericalFailure,
                        $"A harmonic contribution for component {componentIndex} at coordinate position {coordinateIndex} could not be represented.");
                }
            }

            if (!accumulator.TryGetValue(out double value))
            {
                return Failure(HarmonicModelErrorCodes.NumericalFailure, $"The evaluated value at coordinate position {coordinateIndex} is not representable as a finite double.");
            }

            values.Add(value);
            executionFailure = CheckExecution(context, stopwatch, "coordinate evaluation completion");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "evaluation result construction");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        HarmonicEvaluationResult evaluationResult = new(
            coordinates.MoveToImmutable(),
            values.MoveToImmutable(),
            parameters.ValueUnit,
            model.Descriptor.ModelTypeId,
            model.Descriptor.SchemaVersion,
            extrapolatedCoordinateCount);

        NumericWarning[] warnings = extrapolatedCoordinateCount == 0
            ? []
            : [new NumericWarning(
                HarmonicModelErrorCodes.ExtrapolationEvaluated,
                "One or more coordinates were evaluated by mathematical extrapolation; no predictive accuracy is implied.")];
        NumericResult<HarmonicEvaluationResult> result = NumericResult<HarmonicEvaluationResult>.Success(evaluationResult, warnings);

        executionFailure = CheckExecution(context, stopwatch, "evaluation result completion");
        return executionFailure is null ? result : Fail(executionFailure);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                HarmonicModelErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    HarmonicModelErrorCodes.TimeBudgetExceeded,
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static long EstimateWork(int coordinateCount, int harmonicCount, bool hasTrend)
    {
        long perCoordinate = SaturatingAdd(
            SaturatingAdd(2, SaturatingMultiply(harmonicCount, 8)),
            hasTrend ? 1 : 0);
        return SaturatingMultiply(coordinateCount, perCoordinate);
    }

    private static long EstimateAdditionalMemory(int coordinateCount)
    {
        long doubles = SaturatingAdd(SaturatingMultiply(coordinateCount, 2), 64);
        return SaturatingMultiply(doubles, sizeof(double));
    }

    private static long SaturatingAdd(long left, long right)
    {
        return right > long.MaxValue - left ? long.MaxValue : left + right;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static NumericResult<HarmonicEvaluationResult> Failure(string errorCode, string message)
    {
        return NumericResult<HarmonicEvaluationResult>.Failure(errorCode, message);
    }

    private static NumericResult<HarmonicEvaluationResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<HarmonicEvaluationResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private sealed class SingleCoordinateList(double coordinate) : IReadOnlyList<double>
    {
        public int Count => 1;

        public double this[int index] => index == 0
            ? coordinate
            : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<double> GetEnumerator()
        {
            yield return coordinate;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private struct ScaledCompensatedSum
    {
        private int _maximumExponent;
        private double _sum;
        private double _correction;

        public ScaledCompensatedSum()
        {
            _maximumExponent = int.MinValue;
            _sum = 0;
            _correction = 0;
        }

        public bool TryAddProduct(double firstFactor, double secondFactor)
        {
            if (!double.IsFinite(firstFactor) || !double.IsFinite(secondFactor))
            {
                return false;
            }

            if (firstFactor == 0 || secondFactor == 0)
            {
                return true;
            }

            int firstExponent = Math.ILogB(Math.Abs(firstFactor));
            int secondExponent = Math.ILogB(Math.Abs(secondFactor));
            double firstMantissa = Math.ScaleB(Math.Abs(firstFactor), -firstExponent);
            double secondMantissa = Math.ScaleB(Math.Abs(secondFactor), -secondExponent);
            double mantissa = firstMantissa * secondMantissa;
            int exponent = firstExponent + secondExponent;
            if (mantissa >= 2)
            {
                mantissa *= 0.5;
                exponent++;
            }
            else if (mantissa < 1)
            {
                mantissa *= 2;
                exponent--;
            }

            mantissa = Math.CopySign(mantissa, firstFactor);
            if (secondFactor < 0)
            {
                mantissa = -mantissa;
            }

            if (_maximumExponent == int.MinValue)
            {
                _maximumExponent = exponent;
            }
            else if (exponent > _maximumExponent)
            {
                int exponentDelta = _maximumExponent - exponent;
                _sum = Math.ScaleB(_sum, exponentDelta);
                _correction = Math.ScaleB(_correction, exponentDelta);
                _maximumExponent = exponent;
            }

            double normalizedTerm = Math.ScaleB(mantissa, exponent - _maximumExponent);
            double next = _sum + normalizedTerm;
            _correction += Math.Abs(_sum) >= Math.Abs(normalizedTerm)
                ? (_sum - next) + normalizedTerm
                : (normalizedTerm - next) + _sum;
            _sum = next;
            return double.IsFinite(_sum) && double.IsFinite(_correction);
        }

        public bool TryGetValue(out double value)
        {
            value = 0;
            if (_maximumExponent == int.MinValue)
            {
                return true;
            }

            double normalizedSum = _sum + _correction;
            if (!double.IsFinite(normalizedSum))
            {
                return false;
            }

            if (normalizedSum == 0)
            {
                return true;
            }

            value = Math.ScaleB(normalizedSum, _maximumExponent);
            return double.IsFinite(value) && value != 0;
        }
    }
}
