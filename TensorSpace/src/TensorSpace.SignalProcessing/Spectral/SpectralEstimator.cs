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

        double frequencyResolution = CalculateFrequencyResolution(sampleCount, sampleInterval);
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
            double windowedSample = sample * coefficient;
            if (!double.IsFinite(coefficient) || !double.IsFinite(windowedSample))
            {
                return NumericalFailure($"Windowed input at sample {i} is not finite.");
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
        double energyRoot = Math.Sqrt(window.Energy);
        double timeIntervalRoot = Math.Sqrt(sampleInterval);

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
            double amplitude = (magnitude / window.CoefficientSum) * oneSidedFactor;
            double normalizedMagnitude = magnitude / energyRoot;
            double scaledPowerRoot = normalizedMagnitude * timeIntervalRoot * Math.Sqrt(oneSidedFactor);
            double powerSpectralDensity = scaledPowerRoot * scaledPowerRoot;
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

    private static double CalculateFrequencyResolution(int sampleCount, double sampleInterval)
    {
        int intervalExponent = Math.ILogB(sampleInterval);
        double intervalMantissa = Math.ScaleB(sampleInterval, -intervalExponent);
        double scaledReciprocal = (1d / sampleCount) / intervalMantissa;
        return Math.ScaleB(scaledReciprocal, -intervalExponent);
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
