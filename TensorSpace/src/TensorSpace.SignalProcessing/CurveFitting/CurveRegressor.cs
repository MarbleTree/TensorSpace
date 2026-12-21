using System.Collections.Immutable;
using System.Diagnostics;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;
using MathNet.Numerics.LinearAlgebra.Factorization;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveRegressor
{
    private const long BytesPerMegabyte = 1024L * 1024L;

    // The unbiased exponent of the smallest positive normal binary64 value.
    private const int MinimumNormalBinaryExponent = -1022;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public CurveRegressor()
    {
    }

    internal CurveRegressor(Func<string, TimeSpan> elapsedTimeProvider)
    {
        ArgumentNullException.ThrowIfNull(elapsedTimeProvider);
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public static AlgorithmDescriptor AlgorithmDescriptor { get; } = new(
        "tensorspace.signal-processing.curve-fitting",
        new Version(1, 0, 0),
        AlgorithmCapability.Fit,
        "Degree-one ordinary least-squares regression on arbitrary numerical coordinates",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    public NumericResult<CurveFitResult> Fit(
        ObservationSet observations,
        CurveFitOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        return FitShared(observations, options, context, Stopwatch.StartNew(), null);
    }

    public CurveFitAttempt Attempt(
        ObservationSet observations,
        CurveFitOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        CurveFitTrace trace = new();
        NumericResult<CurveFitResult> fit = FitShared(observations, options, context, stopwatch, trace);
        if (!fit.IsSuccess && IsExecutionControlFailure(fit.ErrorCode))
        {
            return BuildAttempt(fit, trace);
        }

        CurveFitAttempt attempt = BuildAttempt(fit, trace);
        NumericResult<bool>? publicationFailure = CheckExecution(context, stopwatch, "attempt publication");
        return publicationFailure is null
            ? attempt
            : BuildAttempt(Fail(publicationFailure), trace);
    }

    private NumericResult<CurveFitResult> FitShared(
        ObservationSet observations,
        CurveFitOptions options,
        NumericContext context,
        Stopwatch stopwatch,
        CurveFitTrace? trace)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        bool attemptWrapper = trace is not null;
        MarkStage(trace, CurveFitFailureStage.InputValidation);

        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "preflight");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        if (options.Degree != 1)
        {
            MarkStage(trace, CurveFitFailureStage.DegreeRejection);
            return Failure(
                CurveFitErrorCodes.InvalidDegree,
                $"T7.1 publishes degree 1 only; degree {options.Degree} is not implemented at this stage.");
        }

        int sampleCount = observations.Count;
        if (sampleCount < 2)
        {
            MarkStage(trace, CurveFitFailureStage.InsufficientSamples);
            return Failure(
                CurveFitErrorCodes.InsufficientSamples,
                $"A degree-one fit requires at least 2 observations; {sampleCount} were supplied.");
        }

        long estimatedWork = attemptWrapper
            ? CurveResourceEstimator.AttemptWork(sampleCount)
            : CurveResourceEstimator.FitWork(sampleCount);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            MarkStage(trace, CurveFitFailureStage.ResourceBudget);
            return Failure(
                CurveFitErrorCodes.ResourceBudgetExceeded,
                $"Estimated fit work v{CurveResourceEstimator.EstimateVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = attemptWrapper
            ? CurveResourceEstimator.AttemptMemoryBytes(sampleCount)
            : CurveResourceEstimator.FitMemoryBytes(sampleCount);
        long memoryBudgetBytes = SaturatingMultiply(context.Budget.MaxMemoryMegabytes, BytesPerMegabyte);
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            MarkStage(trace, CurveFitFailureStage.ResourceBudget);
            return Failure(
                CurveFitErrorCodes.ResourceBudgetExceeded,
                $"Estimated fit memory v{CurveResourceEstimator.EstimateVersion} {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        ImmutableArray<double> independent = observations.IndependentValues;
        ImmutableArray<double> dependent = observations.DependentValues;
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "input validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (double.IsNaN(independent[index]) || double.IsNaN(dependent[index]))
            {
                return Failure(
                    CurveFitErrorCodes.MissingObservation,
                    $"The observation at index {index} is missing.");
            }

            if (!double.IsFinite(independent[index]) || !double.IsFinite(dependent[index]))
            {
                return Failure(
                    CurveFitErrorCodes.NonFiniteInput,
                    $"The observation at index {index} is not finite.");
            }
        }

        MarkStage(trace, CurveFitFailureStage.CoordinateNormalization);
        executionFailure = CheckExecution(context, stopwatch, "coordinate normalization");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        double trainingXMin = independent[0];
        double trainingXMax = independent[0];
        for (int index = 1; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "training coordinate bounds");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            trainingXMin = Math.Min(trainingXMin, independent[index]);
            trainingXMax = Math.Max(trainingXMax, independent[index]);
        }

        double centerX = trainingXMin < 0 && trainingXMax > 0
            ? (trainingXMin + trainingXMax) / 2
            : trainingXMin + ((trainingXMax - trainingXMin) / 2);
        if (!double.IsFinite(centerX))
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The normalized-abscissa center is not finite.");
        }

        double scale = Math.Max(Math.Abs(trainingXMin - centerX), Math.Abs(trainingXMax - centerX));
        if (!double.IsFinite(scale))
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The normalized-abscissa scale is not finite.");
        }

        if (scale == 0)
        {
            string degenerateMessage = "All training coordinates are identical; the normalized design is rank deficient.";
            return Failure(
                CurveFitErrorCodes.RankDeficient,
                degenerateMessage,
                [new NumericWarning(CurveFitErrorCodes.RankDeficient, degenerateMessage)]);
        }

        ImmutableArray<double>.Builder normalizedCoordinates = ImmutableArray.CreateBuilder<double>(sampleCount);
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coordinate normalization");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double normalizedCoordinate = (independent[index] - centerX) / scale;
            if (!double.IsFinite(normalizedCoordinate)
                || normalizedCoordinate < -1
                || normalizedCoordinate > 1)
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"The normalized coordinate at index {index} lies outside the unit interval.");
            }

            normalizedCoordinates.Add(normalizedCoordinate);
        }

        ImmutableArray<double> normalizedAbscissa = normalizedCoordinates.MoveToImmutable();

        const int parameterCount = 2;
        DenseMatrix design = DenseMatrix.Create(sampleCount, parameterCount, 0);
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "design matrix population");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            design[index, 0] = 1;
            design[index, 1] = normalizedAbscissa[index];
        }

        double[] columnNorms = new double[parameterCount];
        for (int column = 0; column < parameterCount; column++)
        {
            double columnScale = 0;
            double columnSumSquares = 1;
            for (int row = 0; row < sampleCount; row++)
            {
                executionFailure = CheckExecution(context, stopwatch, "design-column norm calculation");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                double absoluteValue = Math.Abs(design[row, column]);
                if (absoluteValue == 0)
                {
                    continue;
                }

                if (columnScale < absoluteValue)
                {
                    double ratio = columnScale / absoluteValue;
                    columnSumSquares = 1 + (columnSumSquares * ratio * ratio);
                    columnScale = absoluteValue;
                }
                else
                {
                    double ratio = absoluteValue / columnScale;
                    columnSumSquares += ratio * ratio;
                }
            }

            if (!CurveFitPolicy.TryNormalizedDesignColumnNorm(columnScale, columnSumSquares, out double columnNorm))
            {
                string columnMessage = $"Design column {column} has a zero or non-finite scaled Euclidean norm.";
                return Failure(
                    CurveFitErrorCodes.RankDeficient,
                    columnMessage,
                    [new NumericWarning(CurveFitErrorCodes.RankDeficient, $"Design column {column} cannot be normalized.")]);
            }

            columnNorms[column] = columnNorm;
        }

        for (int row = 0; row < sampleCount; row++)
        {
            executionFailure = CheckExecution(context, stopwatch, "design-column normalization");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            for (int column = 0; column < parameterCount; column++)
            {
                double normalizedValue = design[row, column] / columnNorms[column];
                if (!double.IsFinite(normalizedValue))
                {
                    return Failure(
                        CurveFitErrorCodes.NumericalFailure,
                        $"Normalized design entry ({row}, {column}) is not finite.");
                }

                design[row, column] = normalizedValue;
            }
        }

        MarkStage(trace, CurveFitFailureStage.Factorization);
        executionFailure = CheckExecution(context, stopwatch, "QR factorization dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        QR<double> factorization;
        try
        {
            factorization = design.QR(QRMethod.Thin);
        }
        catch (ArgumentException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The QR factorization rejected the normalized curve design matrix.");
        }
        catch (InvalidOperationException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The QR factorization could not process the normalized curve design matrix.");
        }

        executionFailure = CheckExecution(context, stopwatch, "QR factorization completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Matrix<double> upper = factorization.R;
        executionFailure = CheckExecution(context, stopwatch, "SVD dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Svd<double> singularValueDecomposition;
        try
        {
            singularValueDecomposition = upper.Svd(computeVectors: false);
        }
        catch (ArgumentException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "Math.NET SVD rejected the triangular QR factor.");
        }
        catch (InvalidOperationException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "Math.NET SVD could not process the triangular QR factor.");
        }

        executionFailure = CheckExecution(context, stopwatch, "SVD completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        MarkStage(trace, CurveFitFailureStage.SingularValueValidation);
        Vector<double> singularValues = singularValueDecomposition.S;
        if (singularValues.Count != parameterCount)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "Math.NET SVD returned an unexpected number of singular values.");
        }

        double sigmaMinimum = double.PositiveInfinity;
        double sigmaMaximum = 0;
        for (int index = 0; index < singularValues.Count; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "SVD singular-value validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double singularValue = singularValues[index];
            if (!double.IsFinite(singularValue) || singularValue < 0)
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"SVD returned an invalid singular value at index {index}.");
            }

            sigmaMinimum = Math.Min(sigmaMinimum, singularValue);
            sigmaMaximum = Math.Max(sigmaMaximum, singularValue);
        }

        double rankTolerance = CurveFitPolicy.RankTolerance(sampleCount, parameterCount, sigmaMaximum);
        if (!double.IsFinite(rankTolerance))
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The numerical-rank threshold is not finite.");
        }

        int numericalRank = 0;
        for (int index = 0; index < singularValues.Count; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "numerical-rank classification");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (CurveFitPolicy.CountSingularValue(singularValues[index], rankTolerance))
            {
                numericalRank++;
            }
        }

        if (trace is not null)
        {
            trace.RankComputed = true;
            trace.NumericalRank = numericalRank;
            trace.RankTolerance = rankTolerance;
        }

        MarkStage(trace, CurveFitFailureStage.RankRejection);
        if (numericalRank < parameterCount)
        {
            string rankMessage = $"Normalized design numerical rank is {numericalRank} of {parameterCount}; singular-value threshold is {rankTolerance:G17}.";
            return Failure(
                CurveFitErrorCodes.RankDeficient,
                rankMessage,
                [new NumericWarning(CurveFitErrorCodes.RankDeficient, rankMessage)]);
        }

        MarkStage(trace, CurveFitFailureStage.ConditionRejection);
        double conditionNumber = CurveFitPolicy.ConditionNumber(sigmaMaximum, sigmaMinimum);
        if (!double.IsFinite(conditionNumber))
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The full-rank normalized design condition number is not finite.");
        }

        if (trace is not null)
        {
            trace.ConditionNumberAvailable = true;
            trace.ConditionNumber = conditionNumber;
        }

        double illConditioningThreshold = CurveFitPolicy.IllConditioningThreshold();
        bool isIllConditioned = CurveFitPolicy.IllConditioned(conditionNumber, illConditioningThreshold);
        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        if (isIllConditioned)
        {
            string illConditioningMessage = $"Normalized design condition number {conditionNumber:G17} exceeds the threshold {illConditioningThreshold:G17}.";
            if (options.IllConditioningPolicy == IllConditioningPolicy.Reject)
            {
                return Failure(
                    CurveFitErrorCodes.IllConditioned,
                    illConditioningMessage,
                    [new NumericWarning(CurveFitErrorCodes.IllConditioned, $"Numerical rank is {numericalRank} of {parameterCount}; {illConditioningMessage}")]);
            }

            warnings.Add(new NumericWarning(CurveFitErrorCodes.IllConditioned, illConditioningMessage));
        }

        MarkStage(trace, CurveFitFailureStage.LeastSquaresSolve);
        executionFailure = CheckExecution(context, stopwatch, "QR least-squares solve dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        // F120/F127/F134: the responses are scaled by a power of two before the solve so the
        // Q-transposed accumulation cannot overflow for extreme finite responses and cannot lose
        // precision when every response is subnormal. The scale is undone by the overflow-aware
        // coefficient recovery below, so the published normalized-basis coefficients are
        // unaffected by the scaling.
        double responseMagnitude = 0;
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "response magnitude reduction");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            responseMagnitude = Math.Max(responseMagnitude, Math.Abs(dependent[index]));
        }

        // F134: the scale exponent is taken from the actual response magnitude, so a subnormal
        // magnitude is scaled up into the normal range instead of being carried through the
        // backend unscaled. A magnitude already in the normal unit range needs no scaling.
        int responseExponent = responseMagnitude == 0 ? 0 : Math.ILogB(responseMagnitude);
        double responseScale = responseExponent < MinimumNormalBinaryExponent || responseExponent > 0
            ? Math.ScaleB(1, responseExponent)
            : 1;
        double[] responses = new double[sampleCount];
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "response scaling");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            responses[index] = dependent[index] / responseScale;
        }

        Vector<double> solution;
        try
        {
            solution = factorization.Solve(DenseVector.OfArray(responses));
        }
        catch (ArgumentException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The QR least-squares solve rejected the validated normalized design or response dimensions.");
        }
        catch (InvalidOperationException)
        {
            return Failure(CurveFitErrorCodes.NumericalFailure, "The QR least-squares solve could not produce a solution.");
        }

        executionFailure = CheckExecution(context, stopwatch, "QR solve completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        MarkStage(trace, CurveFitFailureStage.CoefficientRecovery);
        double[] coefficients = new double[parameterCount];
        for (int parameter = 0; parameter < parameterCount; parameter++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coefficient rescaling");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (!double.IsFinite(solution[parameter]))
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"The solved coefficient at parameter {parameter} is not finite.");
            }

            if (!TryRescaleProductQuotient(responseScale, solution[parameter], columnNorms[parameter], out coefficients[parameter]))
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"The fitted coefficient at parameter {parameter} cannot be represented as a finite double after rescaling.");
            }
        }

        MarkStage(trace, CurveFitFailureStage.FittedEvaluation);
        ImmutableArray<double>.Builder fittedValues = ImmutableArray.CreateBuilder<double>(sampleCount);
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "fitted-value evaluation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (!TryEvaluateNormalizedLinear(coefficients[0], coefficients[1], normalizedAbscissa[index], out double fitted))
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"The fitted value at index {index} cannot be represented as a finite double.");
            }

            fittedValues.Add(fitted);
        }

        ImmutableArray<double> immutableFittedValues = fittedValues.MoveToImmutable();

        MarkStage(trace, CurveFitFailureStage.ResidualAssembly);
        executionFailure = CheckExecution(context, stopwatch, "residual assembly");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ImmutableArray<double>.Builder residualValues = ImmutableArray.CreateBuilder<double>(sampleCount);
        ulong[] sumSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        bool hasNonZeroResidual = false;
        for (int index = 0; index < sampleCount; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "residual calculation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double residual = dependent[index] - immutableFittedValues[index];
            if (!double.IsFinite(residual))
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    $"The residual at index {index} is not finite.");
            }

            if (!FixedBinary64Math.TryAddSquare(sumSquares, residual))
            {
                return Failure(
                    CurveFitErrorCodes.NumericalFailure,
                    "The exact residual sum of squares exceeded its proven fixed-width capacity.");
            }

            if (residual != 0)
            {
                hasNonZeroResidual = true;
            }
            residualValues.Add(residual);
        }

        executionFailure = CheckExecution(context, stopwatch, "exact residual RMS");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ulong[] rmsWorkspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        if (!FixedBinary64Math.TryRoundSquareRootRatioToDouble(
                sumSquares,
                (ulong)sampleCount,
                rmsWorkspace,
                out double residualRootMeanSquare))
        {
            return Failure(
                CurveFitErrorCodes.NumericalFailure,
                "The residual root-mean-square cannot be represented as a finite double.");
        }

        if (residualRootMeanSquare == 0 && hasNonZeroResidual)
        {
            warnings.Add(new NumericWarning(
                CurveFitErrorCodes.NonzeroUnderflow,
                "The residual root-mean-square underflowed to zero from non-zero residuals."));
        }

        MarkStage(trace, CurveFitFailureStage.DiagnosticsPublication);
        executionFailure = CheckExecution(context, stopwatch, "diagnostics publication");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        ImmutableArray<NumericWarning> immutableWarnings = warnings.ToImmutable();
        CurveFitDiagnostics diagnostics = new(
            sampleCount,
            parameterCount,
            numericalRank,
            rankTolerance,
            true,
            conditionNumber,
            options.IllConditioningPolicy,
            immutableWarnings);

        MarkStage(trace, CurveFitFailureStage.ResultPublication);
        CurveFitResult result = new(
            options,
            independent,
            observations.IndependentUnit,
            observations.DependentUnit,
            ImmutableArray.Create(coefficients[0], coefficients[1]),
            centerX,
            scale,
            trainingXMin,
            trainingXMax,
            immutableFittedValues,
            residualValues.MoveToImmutable(),
            residualRootMeanSquare,
            sampleCount - parameterCount,
            diagnostics,
            options.RetainSource ? observations : null);

        // F131: the final execution-control checkpoint runs after the complete immutable result
        // wrapper has been constructed, so an interrupted publication discards the whole wrapper
        // and exposes only the execution-control failure, never a partial result or diagnostics.
        NumericResult<CurveFitResult> published = NumericResult<CurveFitResult>.Success(result, immutableWarnings);

        executionFailure = CheckExecution(context, stopwatch, "result publication");
        return executionFailure is null
            ? published
            : Fail(executionFailure);
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                CurveFitErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    CurveFitErrorCodes.TimeBudgetExceeded,
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static NumericResult<CurveFitResult> Failure(
        string errorCode,
        string message,
        IEnumerable<NumericWarning>? warnings = null)
    {
        return NumericResult<CurveFitResult>.Failure(errorCode, message, warnings);
    }

    private static NumericResult<CurveFitResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<CurveFitResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static bool IsExecutionControlFailure(string errorCode)
    {
        return errorCode == CurveFitErrorCodes.CancellationRequested
            || errorCode == CurveFitErrorCodes.TimeBudgetExceeded
            || errorCode == CurveFitErrorCodes.ResourceBudgetExceeded;
    }

    private static CurveFitFailureStage ResolveExecutionStage(string errorCode, CurveFitFailureStage currentStage)
    {
        if (errorCode == CurveFitErrorCodes.CancellationRequested)
        {
            return CurveFitFailureStage.Cancellation;
        }

        if (errorCode == CurveFitErrorCodes.TimeBudgetExceeded)
        {
            return CurveFitFailureStage.TimeBudget;
        }

        return errorCode == CurveFitErrorCodes.ResourceBudgetExceeded
            ? CurveFitFailureStage.ResourceBudget
            : currentStage;
    }

    private static CurveFitAttempt BuildAttempt(NumericResult<CurveFitResult> fit, CurveFitTrace trace)
    {
        ImmutableArray<NumericWarning> warnings = fit.Warnings.IsDefault
            ? ImmutableArray<NumericWarning>.Empty
            : fit.Warnings;

        if (fit.IsSuccess)
        {
            return new CurveFitAttempt(true, fit.Value, CurveFitFailureStage.ResultPublication, null, null, warnings, null);
        }

        string errorCode = fit.ErrorCode;
        string errorMessage = fit.ErrorMessage;
        CurveFitFailureStage stage = ResolveExecutionStage(errorCode, trace.Stage);

        CurveFitFailureDiagnostics? diagnostics = null;
        if (trace.RankComputed && !IsExecutionControlFailure(errorCode))
        {
            diagnostics = new CurveFitFailureDiagnostics(
                trace.NumericalRank,
                trace.RankTolerance,
                trace.ConditionNumberAvailable,
                trace.ConditionNumber);
        }

        return new CurveFitAttempt(false, null, stage, errorCode, errorMessage, warnings, diagnostics);
    }

    private static void MarkStage(CurveFitTrace? trace, CurveFitFailureStage stage)
    {
        if (trace is not null)
        {
            trace.Stage = stage;
        }
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    // Curve-local overflow-aware product/quotient recovery (T7-NUMERICAL-SPEC §4c).
    private static bool TryRescaleProductQuotient(double scale, double coefficient, double divisor, out double result)
    {
        result = 0;
        if (!double.IsFinite(scale)
            || !double.IsFinite(coefficient)
            || !double.IsFinite(divisor)
            || scale < 0
            || divisor <= 0)
        {
            return false;
        }

        if (scale == 0 || coefficient == 0)
        {
            return true;
        }

        double absoluteCoefficient = Math.Abs(coefficient);
        int scaleExponent = Math.ILogB(scale);
        int coefficientExponent = Math.ILogB(absoluteCoefficient);
        int divisorExponent = Math.ILogB(divisor);
        double scaleMantissa = Math.ScaleB(scale, -scaleExponent);
        double coefficientMantissa = Math.ScaleB(absoluteCoefficient, -coefficientExponent);
        double divisorMantissa = Math.ScaleB(divisor, -divisorExponent);
        double mantissa = scaleMantissa * coefficientMantissa / divisorMantissa;
        int exponent = scaleExponent + coefficientExponent - divisorExponent;
        while (mantissa >= 2)
        {
            mantissa *= 0.5;
            exponent++;
        }

        while (mantissa < 1)
        {
            mantissa *= 2;
            exponent--;
        }

        result = Math.ScaleB(Math.CopySign(mantissa, coefficient), exponent);
        return double.IsFinite(result) && result != 0;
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
}
