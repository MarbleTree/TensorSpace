using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveModelEvaluator
{
    private const long BytesPerMegabyte = 1024L * 1024L;

    // T7.3: the binary64 exponent limits the bounded prescale of N-6a is chosen against.
    private const int MaxSignificandExponent = 1023;
    private const int MinNormalExponent = -1022;
    private const int MinSubnormalExponent = -1074;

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
            true,
            new CurveEvaluationOptions());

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

    // T7.3 P-3: the options-free forms above are not replaced by an optional-parameter extension; each
    // gains a SEPARATE overload. P-6c is superseded by the accepted entry-point argument validation,
    // so a null options reference is rejected with ArgumentNullException after the accepted null probes
    // and before the derivative-order check and the execution preflight.
    public NumericResult<double> Evaluate(
        CurveModelSnapshot model,
        double coordinate,
        NumericContext context,
        CurveEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<CurveEvaluationResult> batchResult = EvaluateManyCore(
            model,
            new SingleCoordinateList(coordinate),
            context,
            stopwatch,
            true,
            options);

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

        return EvaluateManyCore(model, coordinates, context, Stopwatch.StartNew(), false, new CurveEvaluationOptions());
    }

    public NumericResult<CurveEvaluationResult> EvaluateMany(
        CurveModelSnapshot model,
        IReadOnlyList<double> coordinates,
        NumericContext context,
        CurveEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(coordinates);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        return EvaluateManyCore(model, coordinates, context, Stopwatch.StartNew(), false, options);
    }

    // T7.3 P-4: the derivative surface is scalar only; there is no batch derivative overload.
    public NumericResult<double> EvaluateDerivative(
        CurveModelSnapshot model,
        double coordinate,
        int order,
        NumericContext context,
        CurveEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        // P-6 row 2 / P-7: the derivative-order check has exactly one position, immediately after the
        // null probes and before the execution preflight, so an invalid order cannot be masked by an
        // unsupported model type, a budget rejection or any coordinate condition.
        if (order != 1 && order != 2)
        {
            throw new ArgumentOutOfRangeException(nameof(order), order, "Derivative order must be 1 or 2.");
        }

        return EvaluateDerivativeCore(model, coordinate, order, context, Stopwatch.StartNew(), options);
    }

    private NumericResult<CurveEvaluationResult> EvaluateManyCore(
        CurveModelSnapshot model,
        IReadOnlyList<double> coordinates,
        NumericContext context,
        Stopwatch stopwatch,
        bool scalarPath,
        CurveEvaluationOptions options)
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
        bool allowExtrapolation = options.AllowExtrapolation;

        // R-1/R-3: with the default policy the accepted v2/v3 selection and the accepted figures are
        // used byte-for-byte, so every accepted boundary test still observes the accepted version.
        int evaluationVersion = CurveResourceEstimator.SelectedEstimateVersion(degree, 0, allowExtrapolation);
        long estimatedWork = scalarPath
            ? (allowExtrapolation
                ? CurveResourceEstimator.ScalarExtrapolationWork(degree)
                : CurveResourceEstimator.ScalarEvaluationWork(degree))
            : (allowExtrapolation
                ? CurveResourceEstimator.BatchExtrapolationWork(coordinateCount, degree)
                : CurveResourceEstimator.BatchEvaluationWork(coordinateCount, degree));
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return Failure(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated evaluation work v{evaluationVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = scalarPath
            ? (allowExtrapolation
                ? CurveResourceEstimator.ScalarExtrapolationMemoryBytes()
                : CurveResourceEstimator.ScalarEvaluationMemoryBytes())
            : (allowExtrapolation
                ? CurveResourceEstimator.BatchExtrapolationMemoryBytes(coordinateCount)
                : CurveResourceEstimator.BatchEvaluationMemoryBytes(coordinateCount));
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
        int extrapolatedCoordinateCount = 0;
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

            // X-1/X-3/P-9: the domain test is a pure inclusive comparison against the published
            // interval, so it never overflows and never depends on ScaleX. No coordinate is clamped.
            bool extrapolated = x < trainingXMin || x > trainingXMax;
            if (extrapolated && !allowExtrapolation)
            {
                return Failure(
                    CurveModelErrorCodes.ExtrapolationNotAllowed,
                    $"The coordinate {x:G17} lies outside the training domain [{trainingXMin:G17}, {trainingXMax:G17}]; extrapolation is not allowed by the evaluation policy.");
            }

            // F157: the fallback eligibility is the conjunction of the policy, the out-of-domain
            // comparison and a nonfinite accepted subtraction, so an in-domain coordinate whose
            // accepted normalization overflows keeps the accepted numerical failure.
            if (!TryNormalizeCoordinate(x, centerX, scaleX, allowExtrapolation, extrapolated, out double normalizedCoordinate))
            {
                return Failure(
                    CurveModelErrorCodes.NumericalFailure,
                    $"The normalized coordinate at coordinate {x:G17} cannot be represented as a finite double.");
            }

            if (!TryEvaluateNormalizedBasis(coefficients, normalizedCoordinate, out double value))
            {
                return Failure(
                    CurveModelErrorCodes.NumericalFailure,
                    $"The model value at coordinate {x:G17} cannot be represented as a finite double.");
            }

            evaluatedCoordinates.Add(x);
            evaluatedValues.Add(value);

            // X-5: only successful evaluations outside the inclusive interval are counted.
            if (extrapolated)
            {
                extrapolatedCoordinateCount++;
            }
        }

        CurveEvaluationResult result = new(
            evaluatedCoordinates.MoveToImmutable(),
            evaluatedValues.MoveToImmutable(),
            model.Parameters.DependentUnit,
            model.Descriptor.ModelTypeId,
            model.Descriptor.SchemaVersion,
            extrapolatedCoordinateCount);

        // P-13: the warning is attached once per result, never per coordinate, and never to a result
        // whose count is zero.
        NumericWarning[] extrapolationWarnings = extrapolatedCoordinateCount == 0
            ? []
            : [new NumericWarning(
                CurveModelErrorCodes.ExtrapolationEvaluated,
                "One or more coordinates were evaluated by mathematical extrapolation; no predictive accuracy is implied.")];

        // F131: the final checkpoint runs after the complete immutable result wrapper exists, so
        // an interrupted publication exposes no partial result.
        NumericResult<CurveEvaluationResult> published = NumericResult<CurveEvaluationResult>.Success(result, extrapolationWarnings);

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

    // T7.3 R-7: the derivative checkpoint sequence is evaluation preflight, coordinate validation,
    // derivative evaluation, scalar result completion. There is no coordinate allocation site because
    // no coordinate array is allocated (R-8: the surface publishes a complete result or nothing).
    private NumericResult<double> EvaluateDerivativeCore(
        CurveModelSnapshot model,
        double coordinate,
        int order,
        NumericContext context,
        Stopwatch stopwatch,
        CurveEvaluationOptions options)
    {
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "evaluation preflight");
        if (executionFailure is not null)
        {
            return FailScalar(executionFailure);
        }

        if (model.Descriptor.ModelTypeId != CurveModelDescriptor.SupportedModelTypeId)
        {
            return FailScalar(
                CurveModelErrorCodes.UnsupportedModelType,
                "The snapshot model type is not supported by the curve model evaluator.");
        }

        if (!model.Descriptor.SchemaVersion.Equals(CurveModelDescriptor.Current.SchemaVersion))
        {
            return FailScalar(
                CurveModelErrorCodes.UnsupportedSchemaVersion,
                "The snapshot schema version is not supported by the curve model evaluator.");
        }

        // P-10: capability validation is operation-specific; the derivative order is already fixed to
        // {1, 2} by the eager entry-point check, so no second order check exists here.
        string requiredCapability = order == 1
            ? CurveModelDescriptor.FirstDerivativeCapabilityId
            : CurveModelDescriptor.SecondDerivativeCapabilityId;
        if (!model.Descriptor.CapabilityIds.Contains(requiredCapability))
        {
            return FailScalar(
                CurveModelErrorCodes.UnsupportedFeature,
                $"The snapshot does not advertise the {requiredCapability} evaluation capability.");
        }

        int degree = model.Parameters.Degree;
        bool allowExtrapolation = options.AllowExtrapolation;
        int estimateVersion = CurveResourceEstimator.SelectedEstimateVersion(degree, order, allowExtrapolation);
        long estimatedWork = CurveResourceEstimator.ScalarDerivativeWork(degree, order)
            + (allowExtrapolation ? CurveResourceEstimator.ExtrapolationExtraWorkPerCoordinate : 0L);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return FailScalar(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated derivative evaluation work v{estimateVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = CurveResourceEstimator.ScalarDerivativeMemoryBytes(degree, order);
        long memoryBudgetBytes = SaturatingMultiply(context.Budget.MaxMemoryMegabytes, BytesPerMegabyte);
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return FailScalar(
                CurveModelErrorCodes.ResourceBudgetExceeded,
                $"Estimated derivative evaluation memory v{estimateVersion} {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        executionFailure = CheckExecution(context, stopwatch, "coordinate validation");
        if (executionFailure is not null)
        {
            return FailScalar(executionFailure);
        }

        // X-2/P-8: a nonfinite coordinate is always curve.invalid_coordinate, in every policy mode.
        if (!double.IsFinite(coordinate))
        {
            return FailScalar(
                CurveModelErrorCodes.InvalidCoordinate,
                "The derivative coordinate is not finite.");
        }

        // X-7: the same domain policy applies to the derivative surface.
        bool extrapolated = coordinate < model.Parameters.TrainingXMin || coordinate > model.Parameters.TrainingXMax;
        if (extrapolated && !allowExtrapolation)
        {
            return FailScalar(
                CurveModelErrorCodes.ExtrapolationNotAllowed,
                $"The derivative coordinate {coordinate:G17} lies outside the training domain [{model.Parameters.TrainingXMin:G17}, {model.Parameters.TrainingXMax:G17}]; extrapolation is not allowed by the evaluation policy.");
        }

        if (!TryNormalizeCoordinate(coordinate, model.Parameters.CenterX, model.Parameters.ScaleX, allowExtrapolation, extrapolated, out double normalizedCoordinate))
        {
            return FailScalar(
                CurveModelErrorCodes.NumericalFailure,
                $"The normalized coordinate at derivative coordinate {coordinate:G17} cannot be represented as a finite double.");
        }

        executionFailure = CheckExecution(context, stopwatch, "derivative evaluation");
        if (executionFailure is not null)
        {
            return FailScalar(executionFailure);
        }

        if (!TryEvaluateDerivative(
            model.Parameters.Coefficients,
            order,
            normalizedCoordinate,
            model.Parameters.ScaleX,
            out double derivative,
            out string failureReason,
            out bool nonzeroUnderflow))
        {
            string message = $"The derivative of order {order} at coordinate {coordinate:G17} cannot be represented; {failureReason}.";
            return nonzeroUnderflow
                ? NumericResult<double>.Failure(
                    CurveModelErrorCodes.NumericalFailure,
                    message,
                    [new NumericWarning(
                        CurveModelErrorCodes.NonzeroUnderflow,
                        "A nonzero derivative quantity rounded to a value that is not representable as nonzero.")])
                : NumericResult<double>.Failure(CurveModelErrorCodes.NumericalFailure, message);
        }

        // P-13/X-7: the scalar derivative surface has no count field, so the warning is the indicator.
        NumericWarning[] extrapolationWarnings = extrapolated
            ? [new NumericWarning(
                CurveModelErrorCodes.ExtrapolationEvaluated,
                "One or more coordinates were evaluated by mathematical extrapolation; no predictive accuracy is implied.")]
            : [];

        NumericResult<double> published = NumericResult<double>.Success(derivative, extrapolationWarnings);

        executionFailure = CheckExecution(context, stopwatch, "scalar result completion");
        return executionFailure is null
            ? published
            : FailScalar(executionFailure);
    }

    private static NumericResult<double> FailScalar(string errorCode, string message)
    {
        return NumericResult<double>.Failure(errorCode, message);
    }

    private static NumericResult<double> FailScalar(NumericResult<bool> failure)
    {
        return NumericResult<double>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    // N-1/N-2: the accepted two-step normalization z = rnd(rnd(x - CenterX)/ScaleX) is preserved
    // unchanged. X-9/F157: the overflow-aware fallback is eligible only when all three conditions
    // hold - the policy explicitly allows extrapolation, the coordinate is outside the inclusive
    // training interval, and the accepted subtraction rnd(x - CenterX) is itself nonfinite. A
    // nonfinite quotient that follows a finite subtraction keeps the accepted numerical-failure
    // behavior, and an in-domain coordinate is never made eligible merely because extrapolation
    // was allowed.
    private static bool TryNormalizeCoordinate(
        double x,
        double centerX,
        double scaleX,
        bool allowExtrapolation,
        bool outsideTrainingInterval,
        out double normalized)
    {
        double delta = x - centerX;
        if (double.IsFinite(delta))
        {
            double quotient = delta / scaleX;
            if (double.IsFinite(quotient))
            {
                normalized = quotient;
                return true;
            }

            // N-2: the accepted subtraction is representable, so the accepted quotient is the
            // failure and no rescaled fallback is attempted (F157).
            normalized = 0;
            return false;
        }

        normalized = 0;
        return allowExtrapolation
            && outsideTrainingInterval
            && TryRescaleNormalizedDifference(x, centerX, scaleX, out normalized);
    }

    // X-9: both operands are multiplied by the same exact power of two, the scaled difference is
    // formed, and the factor is folded into the exponent bookkeeping of one overflow-aware quotient,
    // so the difference is never materialized at its true magnitude. t = 1 always suffices because
    // the difference of two binary64 values is bounded by 2 * DBL_MAX.
    private static bool TryRescaleNormalizedDifference(
        double x,
        double centerX,
        double scaleX,
        out double normalized)
    {
        normalized = 0;
        for (int shift = 1; shift <= 2; shift++)
        {
            double scaledX = Math.ScaleB(x, -shift);
            double scaledCenter = Math.ScaleB(centerX, -shift);
            if (!double.IsFinite(scaledX) || !double.IsFinite(scaledCenter))
            {
                continue;
            }

            if (Math.ScaleB(scaledX, shift) != x || Math.ScaleB(scaledCenter, shift) != centerX)
            {
                continue;
            }

            double delta = scaledX - scaledCenter;
            if (!double.IsFinite(delta))
            {
                continue;
            }

            bool underflow = false;
            if (TryRescaleProductQuotientPower(delta, scaleX, 1, -shift, out double quotient, out underflow))
            {
                normalized = quotient;
                return true;
            }
        }

        return false;
    }

    // N-6: the curve-local exponent-aware scaling sibling of the accepted TryRescaleProductQuotient
    // (D-23). The accepted single-quotient primitive in CurveRegressor is untouched and is never
    // called from this surface; the harmonic helper is never referenced. order mantissa-only
    // divisions, integer exponent bookkeeping and ONE final ScaleB at the target exponent, so 1/s,
    // 1/s^2 and s^2 are never formed and no intermediate is rounded at a subnormal exponent (N-5).
    private static bool TryRescaleProductQuotientPower(
        double value,
        double scale,
        int order,
        int exponentOffset,
        out double result,
        out bool underflow)
    {
        result = 0;
        underflow = false;

        // N-10: an exact zero is accepted as zero; it is never classified as an underflow.
        if (value == 0)
        {
            return true;
        }

        if (!double.IsFinite(value) || !double.IsFinite(scale) || scale <= 0)
        {
            return false;
        }

        double magnitude = Math.Abs(value);
        int valueExponent = Math.ILogB(magnitude);
        double mantissa = Math.ScaleB(magnitude, -valueExponent);
        int scaleExponent = Math.ILogB(scale);
        double scaleMantissa = Math.ScaleB(scale, -scaleExponent);
        for (int step = 0; step < order; step++)
        {
            mantissa = mantissa / scaleMantissa;
            if (!double.IsFinite(mantissa))
            {
                return false;
            }
        }

        int exponent = valueExponent - exponentOffset - (order * scaleExponent);
        result = Math.ScaleB(Math.CopySign(mantissa, value), exponent);
        if (!double.IsFinite(result))
        {
            return false;
        }

        // N-10: the rejection boundary is the correctly rounded result, so a nonzero value whose
        // rounded binary64 is zero is an underflow, not a published zero.
        if (result == 0)
        {
            underflow = true;
            return false;
        }

        return true;
    }

    // N-3…N-6r: the derivative kernel. The structural-zero case is detected before any scaling (N-7),
    // the coefficient sequence uses exact integer factors with a checked product (N-3), the recurrence
    // is the accepted Horner structure with intermediate-underflow detection (N-4, N-6r), the bounded
    // prescale shift comes from the exponents of the recurrence products (N-6a), and the published
    // value is rescaled into original coordinate units (N-5, N-6).
    private static bool TryEvaluateDerivative(
        ImmutableArray<double> coefficients,
        int order,
        double z,
        double scale,
        out double value,
        out string reason,
        out bool nonzeroUnderflow)
    {
        value = 0;
        reason = "";
        nonzeroUnderflow = false;

        int termCount = coefficients.Length;
        int retained = termCount - order;
        if (retained <= 0)
        {
            // N-7: a degree below the order is the zero polynomial.
            return true;
        }

        // N-7: the derivative of order k is structurally zero exactly when every coefficient at or
        // above k is zero; that case publishes exactly 0 and attempts no recurrence and no quotient.
        bool structurallyZero = true;
        for (int column = order; column < termCount; column++)
        {
            if (coefficients[column] != 0)
            {
                structurallyZero = false;
                break;
            }
        }

        if (structurallyZero)
        {
            return true;
        }

        if (!double.IsFinite(z))
        {
            reason = "derivative recurrence overflow";
            return false;
        }

        // N-3: d[i] = rnd(c[i+k] * (i+k)!/i!). The index of the RESULT is the target power, so the
        // sequence is p - k long and d[0] comes from c[k]. The factor is exact at the supported
        // degree ceiling (at most 62 * 61 for order 2) but the product is still checked.
        double[] sequence = new double[retained];
        for (int index = 0; index < retained; index++)
        {
            int column = index + order;
            long factor = order == 1
                ? column
                : (long)column * (column - 1L);
            double product = coefficients[column] * (double)factor;
            if (!double.IsFinite(product))
            {
                reason = "coefficient/index product not representable";
                return false;
            }

            sequence[index] = product;
        }

        // N-6a: the bounded prescale, verified exact. Multiplying a binary64 by a power of two is
        // exact, so the accepted recurrence runs on exactly rescaled operands; a shift that is not
        // exact for every coefficient is abandoned and the unscaled sequence is used with an applied
        // shift of zero.
        int shift = PrescaleShift(sequence, z);
        double[] attempt = sequence;
        if (shift != 0)
        {
            double[] rescaled = new double[sequence.Length];
            bool exact = true;
            for (int index = 0; index < sequence.Length; index++)
            {
                double rescaledValue = Math.ScaleB(sequence[index], shift);
                if (!double.IsFinite(rescaledValue) || Math.ScaleB(rescaledValue, -shift) != sequence[index])
                {
                    exact = false;
                    break;
                }

                rescaled[index] = rescaledValue;
            }

            if (exact)
            {
                attempt = rescaled;
            }
            else
            {
                shift = 0;
            }
        }

        bool finite = TryEvaluateNormalizedBasisTracked(attempt, z, out double recurrence, out bool underflow);

        // N-6r: exactly one unscaled retry, reached only when the prescaled attempt is rejected and
        // only when the applied shift actually differs, so an identical unscaled attempt is never
        // repeated. The retry reuses the sequence and allocates nothing.
        if ((!finite || underflow) && shift != 0)
        {
            bool retryFinite = TryEvaluateNormalizedBasisTracked(sequence, z, out double retryValue, out bool retryUnderflow);
            if (retryFinite && !retryUnderflow)
            {
                finite = true;
                recurrence = retryValue;
                underflow = false;
                shift = 0;
            }
        }

        if (!finite)
        {
            reason = "derivative recurrence overflow";
            return false;
        }

        // N-6r: a nonzero product that rounded to zero is a detected numerical event, so the request is
        // classified rather than published; the final recurrence value being nonzero is not permission to
        // publish, and a computed zero with no event is a numerical result (N-8 cancellation).
        if (underflow)
        {
            reason = "derivative intermediate underflow";
            nonzeroUnderflow = true;
            return false;
        }

        if (!TryRescaleProductQuotientPower(recurrence, scale, order, shift, out value, out nonzeroUnderflow))
        {
            reason = nonzeroUnderflow
                ? "derivative scaling underflow"
                : "derivative scaling overflow";
            value = 0;
            return false;
        }

        return true;
    }

    // N-6a: the prescale window over the exponents of the recurrence PRODUCTS t_i = ILogB(d[i]) +
    // i * ILogB(zhat). shift_min keeps every nonzero product away from rounding to zero and shift_max
    // keeps every product and partial sum below DBL_MAX; when shift_min exceeds shift_max no safe
    // prescale exists and the bounded unscaled path is used.
    private static int PrescaleShift(double[] sequence, double z)
    {
        int zExponent = z == 0 ? 0 : Math.ILogB(z);
        int termCount = 0;
        int minTerm = int.MaxValue;
        int maxTerm = int.MinValue;
        for (int index = 0; index < sequence.Length; index++)
        {
            if (sequence[index] == 0)
            {
                continue;
            }

            int term = Math.ILogB(sequence[index]) + (index * zExponent);
            termCount++;
            minTerm = term < minTerm ? term : minTerm;
            maxTerm = term > maxTerm ? term : maxTerm;
        }

        if (termCount == 0)
        {
            return 0;
        }

        int headroom = 0;
        while ((1 << headroom) < termCount)
        {
            headroom++;
        }

        int shiftMin = Math.Max(0, MinSubnormalExponent - minTerm);
        int shiftMax = MaxSignificandExponent - (maxTerm + headroom);
        if (shiftMin > shiftMax)
        {
            return 0;
        }

        int normalTarget = Math.Max(0, MinNormalExponent - minTerm);
        return Math.Min(Math.Max(shiftMin, normalTarget), shiftMax);
    }

    // N-4/N-6r: the accepted Horner structure of TryEvaluateNormalizedBasis above, with the
    // intermediate-underflow event detected at the multiply itself (both operands nonzero, result
    // zero). The accepted value-evaluation recurrence is not modified.
    private static bool TryEvaluateNormalizedBasisTracked(
        double[] coefficients,
        double coordinate,
        out double value,
        out bool underflow)
    {
        if (coefficients.Length == 2)
        {
            return TryEvaluateNormalizedLinearTracked(coefficients[0], coefficients[1], coordinate, out value, out underflow);
        }

        return TryEvaluateNormalizedPolynomialTracked(coefficients, coordinate, out value, out underflow);
    }

    private static bool TryEvaluateNormalizedLinearTracked(
        double intercept,
        double slope,
        double coordinate,
        out double value,
        out bool underflow)
    {
        value = 0;
        underflow = false;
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

        if (product == 0 && coordinate != 0)
        {
            underflow = true;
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

    private static bool TryEvaluateNormalizedPolynomialTracked(
        double[] coefficients,
        double coordinate,
        out double value,
        out bool underflow)
    {
        value = 0;
        underflow = false;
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

            if (product == 0 && accumulator != 0 && coordinate != 0)
            {
                underflow = true;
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
