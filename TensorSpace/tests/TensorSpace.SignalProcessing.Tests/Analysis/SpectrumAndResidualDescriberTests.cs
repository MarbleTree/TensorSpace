using System.Collections.Immutable;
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
        SpectrumResult spectrum = CreateSpectrum(2, 1, [1, 2]);
        SpectrumDescriptionOptions options = new(
            SpectrumMetricSelection.BandWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.RelativeBandPower,
            [new FrequencyBand(0, 0.5), new FrequencyBand(0.1, 0.2)]);

        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(spectrum, "unit", options, Context);

        Assert.True(result.IsSuccess, Failure(result));
        Assert.Equal(1.5, result.Value.Bands[0].BandWindowEnergyNormalizedMeanSquare.Value);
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
    public void SpectrumDescription_ExactPositiveUnderflowWarnsButEmptyBandZeroDoesNot()
    {
        SpectrumResult spectrum = CreateSpectrum(2, double.MaxValue, [double.Epsilon, 0]);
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
    public void SpectrumDescription_RejectsNonFiniteSuppliedPsd()
    {
        SpectrumResult spectrum = CreateSpectrum(2, 1, [double.NaN, 0]);
        NumericResult<SpectrumDescription> result = new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.None),
            Context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.InvalidSpectrum, result.ErrorCode);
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

    private static SpectrumResult CreateSpectrum(int sampleCount, double sampleInterval, double[] powers)
    {
        Assert.Equal((sampleCount / 2) + 1, powers.Length);
        WindowDefinition window = WindowFunction.Create(sampleCount, WindowType.Rectangular);
        double resolution = SpectralFrequencyResolution.Calculate(sampleCount, sampleInterval);
        ImmutableArray<SpectrumBin>.Builder bins = ImmutableArray.CreateBuilder<SpectrumBin>(powers.Length);
        for (int index = 0; index < powers.Length; index++)
        {
            bins.Add(new SpectrumBin(
                index,
                (double)index / sampleCount,
                index * resolution,
                0,
                0,
                0,
                0,
                powers[index]));
        }

        return new SpectrumResult(
            sampleCount,
            sampleInterval,
            "seconds",
            resolution,
            window,
            bins.MoveToImmutable());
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
}
