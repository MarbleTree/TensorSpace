using System.Collections.Immutable;
using System.Diagnostics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;

namespace TensorSpace.SignalProcessing.Spectral;

public sealed class SpectralPeakDetector
{
    private const long EstimatedPeakStorageBytesPerBin = 192;
    private const long EstimatedResultOverheadBytes = 512;

    public NumericResult<PeakDetectionResult> DetectPeaks(
        SpectrumResult spectrum,
        PeakDetectionOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "spectrum validation");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        int expectedBinCount = spectrum.SampleCount > 0 ? (spectrum.SampleCount / 2) + 1 : 0;
        if (spectrum.SampleCount <= 0
            || spectrum.Bins.Length != expectedBinCount
            || spectrum.Window is null
            || spectrum.Window.Length != spectrum.SampleCount
            || !double.IsFinite(spectrum.SampleInterval)
            || spectrum.SampleInterval <= 0
            || string.IsNullOrWhiteSpace(spectrum.SampleIntervalUnit)
            || !double.IsFinite(spectrum.FrequencyResolution)
            || spectrum.FrequencyResolution <= 0
            || SpectralFrequencyResolution.Calculate(spectrum.SampleCount, spectrum.SampleInterval) != spectrum.FrequencyResolution)
        {
            return InvalidSpectrum("Spectrum metadata is inconsistent or invalid.");
        }

        int binCount = spectrum.Bins.Length;
        long estimatedIterations = (long)binCount * (GetCeilingLog2(binCount) + 4L);
        if (estimatedIterations > context.Budget.MaxIterations)
        {
            return NumericResult<PeakDetectionResult>.Failure(
                PeakDetectionErrorCodes.ResourceBudgetExceeded,
                $"Estimated peak-detection work {estimatedIterations} exceeds MaxIterations {context.Budget.MaxIterations}.");
        }

        long estimatedAdditionalBytes = ((long)binCount * EstimatedPeakStorageBytesPerBin) + EstimatedResultOverheadBytes;
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * 1024 * 1024;
        if (estimatedAdditionalBytes > memoryBudgetBytes)
        {
            return NumericResult<PeakDetectionResult>.Failure(
                PeakDetectionErrorCodes.ResourceBudgetExceeded,
                $"Estimated additional peak-detection memory {estimatedAdditionalBytes} bytes exceeds MaxMemoryMegabytes {context.Budget.MaxMemoryMegabytes}.");
        }

        double firstRankingValue = GetRankingValue(spectrum.Bins[0], options.RankingMetric);
        bool allValuesEqual = true;
        bool allValuesZero = firstRankingValue == 0;
        for (int i = 0; i < binCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "spectrum-bin validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            SpectrumBin bin = spectrum.Bins[i];
            double rankingValue = GetRankingValue(bin, options.RankingMetric);
            double expectedCyclesPerSample = (double)i / spectrum.SampleCount;
            double expectedFrequency = i * spectrum.FrequencyResolution;
            if (bin.Index != i
                || !double.IsFinite(bin.FrequencyCyclesPerSample)
                || !double.IsFinite(bin.Frequency)
                || !double.IsFinite(bin.OneSidedAmplitude)
                || !double.IsFinite(bin.OneSidedPowerSpectralDensity)
                || bin.OneSidedAmplitude < 0
                || bin.OneSidedPowerSpectralDensity < 0
                || bin.FrequencyCyclesPerSample != expectedCyclesPerSample
                || bin.Frequency != expectedFrequency)
            {
                return InvalidSpectrum($"Spectrum bin {i} contains invalid or inconsistent values.");
            }

            allValuesEqual &= rankingValue == firstRankingValue;
            allValuesZero &= rankingValue == 0;
        }

        if (allValuesZero)
        {
            return Success(spectrum, options, [], PeakDetectionErrorCodes.ZeroSpectrumWarning, "The selected spectrum is all zero; no peaks are defined.");
        }

        if (allValuesEqual && binCount > 1)
        {
            return Success(spectrum, options, [], PeakDetectionErrorCodes.FlatSpectrumWarning, "The selected spectrum is flat; no unique local maxima are defined.");
        }

        List<SpectralPeak> localMaxima = new();
        int start = 0;
        while (start < binCount)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "local-maximum scan");
            if (failure is not null)
            {
                return Fail(failure);
            }

            double plateauValue = GetRankingValue(spectrum.Bins[start], options.RankingMetric);
            int end = start;
            while (end + 1 < binCount
                && GetRankingValue(spectrum.Bins[end + 1], options.RankingMetric) == plateauValue)
            {
                failure = CheckExecution(context, stopwatch, "plateau scan");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                end++;
            }

            bool greaterThanLeft = start == 0
                || plateauValue > GetRankingValue(spectrum.Bins[start - 1], options.RankingMetric);
            bool greaterThanRight = end == binCount - 1
                || plateauValue > GetRankingValue(spectrum.Bins[end + 1], options.RankingMetric);

            if (greaterThanLeft && greaterThanRight)
            {
                SpectrumBin bin = spectrum.Bins[start];
                if (IsEligibleEndpoint(bin.Index, spectrum.SampleCount, options)
                    && bin.Frequency >= options.MinimumFrequency
                    && (!options.MaximumFrequency.HasValue || bin.Frequency <= options.MaximumFrequency.Value))
                {
                    localMaxima.Add(new SpectralPeak(
                        bin.Index,
                        bin.FrequencyCyclesPerSample,
                        bin.Frequency,
                        bin.OneSidedAmplitude,
                        bin.OneSidedPowerSpectralDensity,
                        options.RankingMetric,
                        plateauValue));
                }
            }

            start = end + 1;
        }

        NumericResult<bool>? beforeSort = CheckExecution(context, stopwatch, "candidate ordering");
        if (beforeSort is not null)
        {
            return Fail(beforeSort);
        }

        localMaxima.Sort(static (left, right) =>
        {
            int rankingComparison = right.RankingValue.CompareTo(left.RankingValue);
            return rankingComparison != 0 ? rankingComparison : left.BinIndex.CompareTo(right.BinIndex);
        });

        NumericResult<bool>? afterSort = CheckExecution(context, stopwatch, "candidate ordering");
        if (afterSort is not null)
        {
            return Fail(afterSort);
        }

        ImmutableArray<SpectralPeak>.Builder selected = ImmutableArray.CreateBuilder<SpectralPeak>(
            Math.Min(options.MaximumCandidateCount, localMaxima.Count));
        SortedSet<double> selectedPositions = new();

        foreach (SpectralPeak peak in localMaxima)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "minimum-separation filtering");
            if (failure is not null)
            {
                return Fail(failure);
            }

            double position = options.MinimumSeparationUnit == PeakSeparationUnit.FftBins
                ? peak.BinIndex
                : peak.Frequency;

            if (options.MinimumSeparation > 0 && IsTooClose(position, options.MinimumSeparation, selectedPositions))
            {
                continue;
            }

            selected.Add(peak);
            selectedPositions.Add(position);
            if (selected.Count == options.MaximumCandidateCount)
            {
                break;
            }
        }

        NumericResult<bool>? finalCheck = CheckExecution(context, stopwatch, "peak result construction");
        if (finalCheck is not null)
        {
            return Fail(finalCheck);
        }

        PeakDetectionResult result = new(spectrum, options, selected.ToImmutable());
        finalCheck = CheckExecution(context, stopwatch, "peak result finalization");
        if (finalCheck is not null)
        {
            return Fail(finalCheck);
        }

        return result.Peaks.IsEmpty
            ? NumericResult<PeakDetectionResult>.Success(
                result,
                [new NumericWarning(PeakDetectionErrorCodes.NoCandidatesWarning, "No eligible local maxima satisfy the configured filters.")])
            : NumericResult<PeakDetectionResult>.Success(result);
    }

    private static double GetRankingValue(SpectrumBin bin, PeakRankingMetric metric)
    {
        return metric switch
        {
            PeakRankingMetric.OneSidedAmplitude => bin.OneSidedAmplitude,
            PeakRankingMetric.OneSidedPowerSpectralDensity => bin.OneSidedPowerSpectralDensity,
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unsupported peak-ranking metric."),
        };
    }

    private static bool IsEligibleEndpoint(int binIndex, int sampleCount, PeakDetectionOptions options)
    {
        if (binIndex == 0 && !options.IncludeDc)
        {
            return false;
        }

        bool isNyquist = sampleCount % 2 == 0 && binIndex == sampleCount / 2;
        return !isNyquist || options.IncludeNyquist;
    }

    private static bool IsTooClose(double position, double minimumSeparation, SortedSet<double> selectedPositions)
    {
        if (selectedPositions.Count == 0)
        {
            return false;
        }

        SortedSet<double> lowerPositions = selectedPositions.GetViewBetween(double.NegativeInfinity, position);
        if (lowerPositions.Count > 0 && position - lowerPositions.Max < minimumSeparation)
        {
            return true;
        }

        SortedSet<double> upperPositions = selectedPositions.GetViewBetween(position, double.PositiveInfinity);
        return upperPositions.Count > 0 && upperPositions.Min - position < minimumSeparation;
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
                PeakDetectionErrorCodes.CancellationRequested,
                $"Cancellation was requested during {phase}.");
        }

        if (context.Budget.MaxWallClockTime.HasValue && stopwatch.Elapsed >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                PeakDetectionErrorCodes.TimeBudgetExceeded,
                $"MaxWallClockTime was exceeded during {phase}.");
        }

        return null;
    }

    private static NumericResult<PeakDetectionResult> Success(
        SpectrumResult spectrum,
        PeakDetectionOptions options,
        ImmutableArray<SpectralPeak> peaks,
        string warningCode,
        string warningMessage)
    {
        PeakDetectionResult result = new(spectrum, options, peaks);
        return NumericResult<PeakDetectionResult>.Success(result, [new NumericWarning(warningCode, warningMessage)]);
    }

    private static NumericResult<PeakDetectionResult> Fail(NumericResult<bool> failure)
    {
        return NumericResult<PeakDetectionResult>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private static NumericResult<PeakDetectionResult> InvalidSpectrum(string message)
    {
        return NumericResult<PeakDetectionResult>.Failure(PeakDetectionErrorCodes.InvalidSpectrum, message);
    }
}
