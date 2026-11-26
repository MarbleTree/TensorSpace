using System.Numerics;
using System.Runtime.CompilerServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Spectral;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Analysis;

public sealed class SpectrumAndResidualDescriberTests
{
    private static readonly NumericContext Context = new();

    [Fact]
    public void SpectrumDescription_AllSelectedMetricsMatchIndependentExactReductions()
    {
        double[] samples = [1, 2, -1, 0, 0.5, -2, 1.25, 3];
        SpectrumResult spectrum = Estimate(samples, sampleInterval: 0.125);
        FrequencyBand[] requestedBands = [new(0, 2), new(2, 4)];
        SpectrumDescriptionOptions options = new(SpectrumMetricSelection.All, requestedBands);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(spectrum, "volts", options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        SpectrumDescription description = result.Value;
        BigInteger totalUnits = spectrum.Bins.Aggregate(BigInteger.Zero,
            (sum, bin) => sum + ToUnits(bin.OneSidedPowerSpectralDensity));
        BigInteger resolutionUnits = ToUnits(spectrum.FrequencyResolution);
        BigInteger totalNumerator = totalUnits * resolutionUnits;
        Assert.Equal(RoundPositiveRational(totalNumerator, BigInteger.One << 2148),
            BitConverter.DoubleToInt64Bits(description.TotalWindowEnergyNormalizedMeanSquare.Value));
        Assert.Equal("volts^2", description.MeanSquareUnit);
        Assert.Equal("volts^2 per cycles per seconds", description.PowerSpectralDensityUnit);
        Assert.Equal("seconds", description.PeriodUnit);
        Assert.Equal(requestedBands, description.Bands.Select(band => band.Band).ToArray());

        for (int bandIndex = 0; bandIndex < requestedBands.Length; bandIndex++)
        {
            FrequencyBand band = requestedBands[bandIndex];
            BigInteger bandUnits = spectrum.Bins
                .Where((bin, index) => IsIncluded(bin, index, spectrum.Bins.Length, band))
                .Aggregate(BigInteger.Zero, (sum, bin) => sum + ToUnits(bin.OneSidedPowerSpectralDensity));
            SpectrumBandDescription actual = description.Bands[bandIndex];
            Assert.Equal(RoundPositiveRational(bandUnits * resolutionUnits, BigInteger.One << 2148),
                BitConverter.DoubleToInt64Bits(actual.BandWindowEnergyNormalizedMeanSquare.Value));
            Assert.Equal(RoundPositiveRational(bandUnits, totalUnits),
                BitConverter.DoubleToInt64Bits(actual.RelativeBandPower.Value));
        }

        BigInteger weightedFrequencyUnits = spectrum.Bins.Aggregate(BigInteger.Zero,
            (sum, bin) => sum + (ToUnits(bin.OneSidedPowerSpectralDensity) * ToUnits(bin.Frequency)));
        Assert.Equal(RoundPositiveRational(weightedFrequencyUnits, totalUnits << 1074),
            BitConverter.DoubleToInt64Bits(description.SpectralCentroid.Value));

        int expectedDominantIndex = Enumerable.Range(0, spectrum.Bins.Length)
            .OrderByDescending(index => spectrum.Bins[index].OneSidedPowerSpectralDensity)
            .First();
        SpectrumBin dominantBin = spectrum.Bins[expectedDominantIndex];
        Assert.Equal(expectedDominantIndex, description.DominantBinIndex);
        Assert.Equal(dominantBin.Frequency, description.DominantFrequency.Value);
        Assert.Equal(RoundPositiveRational(BigInteger.One << 1074, ToUnits(dominantBin.Frequency)),
            BitConverter.DoubleToInt64Bits(description.DominantPeriod.Value));
    }

    [Fact]
    public void SpectrumDescription_ZeroSpectrumAndMetadataOnlyRequestHaveDistinctMetricStates()
    {
        SpectrumResult zeroSpectrum = Estimate([0, 0, 0, 0]);
        SpectrumDescriptionOptions allOptions = new(
            SpectrumMetricSelection.All,
            [new FrequencyBand(0, 0.5)]);
        NumericResult<SpectrumDescription> allResult = new SpectrumDescriber().Describe(
            zeroSpectrum, "unit", allOptions, Context);

        Assert.True(allResult.IsSuccess, Failure(allResult));
        SpectrumDescription all = allResult.Value;
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(all.TotalWindowEnergyNormalizedMeanSquare.Value));
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, all.DominantFrequency.State);
        Assert.Equal(AnalysisMetricReasonCodes.ZeroTotalPower, all.DominantFrequency.ReasonCode);
        Assert.Equal(AnalysisMetricReasonCodes.ZeroTotalPower, all.DominantPeriod.ReasonCode);
        Assert.Equal(AnalysisMetricReasonCodes.ZeroTotalPower, all.SpectralCentroid.ReasonCode);
        Assert.Null(all.DominantBinIndex);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(all.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value));
        Assert.All(all.Bands, band => Assert.Equal(AnalysisMetricReasonCodes.ZeroTotalPower, band.RelativeBandPower.ReasonCode));
        Assert.Empty(allResult.Warnings);

        SpectrumDescriptionOptions metadataOptions = new(SpectrumMetricSelection.None);
        NumericResult<SpectrumDescription> metadataResult = new SpectrumDescriber().Describe(
            zeroSpectrum, "unit", metadataOptions, Context);

        Assert.True(metadataResult.IsSuccess, Failure(metadataResult));
        Assert.Equal(AnalysisMetricState.NotRequested, metadataResult.Value.TotalWindowEnergyNormalizedMeanSquare.State);
        Assert.Equal(AnalysisMetricState.NotRequested, metadataResult.Value.DominantFrequency.State);
        Assert.Equal(AnalysisMetricState.NotRequested, metadataResult.Value.DominantPeriod.State);
        Assert.Equal(AnalysisMetricState.NotRequested, metadataResult.Value.SpectralCentroid.State);
        Assert.Empty(metadataResult.Value.Bands);
    }

    [Fact]
    public void SpectrumDescription_ActualT1ConstantSignalHasAvailablePositiveZeroCentroid()
    {
        SpectrumResult spectrum = Estimate([2, 2, 2, 2]);
        SpectrumDescriptionOptions centroidOnly = new(SpectrumMetricSelection.SpectralCentroid);

        NumericResult<SpectrumDescription> centroidResult = new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            centroidOnly,
            Context);

        Assert.True(centroidResult.IsSuccess, Failure(centroidResult));
        Assert.Equal(AnalysisMetricState.Available, centroidResult.Value.SpectralCentroid.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(centroidResult.Value.SpectralCentroid.Value));
        Assert.Empty(centroidResult.Warnings);
    }

    [Fact]
    public void SpectrumDescription_DcOnlyCentroidSucceedsForCentroidAndAllMetricSelections()
    {
        SpectrumResult dcOnlySpectrum = Estimate([2, 2, 2, 2]);
        SpectrumDescriber describer = new();
        FrequencyBand[] bands = [new(0, 0.5), new(0.125, 0.25)];

        NumericResult<SpectrumDescription> centroidOnly = describer.Describe(
            dcOnlySpectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.SpectralCentroid),
            Context);
        NumericResult<SpectrumDescription> allMetrics = describer.Describe(
            dcOnlySpectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.All, bands),
            Context);

        Assert.True(centroidOnly.IsSuccess, Failure(centroidOnly));
        Assert.True(allMetrics.IsSuccess, Failure(allMetrics));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(centroidOnly.Value.SpectralCentroid.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(allMetrics.Value.SpectralCentroid.Value));
        Assert.Empty(centroidOnly.Warnings);
        Assert.Empty(allMetrics.Warnings);
        Assert.Equal(AnalysisMetricReasonCodes.ZeroFrequency, allMetrics.Value.DominantPeriod.ReasonCode);
        Assert.Equal(bands, allMetrics.Value.Bands.Select(band => band.Band).ToArray());
    }

    [Fact]
    public void SpectrumDescription_PositiveCentroidNumeratorUnderflowWarns()
    {
        double baseline = 1e-3;
        SpectrumResult spectrum = Estimate(
            [baseline, Math.BitIncrement(baseline)],
            sampleInterval: double.MaxValue);
        Assert.True(spectrum.Bins[1].OneSidedPowerSpectralDensity > 0);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.SpectralCentroid),
            Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(AnalysisMetricState.Available, result.Value.SpectralCentroid.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.SpectralCentroid.Value));
        Assert.Equal(AnalysisWarningCodes.NonzeroUnderflow, Assert.Single(result.Warnings).Code);
    }

    [Fact]
    public void SpectrumDescription_ResourcePreflightRejectsLongGeneratedUnitsBeforeAllocatingLabels()
    {
        SpectrumResult spectrum = Estimate([1, 0]);
        string longUnit = new('x', 300_000);
        SpectrumDescriptionOptions options = new(SpectrumMetricSelection.None);
        NumericContext constrained = new(budget: new NumericBudget(1_000, 1, null));
        SpectrumDescriber describer = new();
        _ = describer.Describe(spectrum, "unit", options, Context);

        long allocationStart = GC.GetAllocatedBytesForCurrentThread();
        NumericResult<SpectrumDescription> result = describer.Describe(spectrum, longUnit, options, constrained);
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, result.ErrorCode);
        Assert.True(allocatedBytes < 64_000, $"Preflight allocated {allocatedBytes} bytes before rejecting the generated units.");

        NumericContext sufficient = new(budget: new NumericBudget(1_000, 2, null));
        NumericResult<SpectrumDescription> accepted = describer.Describe(spectrum, longUnit, options, sufficient);
        Assert.True(accepted.IsSuccess, Failure(accepted));
        Assert.Equal(longUnit, accepted.Value.ValueUnit);

        NumericResult<SpectrumDescription> trimmed = describer.Describe(
            spectrum,
            " \tV\r\n",
            options,
            Context);
        Assert.True(trimmed.IsSuccess, Failure(trimmed));
        Assert.Equal("V", trimmed.Value.ValueUnit);
    }

    [Fact]
    public void SpectrumDescription_OnlyEvaluatesSelectedMetrics()
    {
        SpectrumResult spectrum = Estimate([1.8e154, 1.8e154], sampleInterval: 1e-100);
        SpectrumDescriptionOptions dominantOnly = new(SpectrumMetricSelection.DominantFrequency);
        NumericResult<SpectrumDescription> dominantResult = new SpectrumDescriber().Describe(
            spectrum, "unit", dominantOnly, Context);

        Assert.True(dominantResult.IsSuccess, Failure(dominantResult));
        Assert.Equal(AnalysisMetricState.Available, dominantResult.Value.DominantFrequency.State);
        Assert.Equal(AnalysisMetricState.NotRequested, dominantResult.Value.TotalWindowEnergyNormalizedMeanSquare.State);
        Assert.Equal(0, dominantResult.Value.DominantBinIndex);

        SpectrumDescriptionOptions periodOnly = new(SpectrumMetricSelection.DominantPeriod);
        NumericResult<SpectrumDescription> periodResult = new SpectrumDescriber().Describe(
            Estimate([1, 1], sampleInterval: 1), "unit", periodOnly, Context);
        Assert.True(periodResult.IsSuccess, Failure(periodResult));
        Assert.Equal(AnalysisMetricReasonCodes.ZeroFrequency, periodResult.Value.DominantPeriod.ReasonCode);
        Assert.Equal(AnalysisMetricState.NotRequested, periodResult.Value.DominantFrequency.State);
        Assert.Equal(0, periodResult.Value.DominantBinIndex);

        SpectrumDescriptionOptions totalOnly = new(SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare);
        NumericResult<SpectrumDescription> totalResult = new SpectrumDescriber().Describe(
            spectrum, "unit", totalOnly, Context);
        Assert.False(totalResult.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NumericalFailure, totalResult.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_BandsIncludeTheFinalCenterOnlyAtExactUpperEquality()
    {
        SpectrumResult spectrum = Estimate([1, 0]);
        SpectrumDescriptionOptions options = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower,
            [new FrequencyBand(0, 0.5), new FrequencyBand(0.1, 0.2)]);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(spectrum, "unit", options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(0.5, result.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value);
        Assert.Equal(1, result.Value.Bands[0].RelativeBandPower.Value);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Bands[1].BandWindowEnergyNormalizedMeanSquare.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Bands[1].RelativeBandPower.Value));
    }

    [Fact]
    public void SpectrumDescription_AcceptsReturnedCenterAboveNyquistButNotItsSuccessor()
    {
        double sampleInterval = BitConverter.Int64BitsToDouble(unchecked((long)0x4EA2644A5EE4C895));
        SpectrumResult spectrum = Estimate([1, 0], sampleInterval);
        double finalFrequency = spectrum.Bins[^1].Frequency;
        Assert.False(IsAtOrBelowNyquistExactly(sampleInterval, finalFrequency));

        SpectrumDescriptionOptions accepted = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
            [new FrequencyBand(0, finalFrequency)]);
        NumericResult<SpectrumDescription> acceptedResult = new SpectrumDescriber().Describe(
            spectrum, "unit", accepted, Context);
        Assert.True(acceptedResult.IsSuccess, Failure(acceptedResult));

        double nextFrequency = Math.BitIncrement(finalFrequency);
        SpectrumDescriptionOptions rejected = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
            [new FrequencyBand(0, nextFrequency)]);
        NumericResult<SpectrumDescription> rejectedResult = new SpectrumDescriber().Describe(
            spectrum, "unit", rejected, Context);
        Assert.False(rejectedResult.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.InvalidBand, rejectedResult.ErrorCode);

        double belowInterval = BitConverter.Int64BitsToDouble(unchecked((long)0x2E22EE302DC5DC60));
        SpectrumResult belowSpectrum = Estimate([1, 0], belowInterval);
        double belowFinal = belowSpectrum.Bins[^1].Frequency;
        Assert.True(IsAtOrBelowNyquistExactly(belowInterval, belowFinal));
        NumericResult<SpectrumDescription> belowBoundary = new SpectrumDescriber().Describe(
            belowSpectrum,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(0, belowFinal)]),
            Context);
        Assert.True(belowBoundary.IsSuccess, Failure(belowBoundary));
        double aboveBelowFinal = Math.BitIncrement(belowFinal);
        SpectrumDescriptionOptions nextBelowBand = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
            [new FrequencyBand(0, aboveBelowFinal)]);
        NumericResult<SpectrumDescription> nextBelowResult = new SpectrumDescriber().Describe(
            belowSpectrum, "unit", nextBelowBand, Context);
        Assert.Equal(IsAtOrBelowNyquistExactly(belowInterval, aboveBelowFinal), nextBelowResult.IsSuccess);
    }

    [Fact]
    public void SpectrumDescription_F11CoversExactOddAndExtremeReturnedFrequencyBoundaries()
    {
        SpectrumResult exactlyRepresentableNyquist = Estimate([1, -1], sampleInterval: 1);
        double exactNyquist = exactlyRepresentableNyquist.Bins[^1].Frequency;
        Assert.Equal(0.5, exactNyquist);
        Assert.True(new SpectrumDescriber().Describe(
            exactlyRepresentableNyquist,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(0, Math.BitDecrement(exactNyquist))]),
            Context).IsSuccess);
        Assert.False(new SpectrumDescriber().Describe(
            exactlyRepresentableNyquist,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(0, Math.BitIncrement(exactNyquist))]),
            Context).IsSuccess);

        SpectrumResult oddLength = Estimate([1, 0, 0, 0, 0]);
        double oddFinal = oddLength.Bins[^1].Frequency;
        Assert.True(oddFinal < 0.5);
        NumericResult<SpectrumDescription> oddFinalBand = new SpectrumDescriber().Describe(
            oddLength,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(oddFinal, Math.BitIncrement(oddFinal))]),
            Context);
        Assert.True(oddFinalBand.IsSuccess, Failure(oddFinalBand));
        Assert.True(oddFinalBand.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value > 0);

        double oddPrevious = oddLength.Bins[^2].Frequency;
        NumericResult<SpectrumDescription> finalEqualityBand = new SpectrumDescriber().Describe(
            oddLength,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(Math.BitIncrement(oddPrevious), oddFinal)]),
            Context);
        Assert.True(finalEqualityBand.IsSuccess, Failure(finalEqualityBand));
        Assert.True(finalEqualityBand.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value > 0);

        NumericResult<SpectrumDescription> emptyOddBand = new SpectrumDescriber().Describe(
            oddLength,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(Math.BitIncrement(oddFinal), Math.BitIncrement(Math.BitIncrement(oddFinal)))]),
            Context);
        Assert.True(emptyOddBand.IsSuccess, Failure(emptyOddBand));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(emptyOddBand.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value));

        SpectrumResult extremeInterval = Estimate([1e-8, -1e-8], sampleInterval: double.MaxValue);
        double extremeFinal = extremeInterval.Bins[^1].Frequency;
        NumericResult<SpectrumDescription> extremeBand = new SpectrumDescriber().Describe(
            extremeInterval,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
                [new FrequencyBand(0, extremeFinal)]),
            Context);
        Assert.True(extremeBand.IsSuccess, Failure(extremeBand));
    }

    [Fact]
    public void SpectrumDescription_DescribesRectangularTaperedImpulseAndNyquistNormalization()
    {
        SpectrumResult evenImpulse = Estimate([1, 0, 0, 0]);
        SpectrumDescription evenImpulseDescription = new SpectrumDescriber().Describe(
            evenImpulse,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare),
            Context).Value;
        Assert.Equal(0.25, evenImpulseDescription.TotalWindowEnergyNormalizedMeanSquare.Value, 14);

        SpectrumResult oddImpulse = Estimate([1, 0, 0, 0, 0]);
        SpectrumDescription oddImpulseDescription = new SpectrumDescriber().Describe(
            oddImpulse,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare),
            Context).Value;
        Assert.Equal(0.2, oddImpulseDescription.TotalWindowEnergyNormalizedMeanSquare.Value, 14);

        SpectrumResult nyquist = Estimate([1, -1, 1, -1], sampleInterval: 0.5);
        NumericResult<SpectrumDescription> nyquistDescription = new SpectrumDescriber().Describe(
            nyquist,
            "unit",
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare
                    | SpectrumMetricSelection.DominantFrequency
                    | SpectrumMetricSelection.DominantPeriod),
            Context);
        Assert.True(nyquistDescription.IsSuccess, Failure(nyquistDescription));
        Assert.Equal(1, nyquistDescription.Value.TotalWindowEnergyNormalizedMeanSquare.Value, 14);
        Assert.Equal(nyquist.Bins[^1].Frequency, nyquistDescription.Value.DominantFrequency.Value);
        Assert.Equal(1, nyquistDescription.Value.DominantPeriod.Value, 14);

        double[] inputValues = [1, -0.5, 0.25, 2, -1, 0.5, 0.75, -0.25];
        SampledSeries input = SeriesFactory.CreateUniformSeries(inputValues, 0.25, "seconds");
        WindowDefinition window = WindowFunction.Create(input.Count, WindowType.Hann, WindowConvention.Periodic);
        SpectrumResult tapered = Require(new SpectralEstimator().Estimate(input, window, Context));
        SpectrumDescription taperedDescription = new SpectrumDescriber().Describe(
            tapered,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare),
            Context).Value;
        double windowedSquareSum = 0;
        for (int index = 0; index < input.Count; index++)
        {
            double weighted = input[index] * window.Coefficients[index];
            windowedSquareSum += weighted * weighted;
        }

        Assert.Equal(windowedSquareSum / window.Energy, taperedDescription.TotalWindowEnergyNormalizedMeanSquare.Value, 13);
        Assert.Equal(0.25, tapered.SampleInterval);
        Assert.Equal(1, tapered.FrequencyResolution * input.Count * tapered.SampleInterval, 14);
    }

    [Fact]
    public void SpectrumDescription_EveryMetricSelectionPublishesOnlySelectedStates()
    {
        SpectrumResult spectrum = Estimate(
            Enumerable.Range(0, 16).Select(index => Math.Cos((2 * Math.PI * index / 16) * 3)).ToArray(),
            sampleInterval: 0.5);
        (SpectrumMetricSelection Selection, bool NeedsBands)[] selections =
        [
            (SpectrumMetricSelection.None, false),
            (SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare, false),
            (SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare, true),
            (SpectrumMetricSelection.RelativeBandPower, true),
            (SpectrumMetricSelection.DominantFrequency, false),
            (SpectrumMetricSelection.DominantPeriod, false),
            (SpectrumMetricSelection.SpectralCentroid, false),
        ];

        foreach ((SpectrumMetricSelection selection, bool needsBands) in selections)
        {
            FrequencyBand[] bands = needsBands ? [new FrequencyBand(0, spectrum.Bins[^1].Frequency)] : [];
            NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(
                spectrum,
                "unit",
                new SpectrumDescriptionOptions(selection, bands),
                Context);

            Assert.True(result.IsSuccess, Failure(result));
            AssertMetricSelection(result.Value.TotalWindowEnergyNormalizedMeanSquare, selection, SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare);
            AssertMetricSelection(result.Value.DominantFrequency, selection, SpectrumMetricSelection.DominantFrequency);
            AssertMetricSelection(result.Value.DominantPeriod, selection, SpectrumMetricSelection.DominantPeriod);
            AssertMetricSelection(result.Value.SpectralCentroid, selection, SpectrumMetricSelection.SpectralCentroid);
            if (needsBands)
            {
                Assert.Single(result.Value.Bands);
                AssertMetricSelection(result.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare, selection, SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare);
                AssertMetricSelection(result.Value.Bands[0].RelativeBandPower, selection, SpectrumMetricSelection.RelativeBandPower);
            }
            else
            {
                Assert.Empty(result.Value.Bands);
            }
        }
    }

    [Fact]
    public void SpectrumDescription_DominantPeriodOverflowFailsOnlyWhenRequested()
    {
        SpectrumResult spectrum = Estimate([1e-8, -1e-8], sampleInterval: double.MaxValue);
        SpectrumDescriber describer = new();
        NumericResult<SpectrumDescription> frequencyOnly = describer.Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.DominantFrequency),
            Context);
        NumericResult<SpectrumDescription> periodOnly = describer.Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.DominantPeriod),
            Context);

        Assert.True(frequencyOnly.IsSuccess, Failure(frequencyOnly));
        Assert.False(periodOnly.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NumericalFailure, periodOnly.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_PreservesBandOrderAndOverlappingResults()
    {
        SpectrumResult spectrum = Estimate([1, 2, 3, 4]);
        double middleFrequency = spectrum.Bins[1].Frequency;
        double finalFrequency = spectrum.Bins[^1].Frequency;
        FrequencyBand[] bands = [new(0, finalFrequency), new(middleFrequency, finalFrequency), new(0, middleFrequency)];
        SpectrumDescriptionOptions options = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower,
            bands);

        SpectrumDescription result = new SpectrumDescriber().Describe(spectrum, "unit", options, Context).Value;

        Assert.Equal(bands, result.Bands.Select(item => item.Band).ToArray());
        BigInteger totalUnits = spectrum.Bins.Aggregate(BigInteger.Zero,
            (sum, bin) => sum + ToUnits(bin.OneSidedPowerSpectralDensity));
        BigInteger resolutionUnits = ToUnits(spectrum.FrequencyResolution);
        for (int bandIndex = 0; bandIndex < bands.Length; bandIndex++)
        {
            BigInteger bandUnits = spectrum.Bins
                .Where((bin, index) => IsIncluded(bin, index, spectrum.Bins.Length, bands[bandIndex]))
                .Aggregate(BigInteger.Zero, (sum, bin) => sum + ToUnits(bin.OneSidedPowerSpectralDensity));
            Assert.Equal(
                RoundPositiveRational(bandUnits * resolutionUnits, BigInteger.One << 2148),
                BitConverter.DoubleToInt64Bits(result.Bands[bandIndex].BandWindowEnergyNormalizedMeanSquare.Value));
            Assert.Equal(
                RoundPositiveRational(bandUnits, totalUnits),
                BitConverter.DoubleToInt64Bits(result.Bands[bandIndex].RelativeBandPower.Value));
        }
    }

    [Fact]
    public void SpectrumDescription_WorkBudgetAcceptsEqualityAndRejectsOneLess()
    {
        SpectrumResult spectrum = Estimate([1, 2, 3, 4]);
        SpectrumMetricSelection metrics = SpectrumMetricSelection.RelativeBandPower;
        FrequencyBand[] bands = [new(0, spectrum.Bins[^1].Frequency)];
        long work = SpectrumDescriber.EstimateWorkUnits(spectrum.Bins.Length, bands.Length, metrics);
        SpectrumDescriptionOptions options = new(metrics, bands);
        NumericContext equality = new(budget: new NumericBudget((int)work, 32, TimeSpan.FromSeconds(5)));
        NumericContext below = new(budget: new NumericBudget((int)work - 1, 32, TimeSpan.FromSeconds(5)));

        Assert.True(new SpectrumDescriber().Describe(spectrum, "unit", options, equality).IsSuccess);
        NumericResult<SpectrumDescription> rejected = new SpectrumDescriber().Describe(spectrum, "unit", options, below);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_CancellationDuringLaterBandAndFinalPublicationIsAtomic()
    {
        SpectrumResult spectrum = Estimate([1, 2, 3, 4]);
        FrequencyBand[] bands = [new(0, 0.25), new(0.25, spectrum.Bins[^1].Frequency)];
        SpectrumDescriptionOptions options = new(SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare, bands);
        using CancellationTokenSource laterBandCancellation = new();
        int reductionCheckCount = 0;
        SpectrumDescriber laterBandDescriber = new(phase =>
        {
            if (phase == "frequency-band reduction" && Interlocked.Increment(ref reductionCheckCount) == spectrum.Bins.Length + 2)
            {
                laterBandCancellation.Cancel();
            }
        });
        NumericResult<SpectrumDescription> laterBandFailure = laterBandDescriber.Describe(
            spectrum,
            "unit",
            options,
            new NumericContext(cancellationToken: laterBandCancellation.Token));

        Assert.False(laterBandFailure.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, laterBandFailure.ErrorCode);

        using CancellationTokenSource publicationCancellation = new();
        SpectrumDescriber publicationDescriber = new(phase =>
        {
            if (phase == "final publication")
            {
                publicationCancellation.Cancel();
            }
        });
        NumericResult<SpectrumDescription> publicationFailure = publicationDescriber.Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.None),
            new NumericContext(cancellationToken: publicationCancellation.Token));
        Assert.False(publicationFailure.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, publicationFailure.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_LaterBandOverflowFailsAtomicallyForActualT1Spectrum()
    {
        SpectrumResult spectrum = Estimate(
            [2e154, -2e154, 2e154, -2e154],
            sampleInterval: 1e-300);
        Assert.All(spectrum.Bins, bin => Assert.True(double.IsFinite(bin.OneSidedPowerSpectralDensity)));
        FrequencyBand[] bands =
        [
            new(0, spectrum.FrequencyResolution),
            new(spectrum.FrequencyResolution, spectrum.Bins[^1].Frequency),
        ];

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare, bands),
            Context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NumericalFailure, result.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_Sma1Sma2Sma3AndSma5MatchCoherentPowerResponse()
    {
        const int outputCount = 120;
        const int toneBin = 7;
        const double amplitude = 2;
        const double phase = 0.31;
        double frequency = (double)toneBin / outputCount;
        NumericContext context = new();

        foreach (int windowSize in new[] { 1, 2, 3, 5 })
        {
            int inputCount = outputCount + windowSize - 1;
            double[] values = Enumerable.Range(0, inputCount)
                .Select(index => amplitude * Math.Cos((2 * Math.PI * frequency * index) + phase))
                .ToArray();
            SampledSeries original = SeriesFactory.CreateUniformSeries(values, 0.5, "seconds");
            SmoothingResult smoothed = windowSize == 1
                ? new IdentitySmoother().Smooth(original, context).Value
                : new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize)).Smooth(original, context).Value;
            SampledSeries alignedOriginal = SeriesFactory.CreateUniformSeries(values[(windowSize - 1)..], 0.5, "seconds");
            SpectrumResult transformedSpectrum = Require(new SpectralEstimator().Estimate(
                smoothed.SmoothedSeries,
                WindowFunction.Create(outputCount, WindowType.Rectangular),
                context));
            SpectrumResult alignedSpectrum = Require(new SpectralEstimator().Estimate(
                alignedOriginal,
                WindowFunction.Create(outputCount, WindowType.Rectangular),
                context));
            SpectrumDescriptionOptions options = new(
                SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare
                    | SpectrumMetricSelection.DominantFrequency);
            SpectrumDescription transformed = Require(new SpectrumDescriber().Describe(
                transformedSpectrum, "unit", options, context));
            SpectrumDescription unfiltered = Require(new SpectrumDescriber().Describe(
                alignedSpectrum, "unit", options, context));
            double expectedAmplitudeResponse = windowSize == 1
                ? 1
                : Math.Sin(Math.PI * windowSize * frequency)
                    / (windowSize * Math.Sin(Math.PI * frequency));
            double expectedPowerRatio = expectedAmplitudeResponse * expectedAmplitudeResponse;
            double measuredPowerRatio = transformed.TotalWindowEnergyNormalizedMeanSquare.Value
                / unfiltered.TotalWindowEnergyNormalizedMeanSquare.Value;

            Assert.Equal(windowSize - 1, smoothed.Diagnostics.OutputToInputIndexOffset);
            Assert.Equal(expectedPowerRatio, measuredPowerRatio, 11);
            Assert.Equal(frequency / 0.5, transformed.DominantFrequency.Value, 12);
        }
    }

    [Fact]
    public void SpectrumDescription_ExactPositiveUnderflowWarnsButEmptyBandZeroDoesNot()
    {
        SpectrumResult spectrum = Estimate([1.6e-316, 1.6e-316], sampleInterval: double.MaxValue);
        Assert.True(spectrum.Bins[0].OneSidedPowerSpectralDensity > 0);
        double emptyBandUpper = Math.BitDecrement(spectrum.Bins[^1].Frequency);
        SpectrumDescriptionOptions options = new(
            SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare
                | SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare,
            [new FrequencyBand(double.Epsilon, emptyBandUpper)]);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(spectrum, "unit", options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.TotalWindowEnergyNormalizedMeanSquare.Value));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value));
        NumericWarning warning = Assert.Single(result.Warnings);
        Assert.Equal(AnalysisWarningCodes.NonzeroUnderflow, warning.Code);
        Assert.Contains("1 selected nonzero spectral metric", warning.Message);
    }

    private static bool IsAtOrBelowNyquistExactly(double sampleInterval, double upperFrequency)
    {
        return (ToUnits(sampleInterval) * ToUnits(upperFrequency)) <= (BigInteger.One << 2147);
    }

    [Fact]
    public void SpectrumDescription_RejectsDefaultInvalidBandAtOperationBoundary()
    {
        SpectrumResult spectrum = Estimate([1, 0, 1, 0]);
        SpectrumDescriptionOptions options = new(
            SpectrumMetricSelection.RelativeBandPower,
            [default]);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(spectrum, "unit", options, Context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.InvalidBand, result.ErrorCode);
    }

    [Fact]
    public void SpectrumDescription_CancellationAndTimeBudgetFailuresRemainStable()
    {
        SpectrumResult spectrum = Estimate([1, 0, 1, 0]);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext cancelledContext = new(cancellationToken: cancellation.Token);
        NumericResult<SpectrumDescription> cancelled = new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.None),
            cancelledContext);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, cancelled.ErrorCode);

        NumericContext timedContext = new(budget: new NumericBudget(100_000, 32, TimeSpan.FromSeconds(1)));
        SpectrumDescriber timedDescriber = new(null, _ => TimeSpan.FromSeconds(1));
        NumericResult<SpectrumDescription> timed = timedDescriber.Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.None),
            timedContext);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, timed.ErrorCode);
    }

    [Fact]
    public void ResidualDescription_NestedDeadlineUsesReservationTimestampAsItsElapsedOrigin()
    {
        int initialPreflightCount = 0;
        List<string> checkpoints = [];
        Func<string, TimeSpan> elapsedProvider = phase => phase switch
        {
            "initial preflight" when Interlocked.Increment(ref initialPreflightCount) == 1 => TimeSpan.Zero,
            "nested descriptive statistics elapsed-time origin" => TimeSpan.FromMilliseconds(100),
            "before nested descriptive statistics" => TimeSpan.FromMilliseconds(700),
            "initial preflight" => TimeSpan.FromMilliseconds(1_100),
            "after nested descriptive statistics" => TimeSpan.FromMilliseconds(1_100),
            _ => TimeSpan.Zero,
        };
        ResidualDescriber describer = new(checkpoints.Add, elapsedProvider);
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean));
        NumericContext context = new(budget: new NumericBudget(100_000, 32, TimeSpan.FromSeconds(1)));

        NumericResult<ResidualDescription> result = describer.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            options,
            context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.Contains("initial preflight", result.ErrorMessage);
        Assert.DoesNotContain("after nested descriptive statistics", checkpoints);
    }

    [Fact]
    public void SpectrumDescription_DiagnosticsReportVersionedEstimatesAndRuntimeBandLayout()
    {
        SpectrumResult spectrum = Estimate([1, 2, 3, 4]);
        SpectrumMetricSelection metrics = SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare;
        FrequencyBand[] bands = [new(0, 0.5)];
        SpectrumDescription description = new SpectrumDescriber().Describe(
            spectrum,
            "volts",
            new SpectrumDescriptionOptions(metrics, bands),
            Context).Value;
        int binCount = spectrum.Bins.Length;
        long expectedWork = SpectrumDescriber.EstimateWorkUnits(binCount, bands.Length, metrics);
        int bandLayoutBytes = Unsafe.SizeOf<SpectrumBandDescription>();
        long expectedMemory = SpectrumDescriber.EstimateAdditionalMemoryBytes(
            bands.Length,
            metrics,
            "volts".Length,
            spectrum.FrequencyUnit.Length,
            "volts^2 per cycles per seconds".Length,
            "volts^2".Length,
            spectrum.SampleIntervalUnit.Length);

        Assert.Equal("tensorspace.signal.analysis.spectral.description", description.AlgorithmDescriptor.Id);
        Assert.Equal(AlgorithmCapability.Decompose, description.AlgorithmDescriptor.Capability);
        Assert.Equal(1, description.Diagnostics.WorkEstimateVersion);
        Assert.Equal(1, description.Diagnostics.MemoryEstimateVersion);
        Assert.Equal(expectedWork, description.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(expectedMemory, description.Diagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(64, bandLayoutBytes);
    }

    [Fact]
    public void ResidualDescription_DirectStatisticsAndEnergyMatchExactDefinitions()
    {
        double[] values = [3, -4, 5];
        SampledSeries residuals = SeriesFactory.CreateUniformSeries(values, valueUnit: "meters");
        ResidualDescriptionOptions options = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare),
            includeEnergy: true);

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(residuals, options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        BigInteger exactSquares = values.Select(ToUnits).Select(value => value * value)
            .Aggregate(BigInteger.Zero, (sum, value) => sum + value);
        Assert.Equal(RoundPositiveRational(exactSquares, BigInteger.One << 2148),
            BitConverter.DoubleToInt64Bits(result.Value.Energy.Value));
        Assert.Equal("meters^2", result.Value.Diagnostics.EnergyUnit);
        Assert.Equal(Math.Sqrt(50d / 3), result.Value.Statistics.RootMeanSquare.Value, 14);
        Assert.Equal(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare,
            result.Value.Statistics.Options.Metrics);
        Assert.Equal(
            ResidualDescriber.EstimateWorkUnits(values.Length, options.Statistics.Metrics, includeEnergy: true, adaptAuthoritativeRms: false),
            result.Value.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(
            ResidualDescriber.EstimateAdditionalMemoryBytes(
                options.Statistics.Metrics,
                values.Length,
                includeEnergy: true,
                valueUnitLength: residuals.ValueUnit.Length),
            result.Value.Diagnostics.EstimatedAdditionalMemoryBytes);

        long work = result.Value.Diagnostics.EstimatedWorkUnits;
        NumericContext equality = new(budget: new NumericBudget((int)work, 32, TimeSpan.FromSeconds(5)));
        NumericContext below = new(budget: new NumericBudget((int)work - 1, 32, TimeSpan.FromSeconds(5)));
        Assert.True(new ResidualDescriber().Describe(residuals, options, equality).IsSuccess);
        NumericResult<ResidualDescription> rejected = new ResidualDescriber().Describe(residuals, options, below);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    [Fact]
    public void ResidualDescription_ActualT2FitReusesRmsAndBoundsFitWarningRetention()
    {
        double[] values = Enumerable.Range(0, 12)
            .Select(index => Math.Cos((2 * Math.PI * index / 12) * 2) + (index % 3 == 0 ? 0.125 : 0))
            .ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(values, 0.5, "seconds");
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            input,
            new HarmonicFitOptions([2d / 12]),
            Context).Value;
        DescriptiveStatisticSelection selection = DescriptiveStatisticSelection.Mean
            | DescriptiveStatisticSelection.RootMeanSquare;
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(selection), includeEnergy: true);

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(fit, options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(fit.ResidualRootMeanSquare),
            BitConverter.DoubleToInt64Bits(result.Value.Statistics.RootMeanSquare.Value));
        Assert.True(fit.Diagnostics.Warnings.Length <= fit.Components.Length + 2);
        Assert.Same(fit.Diagnostics, result.Value.Diagnostics.FitDiagnostics);
        Assert.Equal(selection, result.Value.Statistics.Options.Metrics);
        Assert.Equal(
            ResidualDescriber.EstimateAdditionalMemoryBytes(
                DescriptiveStatisticSelection.Mean,
                fit.ResidualSeries.Count,
                includeEnergy: true,
                fit.ResidualSeries.ValueUnit.Length,
                fit.Diagnostics.Warnings.Length),
            result.Value.Diagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(fit.Diagnostics.Warnings.Length,
            result.Warnings.Count(warning => fit.Diagnostics.Warnings.Contains(warning)));
    }

    [Fact]
    public void ResidualDescription_T4ResidualsRetainConsumerControlledOriginalCoordinateMapping()
    {
        double[] originalValues = [1, 4, 2, 8, 3, 10, 5];
        SampledSeries original = SeriesFactory.CreateUniformSeries(originalValues, 0.25, "seconds");
        SmoothingResult smoothed = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(5))
            .Smooth(original, Context).Value;
        ResidualDescriptionOptions options = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare),
            includeEnergy: true);

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(
            smoothed.ResidualSeries,
            options,
            Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(smoothed.Diagnostics.OutputSampleCount, result.Value.Diagnostics.ObservationCount);
        Assert.Equal(TimeAxisKind.Uniform, result.Value.Diagnostics.InputAxisKind);
        Assert.False(result.Value.Diagnostics.IsFromHarmonicFit);
        Assert.Equal(4, smoothed.Diagnostics.OutputToInputIndexOffset);
        for (int localIndex = 0; localIndex < smoothed.ResidualSeries.Count; localIndex++)
        {
            int originalEndpoint = localIndex + smoothed.Diagnostics.OutputToInputIndexOffset;
            Assert.Equal(
                original[originalEndpoint] - smoothed.SmoothedSeries[localIndex],
                smoothed.ResidualSeries[localIndex]);
        }
    }

    [Fact]
    public void ResidualDescription_NestedStatisticsAndEnergyCancellationAndFinalPublicationAreAtomic()
    {
        ResidualDescriptionOptions statisticsOptions = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean));
        using CancellationTokenSource nestedCancellation = new();
        ResidualDescriber nestedCancelledDescriber = new(phase =>
        {
            if (phase == "finite-input validation")
            {
                nestedCancellation.Cancel();
            }
        });
        NumericResult<ResidualDescription> nestedCancelled = nestedCancelledDescriber.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3, 4]),
            statisticsOptions,
            new NumericContext(cancellationToken: nestedCancellation.Token));
        Assert.False(nestedCancelled.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, nestedCancelled.ErrorCode);
        Assert.Contains("finite-input validation", nestedCancelled.ErrorMessage);

        using CancellationTokenSource energyCancellation = new();
        int energyCheckpointCount = 0;
        ResidualDescriber energyCancelledDescriber = new(phase =>
        {
            if (phase == "exact residual-energy accumulation"
                && Interlocked.Increment(ref energyCheckpointCount) == 3)
            {
                energyCancellation.Cancel();
            }
        });
        ResidualDescriptionOptions energyOptions = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None),
            includeEnergy: true);
        NumericResult<ResidualDescription> energyCancelled = energyCancelledDescriber.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3, 4]),
            energyOptions,
            new NumericContext(cancellationToken: energyCancellation.Token));
        Assert.False(energyCancelled.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, energyCancelled.ErrorCode);
        Assert.Contains("residual-energy accumulation", energyCancelled.ErrorMessage);

        using CancellationTokenSource publicationCancellation = new();
        ResidualDescriber publicationCancelledDescriber = new(phase =>
        {
            if (phase == "final publication")
            {
                publicationCancellation.Cancel();
            }
        });
        NumericResult<ResidualDescription> publicationCancelled = publicationCancelledDescriber.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            new ResidualDescriptionOptions(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None)),
            new NumericContext(cancellationToken: publicationCancellation.Token));
        Assert.False(publicationCancelled.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, publicationCancelled.ErrorCode);
        Assert.Contains("final publication", publicationCancelled.ErrorMessage);
    }

    [Fact]
    public async Task SpectrumAndResidualDescriptions_AreFullyDeterministicAcrossConcurrentCalls()
    {
        SpectrumResult spectrum = Estimate(
            Enumerable.Range(0, 32).Select(index => Math.Cos((2 * Math.PI * index / 32) * 5)).ToArray(),
            sampleInterval: 0.25);
        SpectrumDescriptionOptions spectrumOptions = new(
            SpectrumMetricSelection.All,
            [new FrequencyBand(0, spectrum.Bins[^1].Frequency), new FrequencyBand(0.25, 0.75)]);
        SpectrumBin[] originalSpectrumBins = spectrum.Bins.ToArray();
        SpectrumDescriber spectrumDescriber = new();
        NumericResult<SpectrumDescription>[] spectrumResults = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() => spectrumDescriber.Describe(spectrum, "unit", spectrumOptions, Context))));
        Assert.All(spectrumResults, result => Assert.True(result.IsSuccess, Failure(result)));
        for (int index = 1; index < spectrumResults.Length; index++)
        {
            AssertSpectrumDescriptionsEqual(spectrumResults[0].Value, spectrumResults[index].Value);
            Assert.Equal(spectrumResults[0].Warnings, spectrumResults[index].Warnings);
        }

        SampledSeries residuals = SeriesFactory.CreateUniformSeries([3, -4, 5, -6, 7]);
        long[] originalResidualBits = residuals.Values.Select(BitConverter.DoubleToInt64Bits).ToArray();
        ResidualDescriptionOptions residualOptions = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.All),
            includeEnergy: true);
        ResidualDescriber residualDescriber = new();
        NumericResult<ResidualDescription>[] residualResults = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() => residualDescriber.Describe(residuals, residualOptions, Context))));
        Assert.All(residualResults, result => Assert.True(result.IsSuccess, Failure(result)));
        for (int index = 1; index < residualResults.Length; index++)
        {
            AssertResidualDescriptionsEqual(residualResults[0].Value, residualResults[index].Value);
            Assert.Equal(residualResults[0].Warnings, residualResults[index].Warnings);
        }

        Assert.Equal(originalSpectrumBins, spectrum.Bins);
        Assert.Equal(originalResidualBits, residuals.Values.Select(BitConverter.DoubleToInt64Bits));
    }

    [Fact]
    public void ResidualDescription_EnergyOverflowDoesNotAffectUnselectedEnergy()
    {
        SampledSeries residuals = SeriesFactory.CreateUniformSeries([double.MaxValue]);
        ResidualDescriptionOptions noEnergy = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.RootMeanSquare));
        NumericResult<ResidualDescription> withoutEnergy = new ResidualDescriber().Describe(residuals, noEnergy, Context);
        Assert.True(withoutEnergy.IsSuccess, Failure(withoutEnergy));
        Assert.Equal(double.MaxValue, withoutEnergy.Value.Statistics.RootMeanSquare.Value);

        ResidualDescriptionOptions withEnergy = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.RootMeanSquare),
            includeEnergy: true);
        NumericResult<ResidualDescription> withEnergyResult = new ResidualDescriber().Describe(residuals, withEnergy, Context);
        Assert.False(withEnergyResult.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NumericalFailure, withEnergyResult.ErrorCode);
    }

    [Fact]
    public void ResidualDescription_FitOverloadPublishesAuthoritativeRmsAndRetainsFitWarnings()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, -1, 3, 0, -2]);
        HarmonicFitResult originalFit = new HarmonicRegressor().Fit(
            input,
            new HarmonicFitOptions([]),
            Context).Value;
        const double authoritativeRms = 123.5;
        HarmonicFitResult fit = new(
            originalFit.Options,
            originalFit.InterceptAtCenter,
            originalFit.LinearTrendSlopePerSample,
            originalFit.Components,
            originalFit.ReconstructedSeries,
            originalFit.ResidualSeries,
            authoritativeRms,
            originalFit.ResidualDegreesOfFreedom,
            originalFit.Diagnostics);
        DescriptiveStatisticSelection selection = DescriptiveStatisticSelection.Mean
            | DescriptiveStatisticSelection.RootMeanSquare;
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(selection));

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(fit, options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(authoritativeRms, result.Value.Statistics.RootMeanSquare.Value);
        Assert.Equal(selection, result.Value.Statistics.Options.Metrics);
        Assert.Same(fit.Diagnostics, result.Value.Diagnostics.FitDiagnostics);
        Assert.All(fit.Diagnostics.Warnings, warning => Assert.Contains(result.Warnings, item => item == warning));
    }

    [Fact]
    public void ResidualDescription_RejectsNonFiniteInputRegardlessOfSeriesPolicy()
    {
        SampledSeries residuals = SeriesFactory.CreateUniformSeries([1, double.PositiveInfinity, 2]);
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None));

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(residuals, options, Context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NonFiniteInput, result.ErrorCode);
    }

    [Fact]
    public void ResidualDescription_AllowsTimestampedStatisticsAndReportsNestedBudgetFailure()
    {
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None));
        SampledSeries timestamped = SeriesFactory.CreateTimestampedSeries([1, 2, 3]);
        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(timestamped, options, Context);
        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(TimeAxisKind.Timestamped, result.Value.Diagnostics.InputAxisKind);

        NumericContext constrainedContext = new(
            budget: new NumericBudget(100_000, 1, TimeSpan.FromSeconds(10)));
        NumericResult<ResidualDescription> constrained = new ResidualDescriber().Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            options,
            constrainedContext);
        Assert.False(constrained.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, constrained.ErrorCode);
        Assert.Contains("MiB is required", constrained.ErrorMessage);

        NumericContext minimumAcceptedContext = new(
            budget: new NumericBudget(100_000, 2, TimeSpan.FromSeconds(10)));
        NumericResult<ResidualDescription> minimumAccepted = new ResidualDescriber().Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            options,
            minimumAcceptedContext);
        Assert.True(minimumAccepted.IsSuccess, Failure(minimumAccepted));
    }

    [Fact]
    public void ResidualDescription_NestedStatisticsSharesCancellationAndOuterClock()
    {
        using CancellationTokenSource cancellation = new();
        int initialCheckCount = 0;
        ResidualDescriber cancelledDescriber = new(phase =>
        {
            if (phase == "initial preflight" && Interlocked.Increment(ref initialCheckCount) == 2)
            {
                cancellation.Cancel();
            }
        });
        NumericContext cancellationContext = new(cancellationToken: cancellation.Token);
        ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None));
        NumericResult<ResidualDescription> cancelled = cancelledDescriber.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            options,
            cancellationContext);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, cancelled.ErrorCode);

        NumericContext timedContext = new(budget: new NumericBudget(100_000, 32, TimeSpan.FromSeconds(1)));
        ResidualDescriber timedDescriber = new(null, _ => TimeSpan.FromSeconds(1));
        NumericResult<ResidualDescription> timed = timedDescriber.Describe(
            SeriesFactory.CreateUniformSeries([1, 2, 3]),
            options,
            timedContext);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, timed.ErrorCode);
    }

    [Fact]
    public void ResidualDescription_ExactPositiveEnergyUnderflowProducesWarning()
    {
        ResidualDescriptionOptions options = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None),
            includeEnergy: true);
        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(
            SeriesFactory.CreateUniformSeries([double.Epsilon]),
            options,
            Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.Energy.Value));
        Assert.Equal(AnalysisWarningCodes.NonzeroUnderflow, Assert.Single(result.Warnings).Code);
    }

    [Fact]
    public void HarmonicComponents_AreNotGenerallyOrthogonalOverFiniteRecords()
    {
        double a0 = Math.Cos(Math.PI * 0 / 3);
        double a1 = Math.Cos(Math.PI * 1 / 3);
        double b0 = Math.Cos(Math.PI * 0 / 4);
        double b1 = Math.Cos(Math.PI * 1 / 4);
        double componentInnerProduct = (a0 * b0) + (a1 * b1);
        double combinedEnergy = ((a0 + b0) * (a0 + b0)) + ((a1 + b1) * (a1 + b1));
        double separateEnergySum = (a0 * a0) + (a1 * a1) + (b0 * b0) + (b1 * b1);

        Assert.NotEqual(0, componentInnerProduct);
        Assert.NotEqual(combinedEnergy, separateEnergySum);
    }

    private static SpectrumResult Estimate(double[] samples, double sampleInterval = 1)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(samples, sampleInterval, "seconds");
        WindowDefinition window = WindowFunction.Create(samples.Length, WindowType.Rectangular);
        NumericResult<SpectrumResult> result = new SpectralEstimator().Estimate(input, window, Context);
        Assert.True(result.IsSuccess, Failure(result));
        return result.Value;
    }

    private static bool IsIncluded(SpectrumBin bin, int index, int binCount, FrequencyBand band)
    {
        return bin.Frequency >= band.LowerFrequency
            && (bin.Frequency < band.UpperFrequency
                || (index == binCount - 1 && band.UpperFrequency == bin.Frequency));
    }

    private static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & ((1UL << 52) - 1);
        if (exponent != 0)
        {
            significand |= 1UL << 52;
        }

        int shift = exponent == 0 ? 0 : exponent - 1;
        BigInteger magnitude = (BigInteger)significand << shift;
        return (bits >> 63) == 0 ? magnitude : -magnitude;
    }

    private static long RoundPositiveRational(BigInteger numerator, BigInteger denominator)
    {
        Assert.True(numerator >= 0);
        Assert.True(denominator > 0);
        if (numerator.IsZero)
        {
            return 0;
        }

        BigInteger scaledNumerator = numerator << 1074;
        ulong low = 0;
        ulong high = 0x7fef_ffff_ffff_ffff;
        while (low < high)
        {
            ulong middle = low + ((high - low + 1) / 2);
            if (ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)middle))) * denominator <= scaledNumerator)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low == 0x7fef_ffff_ffff_ffff)
        {
            throw new ArithmeticException("The oracle fixture exceeds the finite binary64 range.");
        }

        BigInteger midpointUnits = ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)low)))
            + ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)(low + 1))));
        int midpointComparison = (scaledNumerator << 1).CompareTo(midpointUnits * denominator);
        ulong rounded = midpointComparison > 0 || (midpointComparison == 0 && (low & 1) != 0)
            ? low + 1
            : low;
        return unchecked((long)rounded);
    }

    private static string Failure<T>(NumericResult<T> result)
    {
        return result.IsSuccess ? string.Empty : $"{result.ErrorCode}: {result.ErrorMessage}";
    }

    private static T Require<T>(NumericResult<T> result)
    {
        Assert.True(result.IsSuccess, Failure(result));
        return result.Value;
    }

    private static void AssertMetricEqual(AnalysisMetric expected, AnalysisMetric actual)
    {
        Assert.Equal(expected.State, actual.State);
        Assert.Equal(expected.ReasonCode, actual.ReasonCode);
        if (expected.State == AnalysisMetricState.Available)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(expected.Value),
                BitConverter.DoubleToInt64Bits(actual.Value));
        }
    }

    private static void AssertMetricSelection(
        AnalysisMetric metric,
        SpectrumMetricSelection selection,
        SpectrumMetricSelection requested)
    {
        Assert.Equal(
            (selection & requested) != 0,
            metric.State != AnalysisMetricState.NotRequested);
    }

    private static void AssertSpectrumDescriptionsEqual(SpectrumDescription expected, SpectrumDescription actual)
    {
        Assert.Equal(expected.Options.Metrics, actual.Options.Metrics);
        Assert.Equal(expected.ValueUnit, actual.ValueUnit);
        Assert.Equal(expected.FrequencyUnit, actual.FrequencyUnit);
        Assert.Equal(expected.PowerSpectralDensityUnit, actual.PowerSpectralDensityUnit);
        Assert.Equal(expected.MeanSquareUnit, actual.MeanSquareUnit);
        Assert.Equal(expected.RelativePowerUnit, actual.RelativePowerUnit);
        Assert.Equal(expected.PeriodUnit, actual.PeriodUnit);
        Assert.Equal(expected.AlgorithmDescriptor, actual.AlgorithmDescriptor);
        Assert.Equal(expected.DominantBinIndex, actual.DominantBinIndex);
        AssertMetricEqual(expected.TotalWindowEnergyNormalizedMeanSquare, actual.TotalWindowEnergyNormalizedMeanSquare);
        AssertMetricEqual(expected.DominantFrequency, actual.DominantFrequency);
        AssertMetricEqual(expected.DominantPeriod, actual.DominantPeriod);
        AssertMetricEqual(expected.SpectralCentroid, actual.SpectralCentroid);
        Assert.Equal(expected.Bands.Length, actual.Bands.Length);
        for (int index = 0; index < expected.Bands.Length; index++)
        {
            Assert.Equal(expected.Bands[index].Band, actual.Bands[index].Band);
            AssertMetricEqual(expected.Bands[index].BandWindowEnergyNormalizedMeanSquare, actual.Bands[index].BandWindowEnergyNormalizedMeanSquare);
            AssertMetricEqual(expected.Bands[index].RelativeBandPower, actual.Bands[index].RelativeBandPower);
        }

        Assert.Equal(expected.Diagnostics.AlgorithmDescriptor, actual.Diagnostics.AlgorithmDescriptor);
        Assert.Equal(expected.Diagnostics.SampleCount, actual.Diagnostics.SampleCount);
        Assert.Equal(expected.Diagnostics.BinCount, actual.Diagnostics.BinCount);
        Assert.Equal(expected.Diagnostics.BandCount, actual.Diagnostics.BandCount);
        Assert.Equal(expected.Diagnostics.SampleInterval, actual.Diagnostics.SampleInterval);
        Assert.Equal(expected.Diagnostics.SampleIntervalUnit, actual.Diagnostics.SampleIntervalUnit);
        Assert.Equal(expected.Diagnostics.FrequencyResolution, actual.Diagnostics.FrequencyResolution);
        Assert.Equal(expected.Diagnostics.Metrics, actual.Diagnostics.Metrics);
        Assert.Equal(expected.Diagnostics.IsZeroSpectrum, actual.Diagnostics.IsZeroSpectrum);
        Assert.Equal(expected.Diagnostics.WorkEstimateVersion, actual.Diagnostics.WorkEstimateVersion);
        Assert.Equal(expected.Diagnostics.EstimatedWorkUnits, actual.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(expected.Diagnostics.MemoryEstimateVersion, actual.Diagnostics.MemoryEstimateVersion);
        Assert.Equal(expected.Diagnostics.EstimatedAdditionalMemoryBytes, actual.Diagnostics.EstimatedAdditionalMemoryBytes);
    }

    private static void AssertResidualDescriptionsEqual(ResidualDescription expected, ResidualDescription actual)
    {
        Assert.Equal(expected.Options.Statistics.Metrics, actual.Options.Statistics.Metrics);
        Assert.Equal(expected.Options.IncludeEnergy, actual.Options.IncludeEnergy);
        Assert.Equal(expected.Statistics.ObservationCount, actual.Statistics.ObservationCount);
        Assert.Equal(expected.Statistics.InputAxisKind, actual.Statistics.InputAxisKind);
        Assert.Equal(expected.Statistics.ValueUnit, actual.Statistics.ValueUnit);
        Assert.Equal(expected.Statistics.AlgorithmDescriptor, actual.Statistics.AlgorithmDescriptor);
        Assert.Equal(expected.Statistics.WorkEstimateVersion, actual.Statistics.WorkEstimateVersion);
        Assert.Equal(expected.Statistics.EstimatedWorkUnits, actual.Statistics.EstimatedWorkUnits);
        Assert.Equal(expected.Statistics.MemoryEstimateVersion, actual.Statistics.MemoryEstimateVersion);
        Assert.Equal(expected.Statistics.EstimatedAdditionalMemoryBytes, actual.Statistics.EstimatedAdditionalMemoryBytes);
        AssertMetricEqual(expected.Energy, actual.Energy);
        AssertMetricEqual(expected.Statistics.Minimum, actual.Statistics.Minimum);
        AssertMetricEqual(expected.Statistics.Maximum, actual.Statistics.Maximum);
        AssertMetricEqual(expected.Statistics.Range, actual.Statistics.Range);
        AssertMetricEqual(expected.Statistics.Mean, actual.Statistics.Mean);
        AssertMetricEqual(expected.Statistics.PopulationVariance, actual.Statistics.PopulationVariance);
        AssertMetricEqual(expected.Statistics.SampleVariance, actual.Statistics.SampleVariance);
        AssertMetricEqual(expected.Statistics.PopulationStandardDeviation, actual.Statistics.PopulationStandardDeviation);
        AssertMetricEqual(expected.Statistics.SampleStandardDeviation, actual.Statistics.SampleStandardDeviation);
        AssertMetricEqual(expected.Statistics.RootMeanSquare, actual.Statistics.RootMeanSquare);
        AssertMetricEqual(expected.Statistics.MeanAbsoluteDeviation, actual.Statistics.MeanAbsoluteDeviation);
        AssertMetricEqual(expected.Statistics.NetChange, actual.Statistics.NetChange);
        Assert.Equal(expected.Diagnostics.AlgorithmDescriptor, actual.Diagnostics.AlgorithmDescriptor);
        Assert.Equal(expected.Diagnostics.ObservationCount, actual.Diagnostics.ObservationCount);
        Assert.Equal(expected.Diagnostics.InputAxisKind, actual.Diagnostics.InputAxisKind);
        Assert.Equal(expected.Diagnostics.ValueUnit, actual.Diagnostics.ValueUnit);
        Assert.Equal(expected.Diagnostics.EnergyUnit, actual.Diagnostics.EnergyUnit);
        Assert.Equal(expected.Diagnostics.IncludesEnergy, actual.Diagnostics.IncludesEnergy);
        Assert.Equal(expected.Diagnostics.IsFromHarmonicFit, actual.Diagnostics.IsFromHarmonicFit);
        Assert.Equal(expected.Diagnostics.FitDiagnostics, actual.Diagnostics.FitDiagnostics);
        Assert.Equal(expected.Diagnostics.StatisticsWorkUnits, actual.Diagnostics.StatisticsWorkUnits);
        Assert.Equal(expected.Diagnostics.WorkEstimateVersion, actual.Diagnostics.WorkEstimateVersion);
        Assert.Equal(expected.Diagnostics.EstimatedWorkUnits, actual.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(expected.Diagnostics.MemoryEstimateVersion, actual.Diagnostics.MemoryEstimateVersion);
        Assert.Equal(expected.Diagnostics.EstimatedAdditionalMemoryBytes, actual.Diagnostics.EstimatedAdditionalMemoryBytes);
    }
}
