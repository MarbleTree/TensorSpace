using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Spectral;

namespace TensorSpace.SignalProcessing.Analysis.Spectral;

public sealed class SpectrumDescriber
{
    private const long FixedMemoryAllowanceBytes = 4_096;
    private const long BytesPerLimb = sizeof(ulong);
    private const long ExactRationalStackLimbCount = 67 + 67 + 68 + 34;
    private const long AccumulatorObjectAndArrayBytes = (FixedBinary64Math.SumLimbCount * BytesPerLimb) + 48;
    private const long Megabyte = 1_048_576;
    private const int FrequencyUnitPrefixLength = 11;

    private static readonly AlgorithmDescriptor Descriptor = new(
        "tensorspace.signal.analysis.spectral.description",
        new Version(1, 0, 0),
        AlgorithmCapability.Decompose,
        "Consumes an existing finite one-sided T1 spectrum and its supplied frequency coordinates",
        optionsSchemaVersion: "1.0",
        outputSchemaVersion: "1.0");

    private readonly Action<string>? _checkpointObserver;
    private readonly Func<string, TimeSpan>? _elapsedTimeProvider;

    public SpectrumDescriber()
    {
    }

    internal SpectrumDescriber(
        Action<string>? checkpointObserver,
        Func<string, TimeSpan>? elapsedTimeProvider = null)
    {
        _checkpointObserver = checkpointObserver;
        _elapsedTimeProvider = elapsedTimeProvider;
    }

    public NumericResult<SpectrumDescription> Describe(
        SpectrumResult spectrum,
        string valueUnit,
        SpectrumDescriptionOptions options,
        NumericContext context)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueUnit);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(context);

        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<bool>? initialCheck = CheckExecution(context, stopwatch, "initial preflight");
        if (initialCheck is not null)
        {
            return Fail(initialCheck);
        }

        if (!HasValidMetadata(spectrum))
        {
            return InvalidSpectrum("Spectrum metadata is inconsistent or invalid.");
        }

        GetTrimmedBounds(valueUnit, out int valueUnitStart, out int normalizedValueUnitLength);
        int frequencyUnitLength = AddUnitLength(spectrum.SampleIntervalUnit.Length, FrequencyUnitPrefixLength);
        int powerUnitLength = AddUnitLength(AddUnitLength(normalizedValueUnitLength, 7), frequencyUnitLength);
        int meanSquareUnitLength = AddUnitLength(normalizedValueUnitLength, 2);
        string periodUnit = spectrum.SampleIntervalUnit;
        int binCount = spectrum.Bins.Length;
        int bandCount = options.Bands.Length;
        SpectrumMetricSelection metrics = options.Metrics;
        bool needsBandMetrics = HasAny(metrics,
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower);
        bool needsTotalSum = HasAny(metrics,
            SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower);
        bool needsCentroid = IsSelected(metrics, SpectrumMetricSelection.SpectralCentroid);
        bool needsPsdSum = needsTotalSum || needsCentroid;
        bool needsDominant = HasAny(metrics,
            SpectrumMetricSelection.DominantFrequency | SpectrumMetricSelection.DominantPeriod);
        long estimatedWorkUnits = EstimateWorkUnits(binCount, bandCount, metrics);
        long estimatedAdditionalMemoryBytes = EstimateAdditionalMemoryBytes(
            bandCount,
            metrics,
            normalizedValueUnitLength,
            frequencyUnitLength,
            powerUnitLength,
            meanSquareUnitLength,
            periodUnit.Length);
        long memoryBudgetBytes = (long)context.Budget.MaxMemoryMegabytes * Megabyte;
        if (estimatedWorkUnits > context.Budget.MaxIterations
            || estimatedAdditionalMemoryBytes > memoryBudgetBytes)
        {
            return NumericResult<SpectrumDescription>.Failure(
                AnalysisErrorCodes.ResourceBudgetExceeded,
                $"Spectrum description requires an estimated {estimatedWorkUnits} work units and {estimatedAdditionalMemoryBytes} additional bytes, exceeding the configured work or memory budget.");
        }

        NumericResult<bool>? preflightCheck = CheckExecution(context, stopwatch, "resource preflight completion");
        if (preflightCheck is not null)
        {
            return Fail(preflightCheck);
        }

        string normalizedValueUnit = valueUnit.Substring(valueUnitStart, normalizedValueUnitLength);
        string frequencyUnit = spectrum.FrequencyUnit;
        string powerSpectralDensityUnit = $"{normalizedValueUnit}^2 per {frequencyUnit}";
        string meanSquareUnit = $"{normalizedValueUnit}^2";
        const string relativePowerUnit = "1";

        bool isZeroSpectrum = true;
        for (int i = 0; i < binCount; i++)
        {
            NumericResult<bool>? failure = CheckExecution(context, stopwatch, "spectrum-bin validation");
            if (failure is not null)
            {
                return Fail(failure);
            }

            if (!HasValidBin(spectrum, i))
            {
                return InvalidSpectrum($"Spectrum bin {i} contains invalid or inconsistent values.");
            }

            isZeroSpectrum &= spectrum.Bins[i].OneSidedPowerSpectralDensity == 0;
        }

        NumericResult<bool>? validationCompletion = CheckExecution(context, stopwatch, "spectrum-bin validation completion");
        if (validationCompletion is not null)
        {
            return Fail(validationCompletion);
        }

        NumericResult<bool>? bandValidation = ValidateBands(
            spectrum,
            options.Bands,
            context,
            stopwatch);
        if (bandValidation is not null)
        {
            return Fail(bandValidation);
        }

        ExactBinary64Accumulator? psdSum = needsPsdSum ? new ExactBinary64Accumulator() : null;
        if (needsTotalSum)
        {
            NumericResult<bool>? sumStart = CheckExecution(context, stopwatch, "exact total PSD accumulation");
            if (sumStart is not null)
            {
                return Fail(sumStart);
            }

            for (int i = 0; i < binCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact total PSD accumulation");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                if (!psdSum!.TryAdd(spectrum.Bins[i].OneSidedPowerSpectralDensity))
                {
                    return NumericalFailure("The exact supplied-PSD sum exceeded its proven fixed-width capacity.");
                }
            }
        }

        AnalysisMetric totalMeanSquare = default;
        UnderflowSummary underflows = default;
        Span<ulong> numeratorScratch = stackalloc ulong[FixedBinary64Math.MomentLimbCount];
        Span<ulong> denominatorScratch = stackalloc ulong[FixedBinary64Math.MomentLimbCount];
        Span<ulong> conversionWorkspace = stackalloc ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];
        Span<ulong> binary64Units = stackalloc ulong[FixedBinary64Math.SumLimbCount];

        if (IsSelected(metrics, SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare))
        {
            NumericResult<bool>? conversionCheck = CheckExecution(context, stopwatch, "total mean-square conversion");
            if (conversionCheck is not null)
            {
                return Fail(conversionCheck);
            }

            if (!TryConvertIntegratedMeanSquare(
                    psdSum!,
                    spectrum.FrequencyResolution,
                    binary64Units,
                    numeratorScratch,
                    denominatorScratch,
                    conversionWorkspace,
                    out totalMeanSquare,
                    out bool nonzeroUnderflow))
            {
                return NumericalFailure("Total window-energy-normalized mean square overflowed finite binary64 representation or exact conversion failed.");
            }

            underflows.Add(nonzeroUnderflow, "total mean square");
        }

        int? dominantBinIndex = null;
        int dominantIndex = -1;
        if (needsDominant)
        {
            NumericResult<bool>? dominantCheck = CheckExecution(context, stopwatch, "dominant-bin selection");
            if (dominantCheck is not null)
            {
                return Fail(dominantCheck);
            }

            double maximumPsd = 0;
            for (int i = 0; i < binCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "dominant-bin selection");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                double psd = spectrum.Bins[i].OneSidedPowerSpectralDensity;
                if (psd > maximumPsd)
                {
                    maximumPsd = psd;
                    dominantIndex = i;
                }
            }

            if (dominantIndex >= 0)
            {
                dominantBinIndex = dominantIndex;
            }
        }

        AnalysisMetric dominantFrequency = default;
        AnalysisMetric dominantPeriod = default;
        if (needsDominant)
        {
            if (dominantIndex < 0)
            {
                if (IsSelected(metrics, SpectrumMetricSelection.DominantFrequency))
                {
                    dominantFrequency = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ZeroTotalPower);
                }

                if (IsSelected(metrics, SpectrumMetricSelection.DominantPeriod))
                {
                    dominantPeriod = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ZeroTotalPower);
                }
            }
            else
            {
                SpectrumBin dominantBin = spectrum.Bins[dominantIndex];
                if (IsSelected(metrics, SpectrumMetricSelection.DominantFrequency))
                {
                    dominantFrequency = AnalysisMetric.Available(dominantBin.Frequency);
                }

                if (IsSelected(metrics, SpectrumMetricSelection.DominantPeriod))
                {
                    if (dominantBin.Frequency == 0)
                    {
                        dominantPeriod = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ZeroFrequency);
                    }
                    else
                    {
                        numeratorScratch.Clear();
                        numeratorScratch[1_074 / 64] = 1UL << (1_074 % 64);
                        if (!FixedBinary64Math.TrySetBinary64Units(binary64Units, dominantBin.Frequency)
                            || !FixedBinary64Math.TryRoundSignedRationalToDouble(
                                numeratorScratch,
                                sign: 1,
                                binary64Units,
                                conversionWorkspace,
                                out double period,
                                out bool nonzeroUnderflow))
                        {
                            return NumericalFailure("Dominant period overflowed finite binary64 representation or exact conversion failed.");
                        }

                        dominantPeriod = AnalysisMetric.Available(period);
                        underflows.Add(nonzeroUnderflow, "dominant period");
                    }
                }
            }
        }

        AnalysisMetric spectralCentroid = default;
        if (needsCentroid)
        {
            NumericResult<bool>? centroidCheck = CheckExecution(context, stopwatch, "exact spectral-centroid accumulation");
            if (centroidCheck is not null)
            {
                return Fail(centroidCheck);
            }

            ulong[] weightedFrequencySum = new ulong[FixedBinary64Math.MomentLimbCount];
            bool centroidAccumulationSucceeded = true;
            double minimumWeightedFrequency = double.PositiveInfinity;
            double maximumWeightedFrequency = double.NegativeInfinity;
            for (int i = 0; i < binCount; i++)
            {
                NumericResult<bool>? failure = CheckExecution(context, stopwatch, "exact spectral-centroid accumulation");
                if (failure is not null)
                {
                    return Fail(failure);
                }

                SpectrumBin bin = spectrum.Bins[i];
                if (bin.OneSidedPowerSpectralDensity > 0)
                {
                    minimumWeightedFrequency = Math.Min(minimumWeightedFrequency, bin.Frequency);
                    maximumWeightedFrequency = Math.Max(maximumWeightedFrequency, bin.Frequency);
                }

                if (!needsTotalSum && !psdSum!.TryAdd(bin.OneSidedPowerSpectralDensity))
                {
                    centroidAccumulationSucceeded = false;
                    break;
                }

                if (!FixedBinary64Math.TryAddProduct(
                        weightedFrequencySum,
                        bin.OneSidedPowerSpectralDensity,
                        bin.Frequency))
                {
                    centroidAccumulationSucceeded = false;
                    break;
                }
            }

            if (!centroidAccumulationSucceeded)
            {
                return NumericalFailure("The exact spectral-centroid sums exceeded their proven fixed-width capacities.");
            }

            if (psdSum!.Sign == 0)
            {
                spectralCentroid = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ZeroTotalPower);
            }
            else
            {
                if (!FixedBinary64Math.TryShiftLeft(psdSum.Magnitude, 1_074, denominatorScratch)
                    || !FixedBinary64Math.TryRoundSignedRationalToDouble(
                        weightedFrequencySum,
                        sign: FixedBinary64Math.IsZero(weightedFrequencySum) ? 0 : 1,
                        denominatorScratch,
                        conversionWorkspace,
                        out double centroid,
                        out bool nonzeroUnderflow))
                {
                    return NumericalFailure("Spectral centroid overflowed finite binary64 representation or exact conversion failed.");
                }

                if (!double.IsFinite(centroid)
                    || centroid < minimumWeightedFrequency
                    || centroid > maximumWeightedFrequency)
                {
                    return NumericalFailure("The rounded spectral centroid falls outside the supplied positive-PSD frequency range.");
                }

                spectralCentroid = AnalysisMetric.Available(centroid);
                underflows.Add(nonzeroUnderflow, "spectral centroid");
            }
        }

        ImmutableArray<SpectrumBandDescription> bands = ImmutableArray<SpectrumBandDescription>.Empty;
        if (needsBandMetrics)
        {
            ImmutableArray<SpectrumBandDescription>.Builder bandBuilder = ImmutableArray.CreateBuilder<SpectrumBandDescription>(bandCount);
            ExactBinary64Accumulator bandSum = new();
            for (int bandIndex = 0; bandIndex < bandCount; bandIndex++)
            {
                NumericResult<bool>? bandCheck = CheckExecution(context, stopwatch, "frequency-band reduction");
                if (bandCheck is not null)
                {
                    return Fail(bandCheck);
                }

                FrequencyBand band = options.Bands[bandIndex];
                bandSum.Reset();
                for (int binIndex = 0; binIndex < binCount; binIndex++)
                {
                    NumericResult<bool>? failure = CheckExecution(context, stopwatch, "frequency-band reduction");
                    if (failure is not null)
                    {
                        return Fail(failure);
                    }

                    SpectrumBin bin = spectrum.Bins[binIndex];
                    if (IsBinIncluded(bin, binIndex, binCount, band)
                        && !bandSum.TryAdd(bin.OneSidedPowerSpectralDensity))
                    {
                        return NumericalFailure("The exact supplied band-PSD sum exceeded its proven fixed-width capacity.");
                    }
                }

                AnalysisMetric bandMeanSquare = default;
                if (IsSelected(metrics, SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare))
                {
                    if (!TryConvertIntegratedMeanSquare(
                            bandSum,
                            spectrum.FrequencyResolution,
                            binary64Units,
                            numeratorScratch,
                            denominatorScratch,
                            conversionWorkspace,
                            out bandMeanSquare,
                            out bool nonzeroUnderflow))
                    {
                        return NumericalFailure($"Band {bandIndex} mean square overflowed finite binary64 representation or exact conversion failed.");
                    }

                    underflows.Add(nonzeroUnderflow, "band mean square");
                }

                AnalysisMetric relativeBandPower = default;
                if (IsSelected(metrics, SpectrumMetricSelection.RelativeBandPower))
                {
                    if (psdSum!.Sign == 0)
                    {
                        relativeBandPower = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ZeroTotalPower);
                    }
                    else if (bandSum.Sign == 0)
                    {
                        relativeBandPower = AnalysisMetric.Available(0);
                    }
                    else if (!FixedBinary64Math.TryRoundSignedRationalToDouble(
                                 bandSum.Magnitude,
                                 sign: 1,
                                 psdSum.Magnitude,
                                 conversionWorkspace,
                                 out double ratio,
                                 out bool nonzeroUnderflow))
                    {
                        return NumericalFailure($"Band {bandIndex} relative power could not be represented as a finite binary64 value.");
                    }
                    else
                    {
                        if (ratio < 0 || ratio > 1)
                        {
                            return NumericalFailure($"Band {bandIndex} relative power falls outside [0, 1].");
                        }

                        relativeBandPower = AnalysisMetric.Available(ratio);
                        underflows.Add(nonzeroUnderflow, "band relative power");
                    }
                }

                bandBuilder.Add(new SpectrumBandDescription(band, bandMeanSquare, relativeBandPower));
            }

            bands = bandBuilder.MoveToImmutable();
        }

        NumericResult<bool>? resultCheck = CheckExecution(context, stopwatch, "spectrum description construction");
        if (resultCheck is not null)
        {
            return Fail(resultCheck);
        }

        SpectrumDescriptionDiagnostics diagnostics = new(
            Descriptor,
            spectrum.SampleCount,
            binCount,
            bandCount,
            spectrum.SampleInterval,
            spectrum.SampleIntervalUnit,
            spectrum.FrequencyResolution,
            metrics,
            isZeroSpectrum,
            estimatedWorkUnits,
            estimatedAdditionalMemoryBytes);
        SpectrumDescription description = new(
            options,
            normalizedValueUnit,
            frequencyUnit,
            powerSpectralDensityUnit,
            meanSquareUnit,
            relativePowerUnit,
            periodUnit,
            Descriptor,
            diagnostics,
            totalMeanSquare,
            dominantFrequency,
            dominantPeriod,
            spectralCentroid,
            dominantBinIndex,
            bands);
        NumericWarning[] warnings = underflows.Count == 0
            ? []
            : [new NumericWarning(
                AnalysisWarningCodes.NonzeroUnderflow,
                $"{underflows.Count} selected nonzero spectral metric(s) rounded to +0; first affected metric: {underflows.FirstMetric}.")];
        NumericResult<SpectrumDescription> result = NumericResult<SpectrumDescription>.Success(description, warnings);
        NumericResult<bool>? publicationCheck = CheckExecution(context, stopwatch, "final publication");
        return publicationCheck is null ? result : Fail(publicationCheck);
    }

    internal static long EstimateWorkUnits(int binCount, int bandCount, SpectrumMetricSelection metrics)
    {
        if (binCount <= 0 || bandCount < 0 || (metrics & ~SpectrumMetricSelection.All) != 0)
        {
            return long.MaxValue;
        }

        bool total = HasAny(metrics,
            SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower);
        bool dominant = HasAny(metrics, SpectrumMetricSelection.DominantFrequency | SpectrumMetricSelection.DominantPeriod);
        bool centroid = IsSelected(metrics, SpectrumMetricSelection.SpectralCentroid);
        bool bands = HasAny(metrics,
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower);
        long work = binCount;
        if (total)
        {
            work = SaturatingAdd(work, binCount);
        }

        if (dominant)
        {
            work = SaturatingAdd(work, binCount);
        }

        if (centroid)
        {
            work = SaturatingAdd(work, binCount);
        }

        if (bands)
        {
            work = SaturatingAdd(work, SaturatingMultiply(bandCount, binCount));
            work = SaturatingAdd(work, SaturatingMultiply(2, bandCount));
        }

        return SaturatingAdd(work, 4);
    }

    internal static long EstimateAdditionalMemoryBytes(
        int bandCount,
        SpectrumMetricSelection metrics,
        int valueUnitLength,
        int frequencyUnitLength,
        int powerUnitLength,
        int meanSquareUnitLength,
        int periodUnitLength)
    {
        if (bandCount < 0
            || valueUnitLength < 0
            || frequencyUnitLength < 0
            || powerUnitLength < 0
            || meanSquareUnitLength < 0
            || periodUnitLength < 0
            || (metrics & ~SpectrumMetricSelection.All) != 0)
        {
            return long.MaxValue;
        }

        long estimate = FixedMemoryAllowanceBytes;
        estimate = SaturatingAdd(estimate, SaturatingMultiply(bandCount, Unsafe.SizeOf<SpectrumBandDescription>()));
        estimate = SaturatingAdd(estimate, ExactRationalStackLimbCount * BytesPerLimb);

        bool needsPsdSum = HasAny(metrics,
            SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare
                | SpectrumMetricSelection.RelativeBandPower
                | SpectrumMetricSelection.SpectralCentroid);
        bool needsBandSum = HasAny(metrics,
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower);
        bool needsCentroid = IsSelected(metrics, SpectrumMetricSelection.SpectralCentroid);
        if (needsPsdSum)
        {
            estimate = SaturatingAdd(estimate, AccumulatorObjectAndArrayBytes);
        }

        if (needsBandSum)
        {
            estimate = SaturatingAdd(estimate, AccumulatorObjectAndArrayBytes);
        }

        if (needsCentroid)
        {
            estimate = SaturatingAdd(estimate, FixedBinary64Math.MomentLimbCount * BytesPerLimb);
        }

        long generatedUnitCharacters = SaturatingAdd(
            SaturatingAdd(valueUnitLength, frequencyUnitLength),
            SaturatingAdd(powerUnitLength, SaturatingAdd(meanSquareUnitLength, periodUnitLength)));
        estimate = SaturatingAdd(estimate, SaturatingAdd(160, SaturatingMultiply(2, generatedUnitCharacters)));
        return estimate;
    }

    private static void GetTrimmedBounds(string value, out int start, out int length)
    {
        start = 0;
        int end = value.Length;
        while (start < end && char.IsWhiteSpace(value[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(value[end - 1]))
        {
            end--;
        }

        length = end - start;
    }

    private static int AddUnitLength(int left, int right)
    {
        return left > int.MaxValue - right ? int.MaxValue : left + right;
    }

    private static bool HasValidMetadata(SpectrumResult spectrum)
    {
        int sampleCount = spectrum.SampleCount;
        if (sampleCount <= 0
            || spectrum.Bins.IsDefault
            || spectrum.Bins.Length != (sampleCount / 2) + 1
            || spectrum.Window is null
            || spectrum.Window.Length != sampleCount
            || spectrum.Window.Coefficients.IsDefault
            || !Enum.IsDefined(spectrum.Window.Type)
            || !Enum.IsDefined(spectrum.Window.Convention)
            || spectrum.ScalingConvention != DftScalingConvention.UnnormalizedForward
            || !double.IsFinite(spectrum.SampleInterval)
            || spectrum.SampleInterval <= 0
            || string.IsNullOrWhiteSpace(spectrum.SampleIntervalUnit)
            || !double.IsFinite(spectrum.FrequencyResolution)
            || spectrum.FrequencyResolution <= 0
            || SpectralFrequencyResolution.Calculate(sampleCount, spectrum.SampleInterval) != spectrum.FrequencyResolution
            || !double.IsFinite(spectrum.Window.CoefficientSum)
            || spectrum.Window.CoefficientSum <= 0
            || !double.IsFinite(spectrum.Window.CoherentGain)
            || spectrum.Window.CoherentGain <= 0
            || !double.IsFinite(spectrum.Window.Energy)
            || spectrum.Window.Energy <= 0
            || !double.IsFinite(spectrum.Window.MeanSquare)
            || spectrum.Window.MeanSquare <= 0)
        {
            return false;
        }

        return true;
    }

    private static bool HasValidBin(SpectrumResult spectrum, int index)
    {
        SpectrumBin bin = spectrum.Bins[index];
        double expectedCyclesPerSample = (double)index / spectrum.SampleCount;
        double expectedFrequency = index * spectrum.FrequencyResolution;
        return bin.Index == index
            && double.IsFinite(bin.FrequencyCyclesPerSample)
            && double.IsFinite(bin.Frequency)
            && double.IsFinite(bin.DftReal)
            && double.IsFinite(bin.DftImaginary)
            && double.IsFinite(bin.Magnitude)
            && double.IsFinite(bin.OneSidedAmplitude)
            && double.IsFinite(bin.OneSidedPowerSpectralDensity)
            && bin.Magnitude >= 0
            && bin.OneSidedAmplitude >= 0
            && bin.OneSidedPowerSpectralDensity >= 0
            && bin.FrequencyCyclesPerSample == expectedCyclesPerSample
            && bin.Frequency == expectedFrequency
            && (index == 0 || bin.Frequency > 0);
    }

    private NumericResult<bool>? ValidateBands(
        SpectrumResult spectrum,
        ImmutableArray<FrequencyBand> bands,
        NumericContext context,
        Stopwatch stopwatch)
    {
        double finalFrequency = spectrum.Bins[^1].Frequency;
        for (int i = 0; i < bands.Length; i++)
        {
            NumericResult<bool>? check = CheckExecution(context, stopwatch, "frequency-band validation");
            if (check is not null)
            {
                return check;
            }

            FrequencyBand band = bands[i];
            bool validStructure = double.IsFinite(band.LowerFrequency)
                && double.IsFinite(band.UpperFrequency)
                && band.LowerFrequency >= 0
                && band.LowerFrequency < band.UpperFrequency;
            if (!validStructure
                || (!IsAtOrBelowTheoreticalNyquist(spectrum.SampleInterval, band.UpperFrequency)
                    && band.UpperFrequency != finalFrequency))
            {
                return NumericResult<bool>.Failure(
                    AnalysisErrorCodes.InvalidBand,
                    $"Frequency band {i} has invalid bounds or an upper bound outside the exact theoretical Nyquist domain.");
            }
        }

        return null;
    }

    private static bool IsAtOrBelowTheoreticalNyquist(double sampleInterval, double upperFrequency)
    {
        GetPositiveComponents(sampleInterval, out ulong intervalSignificand, out int intervalShift);
        GetPositiveComponents(upperFrequency, out ulong upperSignificand, out int upperShift);
        UInt128 significandProduct = (UInt128)intervalSignificand * upperSignificand;
        int binaryExponent = intervalShift + upperShift - 2_147;
        if (binaryExponent >= 0)
        {
            return binaryExponent == 0 && significandProduct == 1;
        }

        int comparisonShift = -binaryExponent;
        int productBitLength = GetBitLength(significandProduct);
        int thresholdBitLength = comparisonShift + 1;
        if (productBitLength != thresholdBitLength)
        {
            return productBitLength < thresholdBitLength;
        }

        UInt128 threshold = (UInt128)1 << comparisonShift;
        return significandProduct <= threshold;
    }

    private static void GetPositiveComponents(double value, out ulong significand, out int shift)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        significand = bits & ((1UL << 52) - 1);
        if (exponent == 0)
        {
            shift = 0;
        }
        else
        {
            significand |= 1UL << 52;
            shift = exponent - 1;
        }
    }

    private static int GetBitLength(UInt128 value)
    {
        ulong high = (ulong)(value >> 64);
        return high != 0
            ? 128 - BitOperations.LeadingZeroCount(high)
            : 64 - BitOperations.LeadingZeroCount((ulong)value);
    }

    private static bool IsBinIncluded(SpectrumBin bin, int index, int binCount, FrequencyBand band)
    {
        return bin.Frequency >= band.LowerFrequency
            && (bin.Frequency < band.UpperFrequency
                || (index == binCount - 1 && band.UpperFrequency == bin.Frequency));
    }

    private static bool TryConvertIntegratedMeanSquare(
        ExactBinary64Accumulator psdSum,
        double frequencyResolution,
        Span<ulong> binary64Units,
        Span<ulong> numerator,
        Span<ulong> denominator,
        Span<ulong> conversionWorkspace,
        out AnalysisMetric metric,
        out bool nonzeroUnderflow)
    {
        metric = default;
        nonzeroUnderflow = false;
        if (psdSum.Sign == 0)
        {
            metric = AnalysisMetric.Available(0);
            return true;
        }

        if (!FixedBinary64Math.TrySetBinary64Units(binary64Units, frequencyResolution)
            || !FixedBinary64Math.TryMultiply(psdSum.Magnitude, binary64Units, numerator))
        {
            return false;
        }

        denominator.Clear();
        denominator[2_148 / 64] = 1UL << (2_148 % 64);
        if (!FixedBinary64Math.TryRoundSignedRationalToDouble(
                numerator,
                sign: 1,
                denominator,
                conversionWorkspace,
                out double value,
                out nonzeroUnderflow))
        {
            return false;
        }

        metric = AnalysisMetric.Available(value);
        return true;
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

        if (context.Budget.MaxWallClockTime.HasValue
            && (_elapsedTimeProvider?.Invoke(phase) ?? stopwatch.Elapsed) >= context.Budget.MaxWallClockTime.Value)
        {
            return NumericResult<bool>.Failure(
                AnalysisErrorCodes.TimeBudgetExceeded,
                $"The configured wall-clock budget was exceeded during {phase}.");
        }

        return null;
    }

    private static bool IsSelected(SpectrumMetricSelection metrics, SpectrumMetricSelection metric)
    {
        return (metrics & metric) != 0;
    }

    private static bool HasAny(SpectrumMetricSelection metrics, SpectrumMetricSelection selected)
    {
        return (metrics & selected) != 0;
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

    private static NumericResult<SpectrumDescription> InvalidSpectrum(string message)
    {
        return NumericResult<SpectrumDescription>.Failure(AnalysisErrorCodes.InvalidSpectrum, message);
    }

    private static NumericResult<SpectrumDescription> NumericalFailure(string message)
    {
        return NumericResult<SpectrumDescription>.Failure(AnalysisErrorCodes.NumericalFailure, message);
    }

    private static NumericResult<SpectrumDescription> Fail(NumericResult<bool> failure)
    {
        return NumericResult<SpectrumDescription>.Failure(failure.ErrorCode, failure.ErrorMessage, failure.Warnings);
    }

    private struct UnderflowSummary
    {
        public long Count;

        public string? FirstMetric;

        public void Add(bool occurred, string metric)
        {
            if (!occurred)
            {
                return;
            }

            if (Count < long.MaxValue)
            {
                Count++;
            }

            FirstMetric ??= metric;
        }
    }
}
