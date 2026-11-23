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
                $"Estimated fit work {estimatedWork} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedMemoryBytes = EstimateAdditionalMemory(sampleCount, parameterCount);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedMemoryBytes > memoryBudgetBytes)
        {
            return Failure(
                HarmonicFitErrorCodes.ResourceBudgetExceeded,
                $"Estimated fit memory {estimatedMemoryBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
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
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR factorization rejected the harmonic design matrix.");
        }
        catch (InvalidOperationException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR factorization could not process the harmonic design matrix.");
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
                return Failure(
                    HarmonicFitErrorCodes.RankDeficient,
                    $"The QR factorization found an exactly zero pivot at parameter {column}; tolerance-based rank analysis is not available until T2.2.");
            }
        }

        executionFailure = CheckExecution(context, stopwatch, "QR least-squares solve dispatch");
        if (executionFailure is not null)
        {
            return Fail(executionFailure);
        }

        Vector<double> solution;
        try
        {
            solution = factorization.Solve(DenseVector.OfArray(observations));
        }
        catch (ArgumentException)
        {
            return Failure(HarmonicFitErrorCodes.NumericalFailure, "The QR least-squares solve rejected the validated design or observation dimensions.");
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

        for (int parameter = 0; parameter < parameterCount; parameter++)
        {
            executionFailure = CheckExecution(context, stopwatch, "fitted coefficient validation");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            if (!double.IsFinite(solution[parameter]))
            {
                return Failure(HarmonicFitErrorCodes.NumericalFailure, $"The fitted coefficient at parameter {parameter} is not finite.");
            }
        }

        double phaseThreshold = ComputePhaseThreshold(
            context.AbsoluteTolerance,
            context.RelativeTolerance,
            maximumAbsoluteObservation,
            out bool phaseThresholdExceedsFiniteRange);
        ImmutableArray<FittedHarmonicComponent>.Builder components = ImmutableArray.CreateBuilder<FittedHarmonicComponent>(options.FrequenciesCyclesPerSample.Length);
        ImmutableArray<NumericWarning>.Builder warnings = ImmutableArray.CreateBuilder<NumericWarning>();
        for (int frequencyIndex = 0; frequencyIndex < options.FrequenciesCyclesPerSample.Length; frequencyIndex++)
        {
            executionFailure = CheckExecution(context, stopwatch, "component result construction");
            if (executionFailure is not null)
            {
                return Fail(executionFailure);
            }

            double frequency = options.FrequenciesCyclesPerSample[frequencyIndex];
            int cosineColumn = firstFrequencyColumn + (2 * frequencyIndex);
            double cosineCoefficient = solution[cosineColumn];
            double sineCoefficient = solution[cosineColumn + 1];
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
            immutableWarnings);
        HarmonicFitResult result = new(
            options,
            solution[0],
            options.IncludeLinearTrend ? solution[1] : null,
            components.ToImmutable(),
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
                ((long)sampleCount * parameterCount)
                + (2L * sampleCount * parameterCount * parameterCount)
                + (4L * parameterCount * parameterCount * parameterCount)
                + (12L * sampleCount));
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
                + (2L * sampleCount)
                + (16L * parameterCount)
                + 128);
            return checked(doubles * sizeof(double));
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private static NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                HarmonicFitErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                HarmonicFitErrorCodes.TimeBudgetExceeded,
                $"MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static NumericResult<HarmonicFitResult> Failure(string errorCode, string message)
    {
        return NumericResult<HarmonicFitResult>.Failure(errorCode, message);
    }

    private static NumericResult<HarmonicFitResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<HarmonicFitResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }
}
