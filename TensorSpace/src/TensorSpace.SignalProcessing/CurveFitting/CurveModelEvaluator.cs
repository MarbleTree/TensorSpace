using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveModelEvaluator
{
    private const long BytesPerMegabyte = 1024L * 1024L;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public CurveModelEvaluator()
    {
    }

    internal CurveModelEvaluator(Func<string, TimeSpan> elapsedTimeProvider)
    {
        ArgumentNullException.ThrowIfNull(elapsedTimeProvider);
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<double> Evaluate(
        CurveModelSnapshot model,
        double coordinate,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<CurveEvaluationResult> batchResult = EvaluateManyCore(
            model,
            new SingleCoordinateList(coordinate),
            context,
            stopwatch,
            true);

        if (!batchResult.IsSuccess)
        {
            return NumericResult<double>.Failure(batchResult.ErrorCode, batchResult.ErrorMessage, batchResult.Warnings);
        }

        NumericResult<double> published = NumericResult<double>.Success(batchResult.Value.Values[0], batchResult.Warnings);

        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "scalar result completion");
        return executionFailure is null
            ? published
            : NumericResult<double>.Failure(executionFailure.ErrorCode, executionFailure.ErrorMessage);
    }

    public NumericResult<CurveEvaluationResult> EvaluateMany(
        CurveModelSnapshot model,
        IReadOnlyList<double> coordinates,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(coordinates);
        ArgumentNullException.ThrowIfNull(context);

        return EvaluateManyCore(model, coordinates, context, Stopwatch.StartNew(), false);
    }

    private NumericResult<CurveEvaluationResult> EvaluateManyCore(
        CurveModelSnapshot model,
        IReadOnlyList<double> coordinates,
        NumericContext context,
        Stopwatch stopwatch,
        bool scalarPath)
    {
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "evaluation preflight");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        if (model.Descriptor.ModelTypeId != CurveModelDescriptor.SupportedModelTypeId)
        {
            return Failure(CurveModelErrorCodes.UnsupportedModelType, "The snapshot model type is not supported by the curve model evaluator.");
        }

        if (!model.Descriptor.SchemaVersion.Equals(CurveModelDescriptor.Current.SchemaVersion))
        {
            return Failure(CurveModelErrorCodes.UnsupportedSchemaVersion, "The snapshot schema version is not supported by the curve model evaluator.");
        }

        // F133: capability handling is operation-specific. A snapshot may advertise either
        // evaluation operation, and each operation requires only the capability it exercises.
        string requiredCapability = scalarPath
            ? CurveModelDescriptor.ScalarEvaluationCapabilityId
            : CurveModelDescriptor.BatchEvaluationCapabilityId;
        if (!model.Descriptor.CapabilityIds.Contains(requiredCapability))
        {
            return Failure(
                CurveModelErrorCodes.UnsupportedFeature,
                $"The snapshot does not advertise the {requiredCapability} evaluation capability.");
        }

        int coordinateCount = coordinates.Count;
        if (coordinateCount < 0)
        {
            return Failure(CurveModelErrorCodes.InvalidCoordinate, "The coordinate collection reported a negative count.");
        }

        int degree = model.Parameters.Degree;
        int evaluationVersion = CurveResourceEstimator.SelectedEvaluationVersion(degree);
        long estimatedWork = scalarPath
            ? CurveResourceEstimator.ScalarEvaluationWork(degree)
            : CurveResourceEstimator.BatchEvaluationWork(coordinateCount, degree);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return Failure(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated evaluation work v{evaluationVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = scalarPath
            ? CurveResourceEstimator.ScalarEvaluationMemoryBytes()
            : CurveResourceEstimator.BatchEvaluationMemoryBytes(coordinateCount);
        long memoryBudgetBytes = SaturatingMultiply(context.Budget.MaxMemoryMegabytes, BytesPerMegabyte);
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return Failure(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated evaluation memory v{evaluationVersion} {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        executionFailure = CheckExecution(context, stopwatch, "coordinate allocation");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        double centerX = model.Parameters.CenterX;
        double scaleX = model.Parameters.ScaleX;
        double trainingXMin = model.Parameters.TrainingXMin;
        double trainingXMax = model.Parameters.TrainingXMax;
        ImmutableArray<double> coefficients = model.Parameters.Coefficients;

        ImmutableArray<double>.Builder evaluatedCoordinates = ImmutableArray.CreateBuilder<double>(coordinateCount);
        ImmutableArray<double>.Builder evaluatedValues = ImmutableArray.CreateBuilder<double>(coordinateCount);
        for (int index = 0; index < coordinateCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coordinate validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double x = coordinates[index];
            if (!double.IsFinite(x))
            {
                return Failure(CurveModelErrorCodes.InvalidCoordinate, $"The coordinate at position {index} is not finite.");
            }

            if (x < trainingXMin || x > trainingXMax)
            {
                return Failure(
                    CurveModelErrorCodes.ExtrapolationNotAllowed,
                    $"The coordinate {x:G17} lies outside the training domain [{trainingXMin:G17}, {trainingXMax:G17}]; extrapolation is not published in T7.1.");
            }

            if (!TryEvaluateNormalizedBasis(coefficients, (x - centerX) / scaleX, out double value))
            {
                return Failure(
                    CurveModelErrorCodes.NumericalFailure,
                    $"The model value at coordinate {x:G17} cannot be represented as a finite double.");
            }

            evaluatedCoordinates.Add(x);
            evaluatedValues.Add(value);
        }

        CurveEvaluationResult result = new(
            evaluatedCoordinates.MoveToImmutable(),
            evaluatedValues.MoveToImmutable(),
            model.Parameters.DependentUnit,
            model.Descriptor.ModelTypeId,
            model.Descriptor.SchemaVersion,
            0);

        // F131: the final checkpoint runs after the complete immutable result wrapper exists, so
        // an interrupted publication exposes no partial result.
        NumericResult<CurveEvaluationResult> published = NumericResult<CurveEvaluationResult>.Success(result);

        executionFailure = CheckExecution(context, stopwatch, "evaluation result publication");
        return executionFailure is null
            ? published
            : Fail(executionFailure);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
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
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static NumericResult<CurveEvaluationResult> Failure(string errorCode, string message)
    {
        return NumericResult<CurveEvaluationResult>.Failure(errorCode, message);
    }

    private static NumericResult<CurveEvaluationResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<CurveEvaluationResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    // T7.2 N-15: degree-dependent Horner with the accepted compensated-correction treatment generalized
    // to every Horner addition.
    private static bool TryEvaluateNormalizedPolynomial(ImmutableArray<double> coefficients, double coordinate, out double value)
    {
        value = 0;
        int degree = coefficients.Length - 1;
        if (degree < 0)
        {
            return false;
        }

        for (int index = 0; index <= degree; index++)
        {
            if (!double.IsFinite(coefficients[index]) || !double.IsFinite(coordinate))
            {
                return false;
            }
        }

        double accumulator = coefficients[degree];
        for (int column = degree - 1; column >= 0; column--)
        {
            double product = accumulator * coordinate;
            if (!double.IsFinite(product))
            {
                return false;
            }

            double sum = coefficients[column] + product;
            if (!double.IsFinite(sum))
            {
                return false;
            }

            double correction = (coefficients[column] - sum) + product;
            accumulator = sum + correction;
            if (!double.IsFinite(accumulator))
            {
                return false;
            }
        }

        value = accumulator;
        return double.IsFinite(value);
    }

    // T7.2 N-15: the accepted degree-one specialization is retained so accepted degree-one evaluation
    // stays bit-identical.
    private static bool TryEvaluateNormalizedBasis(ImmutableArray<double> coefficients, double coordinate, out double value)
    {
        if (coefficients.Length == 2)
        {
            return TryEvaluateNormalizedLinear(coefficients[0], coefficients[1], coordinate, out value);
        }

        return TryEvaluateNormalizedPolynomial(coefficients, coordinate, out value);
    }

    private static bool TryEvaluateNormalizedLinear(double intercept, double slope, double coordinate, out double value)
    {
        value = 0;
        if (!double.IsFinite(intercept) || !double.IsFinite(slope) || !double.IsFinite(coordinate))
        {
            return false;
        }

        if (slope == 0)
        {
            value = intercept;
            return true;
        }

        double product = slope * coordinate;
        if (!double.IsFinite(product))
        {
            return false;
        }

        double sum = intercept + product;
        if (!double.IsFinite(sum))
        {
            return false;
        }

        double correction = (intercept - sum) + product;
        value = sum + correction;
        return double.IsFinite(value);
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
}
