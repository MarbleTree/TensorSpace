using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.Differential;

public sealed class BackwardDifferenceAnalyzer
{
    private const long FixedMemoryAllowanceBytes = 4_096;
    private const long BytesPerOutput = 2L * sizeof(double);
    private const int FirstNumeratorScaleUp = 1_074;
    private const int SecondNumeratorScaleUp = 2_148;

    private static readonly AlgorithmDescriptor FirstDifferenceDescriptor = CreateDescriptor(
        "tensorspace.signal.analysis.differential.backward-first-difference");
    private static readonly AlgorithmDescriptor FirstDividedDifferenceDescriptor = CreateDescriptor(
        "tensorspace.signal.analysis.differential.backward-first-divided-difference");
    private static readonly AlgorithmDescriptor SecondDifferenceDescriptor = CreateDescriptor(
        "tensorspace.signal.analysis.differential.backward-second-difference");
    private static readonly AlgorithmDescriptor SecondDividedDifferenceDescriptor = CreateDescriptor(
        "tensorspace.signal.analysis.differential.backward-second-divided-difference");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public BackwardDifferenceAnalyzer()
    {
    }

    internal BackwardDifferenceAnalyzer(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<FirstDifferenceResult> FirstDifference(
        SampledSeries input,
        NumericContext context)
    {
        return ConvertResult(
            Analyze(input, context, order: 1, divided: false, FirstDifferenceDescriptor),
            static computation => new FirstDifferenceResult(computation.Series, computation.Diagnostics));
    }

    public NumericResult<FirstDividedDifferenceResult> FirstDividedDifference(
        SampledSeries input,
        NumericContext context)
    {
        return ConvertResult(
            Analyze(input, context, order: 1, divided: true, FirstDividedDifferenceDescriptor),
            static computation => new FirstDividedDifferenceResult(computation.Series, computation.Diagnostics));
    }

    public NumericResult<SecondDifferenceResult> SecondDifference(
        SampledSeries input,
        NumericContext context)
    {
        return ConvertResult(
            Analyze(input, context, order: 2, divided: false, SecondDifferenceDescriptor),
            static computation => new SecondDifferenceResult(computation.Series, computation.Diagnostics));
    }

    public NumericResult<SecondDividedDifferenceResult> SecondDividedDifference(
        SampledSeries input,
        NumericContext context)
    {
        return ConvertResult(
            Analyze(input, context, order: 2, divided: true, SecondDividedDifferenceDescriptor),
            static computation => new SecondDividedDifferenceResult(computation.Series, computation.Diagnostics));
    }

    internal static long EstimateWorkUnits(int observationCount, int order)
    {
        if (observationCount <= order || order is not (1 or 2))
        {
            return long.MaxValue;
        }

        long outputCount = observationCount - order;
        long stencilTerms = order == 1 ? 2 : 4;
        return SaturatingAdd(observationCount, SaturatingMultiply(stencilTerms + 4, outputCount));
    }

    internal static long EstimateAdditionalMemoryBytes(
        int outputCount,
        int inputValueUnitLength,
        int sampleIntervalUnitLength,
        int order,
        bool divided)
    {
        if (outputCount <= 0 || inputValueUnitLength < 0 || sampleIntervalUnitLength < 0 || order is not (1 or 2))
        {
            return long.MaxValue;
        }

        long estimate = SaturatingAdd(FixedMemoryAllowanceBytes, SaturatingMultiply(BytesPerOutput, outputCount));
        if (divided)
        {
            long labelLength = SaturatingAdd(
                SaturatingAdd(inputValueUnitLength, sampleIntervalUnitLength),
                order == 1 ? 1 : 5);
            estimate = SaturatingAdd(estimate, SaturatingAdd(24, SaturatingMultiply(2, labelLength)));
        }

        return estimate;
    }

    private NumericResult<Computation> Analyze(
        SampledSeries input,
        NumericContext context,
        int order,
        bool divided,
        AlgorithmDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial preflight");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        if (!input.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null
            || string.IsNullOrWhiteSpace(sampleIntervalUnit)
            || !double.IsFinite(sampleInterval)
            || sampleInterval <= 0)
        {
            return NumericResult<Computation>.Failure(
                AnalysisErrorCodes.InvalidAxisKind,
                "Backward differences require a uniform axis with a positive finite sample interval and explicit unit.");
        }

        int inputCount = input.Count;
        if (inputCount < order + 1)
        {
            return NumericResult<Computation>.Failure(
                AnalysisErrorCodes.InsufficientSamples,
                $"Order-{order} backward differences require at least {order + 1} observations.");
        }

        int outputCount = inputCount - order;
        long estimatedWorkUnits = EstimateWorkUnits(inputCount, order);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(
            outputCount,
            input.ValueUnit.Length,
            sampleIntervalUnit.Length,
            order,
            divided);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<Computation>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Backward differences require an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        NumericResult<bool>? preflightCheck = CheckExecution(context, stopwatch, "resource preflight completion");
        if (preflightCheck is not null)
        {
            return Fail(preflightCheck);
        }

        for (int i = 0; i < inputCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "finite-input validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            if (!double.IsFinite(input[i]))
            {
                return NumericResult<Computation>.Failure(
                    AnalysisErrorCodes.NonFiniteInput,
                    $"Backward differences require finite observations; sample {i} is not finite.");
            }
        }

        NumericResult<bool>? validationCompletion = CheckExecution(context, stopwatch, "finite-input validation completion");
        if (validationCompletion is not null)
        {
            return Fail(validationCompletion);
        }

        NumericResult<bool>? allocationCheck = CheckExecution(context, stopwatch, "output allocation");
        if (allocationCheck is not null)
        {
            return Fail(allocationCheck);
        }

        string outputValueUnit = CreateOutputValueUnit(input.ValueUnit, sampleIntervalUnit, order, divided);
        double[] outputValues = new double[outputCount];
        ExactBinary64Accumulator accumulator = new();
        Span<ulong> conversionWorkspace = stackalloc ulong[FixedBinary64Math.MomentLimbCount];
        Span<ulong> shiftedNumerator = stackalloc ulong[FixedBinary64Math.MomentLimbCount];
        BinaryInterval interval = DecodeInterval(sampleInterval);
        int nonzeroUnderflowCount = 0;
        int? firstNonzeroUnderflowOutputIndex = null;

        for (int j = 0; j < outputCount; j++)
        {
            NumericResult<bool>? stencilCheck = CheckExecution(context, stopwatch, "exact stencil processing");
            if (stencilCheck is not null)
            {
                return Fail(stencilCheck);
            }

            accumulator.Reset();
            bool stencilSucceeded = order == 1
                ? accumulator.TryAdd(input[j + 1]) && accumulator.TryRemove(input[j])
                : accumulator.TryAdd(input[j + 2])
                    && accumulator.TryAdd(input[j])
                    && accumulator.TryRemove(input[j + 1])
                    && accumulator.TryRemove(input[j + 1]);
            if (!stencilSucceeded)
            {
                return NumericalFailure($"The exact order-{order} stencil exceeded its proven fixed-width capacity at output {j}.");
            }

            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "numerical conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            bool converted;
            double outputValue;
            if (!divided)
            {
                converted = CorrectlyRoundedMeanConverter.TryConvert(
                    accumulator.Magnitude,
                    accumulator.Sign,
                    divisor: 1,
                    out outputValue);
            }
            else if (order == 1)
            {
                if (!FixedBinary64Math.TryShiftLeft(accumulator.Magnitude, FirstNumeratorScaleUp, shiftedNumerator))
                {
                    return NumericalFailure("The exact first divided-difference numerator exceeded its proven conversion capacity.");
                }

                converted = FixedBinary64Math.TryRoundRationalToDouble(
                    shiftedNumerator,
                    interval.Significand,
                    interval.Shift,
                    conversionWorkspace,
                    out outputValue);
            }
            else
            {
                int numeratorScaleUp = 2_148 - (2 * interval.Shift);
                UInt128 denominator = (UInt128)interval.Significand * interval.Significand;
                if (numeratorScaleUp >= 0)
                {
                    if (!FixedBinary64Math.TryShiftLeft(accumulator.Magnitude, numeratorScaleUp, shiftedNumerator))
                    {
                        return NumericalFailure("The exact second divided-difference numerator exceeded its proven conversion capacity.");
                    }

                    converted = FixedBinary64Math.TryRoundRationalToDouble(
                        shiftedNumerator,
                        denominator,
                        unitScaleDown: 0,
                        conversionWorkspace,
                        out outputValue);
                }
                else
                {
                    converted = FixedBinary64Math.TryRoundRationalToDouble(
                        accumulator.Magnitude,
                        denominator,
                        unitScaleDown: -numeratorScaleUp,
                        conversionWorkspace,
                        out outputValue);
                }
            }

            if (!converted)
            {
                return NumericalFailure($"The order-{order} difference at output {j} rounded outside finite binary64 representation.");
            }

            int sign = accumulator.Sign;
            if (sign < 0)
            {
                long bits = BitConverter.DoubleToInt64Bits(outputValue) | long.MinValue;
                outputValue = BitConverter.Int64BitsToDouble(bits);
            }

            if (sign != 0 && outputValue == 0)
            {
                nonzeroUnderflowCount++;
                firstNonzeroUnderflowOutputIndex ??= j;
            }

            outputValues[j] = outputValue;
        }

        NumericResult<bool>? constructionCheck = CheckExecution(context, stopwatch, "output construction and validation");
        if (constructionCheck is not null)
        {
            return Fail(constructionCheck);
        }

        TimeAxis outputAxis = TimeAxis.CreateUniform(outputCount, sampleInterval, sampleIntervalUnit);
        SampledSeries outputSeries = new(
            outputValues,
            outputAxis,
            outputValueUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy);
        DifferentialDiagnostics diagnostics = new(
            descriptor,
            inputCount,
            outputCount,
            order,
            sampleInterval,
            sampleIntervalUnit,
            input.ValueUnit,
            outputValueUnit,
            nonzeroUnderflowCount,
            firstNonzeroUnderflowOutputIndex,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes);
        Computation computation = new(outputSeries, diagnostics, context, stopwatch);

        NumericResult<bool>? constructionCompletion = CheckExecution(context, stopwatch, "output construction and validation completion");
        if (constructionCompletion is not null)
        {
            return Fail(constructionCompletion);
        }

        NumericWarning[] warnings = nonzeroUnderflowCount == 0
            ? []
            : [new NumericWarning(
                AnalysisWarningCodes.NonzeroUnderflow,
                $"{nonzeroUnderflowCount} nonzero output(s) rounded to signed zero; first affected output index is {firstNonzeroUnderflowOutputIndex}.")];
        return NumericResult<Computation>.Success(computation, warnings);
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

        if (context.Budget.MaxWallClockTime.HasValue)
        {
            TimeSpan elapsed = _elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed;
            if (elapsed >= context.Budget.MaxWallClockTime.Value)
            {
                return NumericResult<bool>.Failure(
                    AnalysisErrorCodes.TimeBudgetExceeded,
                    $"The configured wall-clock budget was exceeded during {phase}.");
            }
        }

        return null;
    }

    private static BinaryInterval DecodeInterval(double sampleInterval)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(sampleInterval));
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

        int trailingZeroCount = BitOperations.TrailingZeroCount(significand);
        significand >>= trailingZeroCount;
        shift += trailingZeroCount;
        return new BinaryInterval(significand, shift);
    }

    private static string CreateOutputValueUnit(string valueUnit, string sampleIntervalUnit, int order, bool divided)
    {
        if (!divided)
        {
            return valueUnit;
        }

        return order == 1
            ? $"{valueUnit}/{sampleIntervalUnit}"
            : $"{valueUnit}/({sampleIntervalUnit})^2";
    }

    private static AlgorithmDescriptor CreateDescriptor(string id)
    {
        return new AlgorithmDescriptor(
            id,
            new Version(1, 0, 0),
            AlgorithmCapability.Transform,
            "Finite observations on a uniform axis with a positive finite sample interval",
            optionsSchemaVersion: "1.0",
            outputSchemaVersion: "1.0");
    }

    private static long SaturatingAdd(long left, long right)
    {
        return left > long.MaxValue - right ? long.MaxValue : left + right;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        if (left == 0 || right == 0)
        {
            return 0;
        }

        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private NumericResult<TResult> ConvertResult<TResult>(
        NumericResult<Computation> result,
        Func<Computation, TResult> createResult)
    {
        if (!result.IsSuccess)
        {
            return NumericResult<TResult>.Failure(result.ErrorCode, result.ErrorMessage, result.Warnings);
        }

        NumericResult<TResult> success = NumericResult<TResult>.Success(createResult(result.Value), result.Warnings);
        NumericResult<bool>? publicationCheck = CheckExecution(
            result.Value.Context,
            result.Value.Stopwatch,
            "final result publication");
        return publicationCheck is null
            ? success
            : NumericResult<TResult>.Failure(publicationCheck.ErrorCode, publicationCheck.ErrorMessage, publicationCheck.Warnings);
    }

    private static NumericResult<Computation> NumericalFailure(string message)
    {
        return NumericResult<Computation>.Failure(AnalysisErrorCodes.NumericalFailure, message);
    }

    private static NumericResult<Computation> Fail(NumericResult<bool> failure)
    {
        return NumericResult<Computation>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private sealed record Computation(
        SampledSeries Series,
        DifferentialDiagnostics Diagnostics,
        NumericContext Context,
        Stopwatch Stopwatch);

    private readonly record struct BinaryInterval(ulong Significand, int Shift);
}
