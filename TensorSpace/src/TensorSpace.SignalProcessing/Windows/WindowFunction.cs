using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.Windows;

public static class WindowFunction
{
    private const long EstimatedOutputOverheadBytes = 256;

    public static WindowDefinition Create(int length, WindowType type, WindowConvention convention = WindowConvention.Symmetric)
    {
        if (length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Window length must be greater than zero.");
        }

        ValidateEnum(type, nameof(type));
        ValidateEnum(convention, nameof(convention));

        ImmutableArray<double>.Builder coefficients = ImmutableArray.CreateBuilder<double>(length);
        double denominator = convention == WindowConvention.Symmetric ? length - 1d : length;

        for (int n = 0; n < length; n++)
        {
            bool isEndpoint = n == 0 || (convention == WindowConvention.Symmetric && n == length - 1);
            double coefficient = length == 1
                ? 1
                : isEndpoint
                    ? GetEndpointCoefficient(type)
                    : CalculateCoefficient(n, denominator, type);

            if (!double.IsFinite(coefficient))
            {
                throw new ArithmeticException("Window coefficient calculation produced a non-finite value.");
            }

            coefficients.Add(coefficient);
        }

        ImmutableArray<double> immutableCoefficients = coefficients.MoveToImmutable();
        double coefficientSum = CompensatedSum(immutableCoefficients, squared: false);
        double energy = CompensatedSum(immutableCoefficients, squared: true);

        return new WindowDefinition(
            type,
            convention,
            immutableCoefficients,
            coefficientSum,
            coefficientSum / length,
            energy,
            energy / length);
    }

    public static NumericResult<WindowApplicationResult> Apply(
        SampledSeries input,
        WindowDefinition definition,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "window application validation");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        if (definition.Length != input.Count)
        {
            return NumericResult<WindowApplicationResult>.Failure(
                WindowErrorCodes.InvalidInput,
                $"Window length {definition.Length} must equal input sample count {input.Count}.");
        }

        long requiredIterations = (long)input.Count * 2;
        if (requiredIterations > context.Budget.MaxIterations)
        {
            return NumericResult<WindowApplicationResult>.Failure(
                WindowErrorCodes.ResourceBudgetExceeded,
                $"Window application requires {requiredIterations} sample visits, exceeding MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedAdditionalBytes = ((long)input.Count * sizeof(double) * 2) + EstimatedOutputOverheadBytes;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedAdditionalBytes > memoryBudgetBytes)
        {
            return NumericResult<WindowApplicationResult>.Failure(
                WindowErrorCodes.ResourceBudgetExceeded,
                $"Estimated additional output memory {estimatedAdditionalBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        double[] output = new double[input.Count];
        for (int i = 0; i < input.Count; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "window input validation and application");
            if (failure is not null)
            {
                return Fail(failure);
            }

            double sample = input[i];
            if (!double.IsFinite(sample))
            {
                return NumericResult<WindowApplicationResult>.Failure(
                    WindowErrorCodes.NonFiniteInput,
                    "Window application requires finite input samples.");
            }

            double product = sample * definition.Coefficients[i];
            if (!double.IsFinite(product))
            {
                return NumericResult<WindowApplicationResult>.Failure(
                    WindowErrorCodes.NumericalFailure,
                    $"Window application produced a non-finite output at sample {i}.");
            }

            if (sample != 0 && definition.Coefficients[i] != 0 && product == 0)
            {
                return NumericResult<WindowApplicationResult>.Failure(
                    WindowErrorCodes.NumericalFailure,
                    $"Window application underflowed a nonzero sample at index {i} to zero.");
            }

            output[i] = product;
        }

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "window result construction");
        if (finalCheck is not null)
        {
            return Fail(finalCheck);
        }

        SampledSeries windowedSeries = new(
            output,
            input.Axis,
            input.ValueUnit,
            input.MissingValuePolicy,
            input.InfiniteValuePolicy);

        WindowApplicationResult result = new(windowedSeries, definition);
        finalCheck = CheckExecution(context, stopwatch, "window result finalization");
        return finalCheck is null ? NumericResult<WindowApplicationResult>.Success(result) : Fail(finalCheck);
    }

    private static double GetEndpointCoefficient(WindowType type)
    {
        return type switch
        {
            WindowType.Rectangular => 1,
            WindowType.Hann => 0,
            WindowType.Hamming => 0.08,
            WindowType.Blackman => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported window type."),
        };
    }

    private static double CalculateCoefficient(int n, double denominator, WindowType type)
    {
        if (type == WindowType.Rectangular)
        {
            return 1;
        }

        double phase = (2 * Math.PI * n) / denominator;
        return type switch
        {
            WindowType.Hann => 0.5 * (1 - Math.Cos(phase)),
            WindowType.Hamming => 0.54 - (0.46 * Math.Cos(phase)),
            WindowType.Blackman => 0.42 - (0.5 * Math.Cos(phase)) + (0.08 * Math.Cos(2 * phase)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported window type."),
        };
    }

    private static double CompensatedSum(ImmutableArray<double> values, bool squared)
    {
        double sum = 0;
        double compensation = 0;
        foreach (double value in values)
        {
            double term = squared ? value * value : value;
            double corrected = term - compensation;
            double updated = sum + corrected;
            compensation = (updated - sum) - corrected;
            sum = updated;
        }

        return sum;
    }

    private static NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                WindowErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                WindowErrorCodes.TimeBudgetExceeded,
                $"MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static NumericResult<WindowApplicationResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<WindowApplicationResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
