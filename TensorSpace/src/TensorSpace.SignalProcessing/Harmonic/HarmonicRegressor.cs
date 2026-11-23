using System.Collections.Immutable;
using System.Diagnostics;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;
using MathNet.Numerics.LinearAlgebra.Factorization;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicRegressor
{
    private const int ResourceEstimateVersion = 2;

    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public HarmonicRegressor()
    {
    }

    internal HarmonicRegressor(Func<string, TimeSpan> elapsedTimeProvider)
    {
        ArgumentNullException.ThrowIfNull(elapsedTimeProvider);
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public static AlgorithmDescriptor AlgorithmDescriptor { get; } = new(
        "tensorspace.signal-processing.fixed-frequency-harmonic-fit",
        new Version(1, 0, 0),
        AlgorithmCapability.Fit,
        "Uniform sampling with an explicit positive sample interval and unit",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    public NumericResult<HarmonicFitResult> Fit(
        SampledSeries input,
        HarmonicFitOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? executionFailure = CheckExecution(context, stopwatch, "fit preflight");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        if (!input.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null)
        {
            return Failure(HarmonicFitErrorCodes.InvalidAxisKind, "Harmonic fitting requires a uniform time axis with an explicit sample-interval unit.");
        }

        int sampleCount = input.Count;
        long parameterCountLong = 1L + (options.IncludeLinearTrend ? 1L : 0L) + (2L * options.FrequenciesCyclesPerSample.Length);
        if (parameterCountLong > int.MaxValue)
        {
            return Failure(HarmonicFitErrorCodes.ResourceBudgetExceeded, "The requested harmonic design has too many parameters to represent.");
        }

        int parameterCount = (int)parameterCountLong;
        if (sampleCount < parameterCount)
        {
            return Failure(
                HarmonicFitErrorCodes.InsufficientSamples,
                $"The fit requires at least {parameterCount} observations for {parameterCount} parameters; received {sampleCount}.");
        }

        long estimatedWork = EstimateWork(sampleCount, parameterCount);
        if (estimatedWork > context.Budget.MaxIterations)
        {
            return Failure(
                HarmonicFitErrorCodes.ResourceBudgetExceeded,
                $"Estimated fit work v{ResourceEstimateVersion} {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = EstimateAdditionalMemory(sampleCount, parameterCount);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return Failure(
                HarmonicFitErrorCodes.ResourceBudgetExceeded,
                $"Estimated fit memory v{ResourceEstimateVersion} {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        double[] observations = new double[sampleCount];
        double maximumAbsoluteObservation = 0;
        for (int i = 0; i < sampleCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "observation validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double observation = input[i];
            if (double.IsNaN(observation))
            {
                return Failure(
                    HarmonicFitErrorCodes.MissingObservation,
                    $"Harmonic fitting does not impute missing observation at sample {i}.");
            }

            if (double.IsInfinity(observation))
            {
                return Failure(
                    HarmonicFitErrorCodes.NonFiniteInput,
                    $"Harmonic fitting requires finite observations; sample {i} is infinite.");
            }

            observations[i] = observation;
            maximumAbsoluteObservation = Math.Max(maximumAbsoluteObservation, Math.Abs(observation));
        }

        double centerSampleIndex = (sampleCount - 1) / 2d;
        DenseMatrix design = DenseMatrix.Create(sampleCount, parameterCount, 0);
        int firstFrequencyColumn = options.IncludeLinearTrend ? 2 : 1;
        for (int i = 0; i < sampleCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "design-matrix construction");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double centeredIndex = i - centerSampleIndex;
            design[i, 0] = 1;
            if (options.IncludeLinearTrend)
            {
                design[i, 1] = centeredIndex;
            }

            for (int frequencyIndex = 0; frequencyIndex < options.FrequenciesCyclesPerSample.Length; frequencyIndex++)
            {
                executionFailure = CheckExecution(context, stopwatch, "harmonic basis construction");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                double frequency = options.FrequenciesCyclesPerSample[frequencyIndex];
                double angle = (2 * Math.PI * frequency) * centeredIndex;
                if (!double.IsFinite(angle))
                {
                    return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The basis angle for frequency {frequencyIndex} is not finite.");
                }

                int cosineColumn = firstFrequencyColumn + (2 * frequencyIndex);
                design[i, cosineColumn] = Math.Cos(angle);
                design[i, cosineColumn + 1] = Math.Sin(angle);
            }
        }

        double[] columnNorms = new double[parameterCount];
        for (int column = 0; column < parameterCount; column++)
        {
            double scale = 0;
            double sumSquares = 1;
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

                if (scale < absoluteValue)
                {
                    double ratio = scale / absoluteValue;
                    sumSquares = 1 + (sumSquares * ratio * ratio);
                    scale = absoluteValue;
                }
                else
                {
                    double ratio = absoluteValue / scale;
                    sumSquares += ratio * ratio;
                }
            }

            double columnNorm = scale == 0 ? 0 : scale * Math.Sqrt(sumSquares);
            if (columnNorm == 0 || !double.IsFinite(columnNorm))
            {
                return Failure(
                    HarmonicFitErrorCodes.RankDeficient,
                    $"Design column {column} has a zero or non-finite scaled Euclidean norm.",
                    [new NumericWarning(HarmonicFitErrorCodes.RankDeficient, $"Design column {column} cannot be normalized.")]);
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
                    return Failure(HarmonicFitErrorCodes.NumericalFailure, $"Normalized design entry ({row}, {column}) is not finite.");
                }

                design[row, column] = normalizedValue;
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "SVD dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Svd<double> singularValueDecomposition;
        try
        {
            singularValueDecomposition = design.Svd(computeVectors: false);
        }
        catch (ArgumentException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "Math.NET SVD rejected the normalized harmonic design matrix.");
        }
        catch (InvalidOperationException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "Math.NET SVD could not process the normalized harmonic design matrix.");
        }

        executionFailure = CheckExecution(context, stopwatch, "SVD completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Vector<double> singularValues = singularValueDecomposition.S;
        if (singularValues.Count != parameterCount)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "Math.NET SVD returned an unexpected number of singular values.");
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
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"SVD returned an invalid singular value at index {index}.");
            }

            sigmaMinimum = Math.Min(sigmaMinimum, singularValue);
            sigmaMaximum = Math.Max(sigmaMaximum, singularValue);
        }

        const double machineEpsilon = 2.2204460492503131e-16;
        double rankTolerance = Math.Max(sampleCount, parameterCount) * machineEpsilon * sigmaMaximum;
        if (!double.IsFinite(rankTolerance))
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The numerical-rank threshold is not finite.");
        }

        int numericalRank = 0;
        for (int index = 0; index < singularValues.Count; index++)
        {
            executionFailure = CheckExecution(context, stopwatch, "numerical-rank classification");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (singularValues[index] > rankTolerance)
            {
                numericalRank++;
            }
        }

        if (numericalRank < parameterCount)
        {
            string rankMessage = $"Normalized design numerical rank is {numericalRank} of {parameterCount}; singular-value threshold is {rankTolerance:G17}.";
            return Failure(
                HarmonicFitErrorCodes.RankDeficient,
                rankMessage,
                [new NumericWarning(HarmonicFitErrorCodes.RankDeficient, rankMessage)]);
        }

        double conditionNumber = sigmaMaximum / sigmaMinimum;
        if (!double.IsFinite(conditionNumber))
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The full-rank normalized design condition number is not finite.");
        }

        double illConditioningThreshold = 1 / Math.Sqrt(machineEpsilon);
        bool isIllConditioned = conditionNumber > illConditioningThreshold;
        string illConditioningMessage = $"Normalized design condition number {conditionNumber:G17} exceeds the threshold {illConditioningThreshold:G17}.";
        if (isIllConditioned && options.IllConditioningPolicy == IllConditioningPolicy.Reject)
        {
            return Failure(
                HarmonicFitErrorCodes.IllConditioned,
                illConditioningMessage,
                [new NumericWarning(HarmonicFitErrorCodes.IllConditioned, $"Numerical rank is {numericalRank} of {parameterCount}; {illConditioningMessage}")]);
        }

        double[] scaledObservations = new double[sampleCount];
        if (maximumAbsoluteObservation > 0)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                executionFailure = CheckExecution(context, stopwatch, "observation scaling");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                scaledObservations[i] = observations[i] / maximumAbsoluteObservation;
            }
        }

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
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR factorization rejected the normalized harmonic design matrix.");
        }
        catch (InvalidOperationException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR factorization could not process the normalized harmonic design matrix.");
        }

        executionFailure = CheckExecution(context, stopwatch, "QR factorization completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Matrix<double> upper = factorization.R;
        for (int column = 0; column < parameterCount; column++)
        {
            executionFailure = CheckExecution(context, stopwatch, "QR pivot validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double pivot = upper[column, column];
            if (!double.IsFinite(pivot))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The QR factorization produced a non-finite diagonal at parameter {column}.");
            }

            if (pivot == 0)
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The QR factorization produced a zero pivot at parameter {column} despite the SVD full-rank classification.");
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "QR least-squares solve dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Vector<double> scaledSolution;
        try
        {
            scaledSolution = factorization.Solve(DenseVector.OfArray(scaledObservations));
        }
        catch (ArgumentException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR least-squares solve rejected the validated normalized design or scaled observation dimensions.");
        }
        catch (InvalidOperationException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR least-squares solve could not produce a solution.");
        }

        executionFailure = CheckExecution(context, stopwatch, "QR solve completion");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        double[] coefficients = new double[parameterCount];
        for (int parameter = 0; parameter < parameterCount; parameter++)
        {
            executionFailure = CheckExecution(context, stopwatch, "coefficient rescaling");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (!double.IsFinite(scaledSolution[parameter]))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The scaled fitted coefficient at parameter {parameter} is not finite.");
            }

            if (!TryScaleProductQuotient(
                maximumAbsoluteObservation,
                scaledSolution[parameter],
                columnNorms[parameter],
                out coefficients[parameter]))
            {
                return Failure(
                    HarmonicFitErrorCodes.NumericalFailure,
                    $"The fitted coefficient at parameter {parameter} cannot be represented as a finite nonzero double after rescaling.");
            }
        }

        if (parameterCount == 1)
        {
            double scaledSum = 0;
            double scaledSumCorrection = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                executionFailure = CheckExecution(context, stopwatch, "intercept-only mean refinement");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                double value = scaledObservations[i];
                double next = scaledSum + value;
                scaledSumCorrection += Math.Abs(scaledSum) >= Math.Abs(value)
                    ? (scaledSum - next) + value
                    : (value - next) + scaledSum;
                scaledSum = next;
            }

            double scaledMean = (scaledSum + scaledSumCorrection) / sampleCount;
            if (!TryScaleProductQuotient(maximumAbsoluteObservation, scaledMean, 1, out coefficients[0]))
            {
                return Failure(
                    HarmonicFitErrorCodes.NumericalFailure,
                    "The intercept-only mean cannot be represented as a finite nonzero double after rescaling.");
            }
        }

        double[] reconstructedValues = new double[sampleCount];
        double[] residualValues = new double[sampleCount];
        ScaledTerm[] modelTerms = new ScaledTerm[parameterCount];
        double residualScale = 0;
        double residualSumSquares = 0;
        for (int i = 0; i < sampleCount; i++)
        {
            executionFailure = CheckExecution(context, stopwatch, "reconstruction and residual evaluation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double centeredIndex = i - centerSampleIndex;
            int termCount = 0;
            int maximumTermExponent = int.MinValue;
            if (!TryAddScaledTerm(coefficients[0], 1, modelTerms, ref termCount, ref maximumTermExponent))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The intercept term at sample {i} could not be represented for stable accumulation.");
            }

            if (options.IncludeLinearTrend
                && !TryAddScaledTerm(coefficients[1], centeredIndex, modelTerms, ref termCount, ref maximumTermExponent))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The trend term at sample {i} could not be represented for stable accumulation.");
            }

            for (int frequencyIndex = 0; frequencyIndex < options.FrequenciesCyclesPerSample.Length; frequencyIndex++)
            {
                executionFailure = CheckExecution(context, stopwatch, "harmonic reconstruction");
                if (executionFailure is not null)
                {
                    return Fail(executionFailure);
                }

                double angle = (2 * Math.PI * options.FrequenciesCyclesPerSample[frequencyIndex]) * centeredIndex;
                if (!double.IsFinite(angle))
                {
                    return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The reconstruction angle for frequency {frequencyIndex} at sample {i} is not finite.");
                }

                int cosineColumn = firstFrequencyColumn + (2 * frequencyIndex);
                if (!TryAddScaledTerm(coefficients[cosineColumn], Math.Cos(angle), modelTerms, ref termCount, ref maximumTermExponent)
                    || !TryAddScaledTerm(coefficients[cosineColumn + 1], Math.Sin(angle), modelTerms, ref termCount, ref maximumTermExponent))
                {
                    return Failure(HarmonicFitErrorCodes.NumericalFailure, $"A harmonic term for frequency {frequencyIndex} at sample {i} could not be represented for stable accumulation.");
                }
            }

            if (!TrySumScaledTerms(modelTerms, termCount, maximumTermExponent, out double reconstructed)
                || !double.IsFinite(reconstructed))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The reconstructed value at sample {i} is not representable as a finite double.");
            }

            double residual = input[i] - reconstructed;
            if (!double.IsFinite(residual))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The residual at sample {i} is not representable as a finite double.");
            }

            reconstructedValues[i] = reconstructed;
            residualValues[i] = residual;
            double absoluteResidual = Math.Abs(residual);
            if (absoluteResidual == 0)
            {
                continue;
            }

            if (residualScale < absoluteResidual)
            {
                double ratio = residualScale / absoluteResidual;
                residualSumSquares = 1 + (residualSumSquares * ratio * ratio);
                residualScale = absoluteResidual;
            }
            else
            {
                double ratio = absoluteResidual / residualScale;
                residualSumSquares += ratio * ratio;
            }
        }

        double residualRootMeanSquare = 0;
        if (residualScale > 0
            && !TryScaleProductQuotient(
                residualScale,
                Math.Sqrt(residualSumSquares / sampleCount),
                1,
                out residualRootMeanSquare))
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The residual root-mean-square cannot be represented as a finite double.");
        }

        executionFailure = CheckExecution(context, stopwatch, "reconstruction series construction");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        SampledSeries reconstructedSeries = new(reconstructedValues, input.Axis, input.ValueUnit);
        executionFailure = CheckExecution(context, stopwatch, "residual series construction");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        SampledSeries residualSeries = new(residualValues, input.Axis, input.ValueUnit);
        int residualDegreesOfFreedom = sampleCount - parameterCount;

        double phaseThreshold = ComputePhaseThreshold(
            context.AbsoluteTolerance,
            context.RelativeTolerance,
            maximumAbsoluteObservation,
            out bool phaseThresholdExceedsFiniteRange);
        ImmutableArray<FittedHarmonicComponent>.Builder components = ImmutableArray.CreateBuilder<FittedHarmonicComponent>(options.FrequenciesCyclesPerSample.Length);
        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        if (isIllConditioned)
        {
            warnings.Add(new NumericWarning(
                HarmonicFitErrorCodes.IllConditioned,
                $"Numerical rank is {numericalRank} of {parameterCount}; {illConditioningMessage}"));
        }

        if (residualDegreesOfFreedom == 0)
        {
            warnings.Add(new NumericWarning(
                HarmonicFitErrorCodes.NoResidualDegreesOfFreedomWarning,
                "The fit uses all available sample degrees of freedom; residual diagnostics have no independent degrees of freedom."));
        }

        for (int frequencyIndex = 0; frequencyIndex < options.FrequenciesCyclesPerSample.Length; frequencyIndex++)
        {
            executionFailure = CheckExecution(context, stopwatch, "component result construction");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double frequency = options.FrequenciesCyclesPerSample[frequencyIndex];
            int cosineColumn = firstFrequencyColumn + (2 * frequencyIndex);
            double cosineCoefficient = coefficients[cosineColumn];
            double sineCoefficient = coefficients[cosineColumn + 1];
            double amplitude = CalculateHypotenuse(cosineCoefficient, sineCoefficient);
            if (!double.IsFinite(amplitude))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The fitted amplitude for frequency {frequencyIndex} is not finite.");
            }

            bool phaseUndefined = phaseThresholdExceedsFiniteRange || amplitude <= phaseThreshold;
            double? phase = phaseUndefined
                ? null
                : Math.Atan2(-sineCoefficient, cosineCoefficient);
            if (phaseUndefined)
            {
                warnings.Add(new NumericWarning(
                    HarmonicFitErrorCodes.PhaseUndefinedWarning,
                    $"Phase is unavailable for fitted component {frequencyIndex} because its amplitude is within the configured numerical tolerance."));
            }

            components.Add(new FittedHarmonicComponent(
                frequency,
                cosineCoefficient,
                sineCoefficient,
                amplitude,
                phase));
        }

        ImmutableArray<NumericWarning> immutableWarnings = warnings.ToImmutable();
        HarmonicFitDiagnostics diagnostics = new(
            sampleCount,
            sampleInterval,
            sampleIntervalUnit,
            centerSampleIndex,
            parameterCount,
            numericalRank,
            rankTolerance,
            conditionNumber,
            options.IllConditioningPolicy,
            immutableWarnings);
        HarmonicFitResult result = new(
            options,
            coefficients[0],
            options.IncludeLinearTrend ? coefficients[1] : null,
            components.ToImmutable(),
            reconstructedSeries,
            residualSeries,
            residualRootMeanSquare,
            residualDegreesOfFreedom,
            diagnostics);

        executionFailure = CheckExecution(context, stopwatch, "fit result construction");
        return executionFailure is null
            ? NumericResult<HarmonicFitResult>.Success(result, immutableWarnings)
            : Fail(executionFailure);
    }

    private static double CalculateHypotenuse(double first, double second)
    {
        double larger = Math.Max(Math.Abs(first), Math.Abs(second));
        double smaller = Math.Min(Math.Abs(first), Math.Abs(second));
        if (larger == 0)
        {
            return 0;
        }

        double ratio = smaller / larger;
        return larger * Math.Sqrt(1 + (ratio * ratio));
    }

    private readonly record struct ScaledTerm(double Mantissa, int Exponent);

    private static bool TryAddScaledTerm(
        double firstFactor,
        double secondFactor,
        ScaledTerm[] terms,
        ref int termCount,
        ref int maximumExponent)
    {
        if (!double.IsFinite(firstFactor) || !double.IsFinite(secondFactor))
        {
            return false;
        }

        if (firstFactor == 0 || secondFactor == 0)
        {
            terms[termCount++] = default;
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

        terms[termCount++] = new ScaledTerm(mantissa, exponent);
        maximumExponent = Math.Max(maximumExponent, exponent);
        return true;
    }

    private static bool TrySumScaledTerms(
        ScaledTerm[] terms,
        int termCount,
        int maximumExponent,
        out double result)
    {
        result = 0;
        if (maximumExponent == int.MinValue)
        {
            return true;
        }

        double sum = 0;
        double correction = 0;
        for (int i = 0; i < termCount; i++)
        {
            ScaledTerm term = terms[i];
            if (term.Mantissa == 0)
            {
                continue;
            }

            double normalizedTerm = Math.ScaleB(term.Mantissa, term.Exponent - maximumExponent);
            double next = sum + normalizedTerm;
            correction += Math.Abs(sum) >= Math.Abs(normalizedTerm)
                ? (sum - next) + normalizedTerm
                : (normalizedTerm - next) + sum;
            sum = next;
        }

        double normalizedSum = sum + correction;
        if (!double.IsFinite(normalizedSum))
        {
            return false;
        }

        if (normalizedSum == 0)
        {
            return true;
        }

        result = Math.ScaleB(normalizedSum, maximumExponent);
        return double.IsFinite(result) && result != 0;
    }

    private static bool TryScaleProductQuotient(
        double scale,
        double coefficient,
        double divisor,
        out double result)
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

        result = Math.ScaleB(Math.CopySign(mantissa, coefficient), exponent);
        return double.IsFinite(result) && result != 0;
    }

    private static double ComputePhaseThreshold(
        double absoluteTolerance,
        double relativeTolerance,
        double maximumAbsoluteObservation,
        out bool exceedsFiniteRange)
    {
        exceedsFiniteRange = false;
        if (maximumAbsoluteObservation > 0 && relativeTolerance > double.MaxValue / maximumAbsoluteObservation)
        {
            exceedsFiniteRange = true;
            return 0;
        }

        double relativePart = relativeTolerance * maximumAbsoluteObservation;
        if (absoluteTolerance > double.MaxValue - relativePart)
        {
            exceedsFiniteRange = true;
            return 0;
        }

        return absoluteTolerance + relativePart;
    }

    private static long EstimateWork(int sampleCount, int parameterCount)
    {
        try
        {
            return checked(
                (2L * sampleCount * parameterCount)
                + (2L * sampleCount * parameterCount * parameterCount)
                + (4L * parameterCount * parameterCount * parameterCount)
                + (14L * sampleCount));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private static long EstimateAdditionalMemory(int sampleCount, int parameterCount)
    {
        try
        {
            long doubles = checked(
                (3L * sampleCount * parameterCount)
                + (8L * parameterCount * parameterCount)
                + (6L * sampleCount)
                + (18L * parameterCount)
                + 128);
            return checked(doubles * sizeof(double));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                HarmonicFitErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    HarmonicFitErrorCodes.TimeBudgetExceeded,
                    $"MaxWallClockTime was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static NumericResult<HarmonicFitResult> Failure(
        string errorCode,
        string message,
        IEnumerable<NumericWarning>? warnings = null)
    {
        return NumericResult<HarmonicFitResult>.Failure(errorCode, message, warnings);
    }

    private static NumericResult<HarmonicFitResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<HarmonicFitResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
