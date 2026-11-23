using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using MathNet.Numerics.IntegralTransforms;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Spectral;

public sealed class SpectralEstimator
{
    private const long EstimatedResultOverheadBytes = 512;
    private const long EstimatedBinBytes = 64;

    public NumericResult<SpectrumResult> Estimate(
        SampledSeries input,
        WindowDefinition window,
        NumericContext context)
    {
        return EstimateCore(input, window, context, inputAlreadyWindowed: false);
    }

    public NumericResult<SpectrumResult> Estimate(
        WindowApplicationResult input,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.WindowedSeries);
        ArgumentNullException.ThrowIfNull(input.Definition);
        return EstimateCore(input.WindowedSeries, input.Definition, context, inputAlreadyWindowed: true);
    }

    private NumericResult<SpectrumResult> EstimateCore(
        SampledSeries input,
        WindowDefinition window,
        NumericContext context,
        bool inputAlreadyWindowed)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "spectral input validation");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        if (!input.Axis.TryGetUniformSampleInterval(out double sampleInterval, out string? sampleIntervalUnit)
            || sampleIntervalUnit is null)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.InvalidAxisKind,
                "FFT spectral estimation requires a uniform time axis with an explicit sample-interval unit.");
        }

        if (window.Length != input.Count)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.InvalidWindowLength,
                $"Window length {window.Length} must equal input sample count {input.Count}.");
        }

        bool zeroCoherentGain = !double.IsFinite(window.CoefficientSum) || window.CoefficientSum == 0;
        bool zeroWindowEnergy = !double.IsFinite(window.Energy) || window.Energy == 0;
        if (zeroCoherentGain && zeroWindowEnergy)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.ZeroCoherentGain,
                "The selected window has zero coherent gain and zero energy; amplitude and power normalizations are undefined.",
                [new NumericWarning(SpectrumErrorCodes.ZeroWindowEnergy, "The selected window has zero energy, so power spectral density normalization is undefined.")]);
        }

        if (zeroCoherentGain)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.ZeroCoherentGain,
                "The selected window has zero or non-finite coherent gain; one-sided amplitude normalization is undefined.");
        }

        if (zeroWindowEnergy)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.ZeroWindowEnergy,
                "The selected window has zero or non-finite energy; power spectral density normalization is undefined.");
        }

        if (window.CoefficientSum < 0 || window.Energy < 0)
        {
            return NumericalFailure("Window normalization metadata must be nonnegative.");
        }

        int sampleCount = input.Count;
        int binCount = (sampleCount / 2) + 1;
        int fftStages = GetCeilingLog2(sampleCount);
        long estimatedIterations = (long)sampleCount * (fftStages + 3L);
        if (estimatedIterations > context.Budget.MaxIterations)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.ResourceBudgetExceeded,
                $"Estimated spectral work {estimatedIterations} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedAdditionalBytes = ((long)sampleCount * 16)
            + ((long)binCount * EstimatedBinBytes)
            + EstimatedResultOverheadBytes;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedAdditionalBytes > memoryBudgetBytes)
        {
            return NumericResult<SpectrumResult>.Failure(
                SpectrumErrorCodes.ResourceBudgetExceeded,
                $"Estimated additional spectral memory {estimatedAdditionalBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        double frequencyResolution = SpectralFrequencyResolution.Calculate(sampleCount, sampleInterval);
        if (!double.IsFinite(frequencyResolution) || frequencyResolution <= 0)
        {
            return NumericalFailure("Frequency resolution is not representable as a finite positive double.");
        }

        Complex[] transform = new Complex[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "windowing and FFT input construction");
            if (failure is not null)
            {
                return Fail(failure);
            }

            double sample = input[i];
            if (!double.IsFinite(sample))
            {
                return NumericResult<SpectrumResult>.Failure(
                    SpectrumErrorCodes.NonFiniteInput,
                    $"FFT spectral estimation requires finite input samples; sample {i} is not finite.");
            }

            double coefficient = window.Coefficients[i];
            double windowedSample = inputAlreadyWindowed ? sample : sample * coefficient;
            if (!double.IsFinite(coefficient) || !double.IsFinite(windowedSample))
            {
                return NumericalFailure($"Windowed input at sample {i} is not finite.");
            }

            if (!inputAlreadyWindowed && sample != 0 && coefficient != 0 && windowedSample == 0)
            {
                return NumericalFailure($"Windowing underflowed a nonzero sample at index {i} to zero.");
            }

            transform[i] = new Complex(windowedSample, 0);
        }

        NumericResult<bool>? transformCheck = CheckExecution(context, stopwatch, "FFT dispatch");
        if (transformCheck is not null)
        {
            return Fail(transformCheck);
        }

        Fourier.Forward(transform, FourierOptions.NoScaling);

        transformCheck = CheckExecution(context, stopwatch, "FFT completion");
        if (transformCheck is not null)
        {
            return Fail(transformCheck);
        }

        ImmutableArray<SpectrumBin>.Builder bins = ImmutableArray.CreateBuilder<SpectrumBin>(binCount);

        for (int k = 0; k < binCount; k++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "one-sided spectrum construction");
            if (failure is not null)
            {
                return Fail(failure);
            }

            Complex coefficient = transform[k];
            if (!double.IsFinite(coefficient.Real) || !double.IsFinite(coefficient.Imaginary))
            {
                return NumericalFailure($"The FFT returned a non-finite coefficient for bin {k}.");
            }

            double magnitude = CalculateMagnitude(coefficient.Real, coefficient.Imaginary);
            if (!double.IsFinite(magnitude))
            {
                return NumericalFailure($"The FFT magnitude for bin {k} is not finite.");
            }

            bool isDc = k == 0;
            bool isNyquist = sampleCount % 2 == 0 && k == sampleCount / 2;
            double oneSidedFactor = isDc || isNyquist ? 1 : 2;
            if (!TryMultiplyDivide(magnitude, oneSidedFactor, 1, 1, window.CoefficientSum, out double amplitude))
            {
                return NumericalFailure($"One-sided amplitude for bin {k} cannot be represented as a finite nonzero double.");
            }

            if (!TryMultiplyDivide(magnitude, magnitude, sampleInterval, oneSidedFactor, window.Energy, out double powerSpectralDensity))
            {
                return NumericalFailure($"Power spectral density for bin {k} cannot be represented as a finite double.");
            }

            double frequencyCyclesPerSample = (double)k / sampleCount;
            double frequency = k * frequencyResolution;

            if (!double.IsFinite(amplitude)
                || !double.IsFinite(powerSpectralDensity)
                || !double.IsFinite(frequency)
                || (k > 0 && frequency == 0))
            {
                return NumericalFailure($"Spectral output for bin {k} is not representable as finite double values.");
            }

            bins.Add(new SpectrumBin(
                k,
                frequencyCyclesPerSample,
                frequency,
                coefficient.Real,
                coefficient.Imaginary,
                magnitude,
                amplitude,
                powerSpectralDensity));
        }

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "spectrum result construction");
        if (finalCheck is not null)
        {
            return Fail(finalCheck);
        }

        SpectrumResult result = new(
            sampleCount,
            sampleInterval,
            sampleIntervalUnit,
            frequencyResolution,
            window,
            bins.MoveToImmutable());

        finalCheck = CheckExecution(context, stopwatch, "spectrum result finalization");
        return finalCheck is null ? NumericResult<SpectrumResult>.Success(result) : Fail(finalCheck);
    }

    private static double CalculateMagnitude(double real, double imaginary)
    {
        double larger = Math.Max(Math.Abs(real), Math.Abs(imaginary));
        double smaller = Math.Min(Math.Abs(real), Math.Abs(imaginary));
        if (larger == 0)
        {
            return 0;
        }

        double ratio = smaller / larger;
        return larger * Math.Sqrt(1 + (ratio * ratio));
    }

    private static bool TryMultiplyDivide(
        double numerator1,
        double numerator2,
        double numerator3,
        double numerator4,
        double denominator,
        out double result)
    {
        result = 0;
        if (numerator1 == 0 || numerator2 == 0 || numerator3 == 0 || numerator4 == 0)
        {
            return true;
        }

        if (!double.IsFinite(numerator1)
            || !double.IsFinite(numerator2)
            || !double.IsFinite(numerator3)
            || !double.IsFinite(numerator4)
            || !double.IsFinite(denominator)
            || numerator1 < 0
            || numerator2 < 0
            || numerator3 < 0
            || numerator4 < 0
            || denominator <= 0)
        {
            return false;
        }

        double mantissa = 1;
        long exponent = 0;
        AccumulateFactor(numerator1, 1, ref mantissa, ref exponent);
        AccumulateFactor(numerator2, 1, ref mantissa, ref exponent);
        AccumulateFactor(numerator3, 1, ref mantissa, ref exponent);
        AccumulateFactor(numerator4, 1, ref mantissa, ref exponent);
        AccumulateFactor(denominator, -1, ref mantissa, ref exponent);

        if (exponent > 1023 || exponent < -1075)
        {
            return false;
        }

        result = Math.ScaleB(mantissa, (int)exponent);
        return double.IsFinite(result) && result != 0;
    }

    private static void AccumulateFactor(double value, int exponentSign, ref double mantissa, ref long exponent)
    {
        int factorExponent = Math.ILogB(value);
        double factorMantissa = Math.ScaleB(value, -factorExponent);
        mantissa = exponentSign > 0
            ? mantissa * factorMantissa
            : mantissa / factorMantissa;
        exponent += (long)exponentSign * factorExponent;

        int adjustment = Math.ILogB(mantissa);
        mantissa = Math.ScaleB(mantissa, -adjustment);
        exponent += adjustment;
    }

    private static int GetCeilingLog2(int value)
    {
        int stages = 0;
        long powerOfTwo = 1;
        while (powerOfTwo < value)
        {
            powerOfTwo <<= 1;
            stages++;
        }

        return stages;
    }

    private static NumericResult<bool>? CheckExecution(NumericContext context, Stopwatch stopwatch, string phase)
    {
        if (context.CancellationToken.IsCancellationRequested)
        {
            return NumericResult<bool>.Failure(
                SpectrumErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                SpectrumErrorCodes.TimeBudgetExceeded,
                $"MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static NumericResult<SpectrumResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<SpectrumResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static NumericResult<SpectrumResult> NumericalFailure(string message)
    {
        return NumericResult<SpectrumResult>.Failure(SpectrumErrorCodes.NumericalFailure, message);
    }
}
