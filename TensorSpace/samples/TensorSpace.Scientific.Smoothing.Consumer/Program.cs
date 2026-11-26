using System.Globalization;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Spectral;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Analysis.Differential;
using TensorSpace.SignalProcessing.Analysis.TurningPoints;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.Serialization.Json;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

const int inputCount = 100;
const double sampleInterval = 0.5;
const string sampleIntervalUnit = "seconds";
const string valueUnit = "unitless";
const double lowFrequency = 0.04;
const double highFrequency = 0.18;
const double perturbationFrequency = 0.27;
const double baseline = 1.25;
const double trendSlope = 0.012;
const double lowAmplitude = 1.4;
const double lowPhase = 0.31;
const double highAmplitude = 0.65;
const double highPhase = -0.22;
const double perturbationAmplitude = 0.025;
const double perturbationPhase = 0.51;

double inputCenter = (inputCount - 1) / 2d;
double[] inputValues = Enumerable.Range(0, inputCount)
    .Select(index => baseline
        + (trendSlope * (index - inputCenter))
        + (lowAmplitude * Math.Cos((2 * Math.PI * lowFrequency * index) + lowPhase))
        + (highAmplitude * Math.Cos((2 * Math.PI * highFrequency * index) + highPhase))
        + (perturbationAmplitude * Math.Cos((2 * Math.PI * perturbationFrequency * index) + perturbationPhase)))
    .ToArray();
SampledSeries original = new(inputValues, TimeAxis.CreateUniform(inputCount, sampleInterval, sampleIntervalUnit), valueUnit);
NumericContext context = new();
(int WindowSize, ISignalSmoother Smoother)[] configurations =
[
    (1, new IdentitySmoother()),
    (2, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2))),
    (3, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3))),
    (5, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(5)))
];

Console.WriteLine("TensorSpace trailing-SMA scientific consumer example");
Console.WriteLine("Deterministic synthetic data only; historical reconstruction is not forecasting.");
Console.WriteLine($"Input: N={inputCount}, dt={sampleInterval:R} {sampleIntervalUnit}, value unit={valueUnit}");
Console.WriteLine($"Components: baseline={baseline:R}, trend/sample={trendSlope:R}, fLow={lowFrequency:R}, fHigh={highFrequency:R}, optional deterministic perturbation f={perturbationFrequency:R}");
Console.WriteLine();

foreach ((int windowSize, ISignalSmoother smoother) in configurations)
{
    NumericResult<SmoothingResult> smoothingResult = smoother.Smooth(original, context);
    if (!smoothingResult.IsSuccess)
    {
        Console.Error.WriteLine($"Smoothing failed: {smoothingResult.ErrorCode}: {smoothingResult.ErrorMessage}");
        return 1;
    }

    SmoothingResult smoothed = smoothingResult.Value;
    int offset = smoothed.Diagnostics.OutputToInputIndexOffset;
    int outputCount = smoothed.SmoothedSeries.Count;
    double delay = smoothed.Diagnostics.TheoreticalGroupDelaySamples ?? 0;
    NumericResult<TurningPointResult> extremaResult = new LocalExtremaDetector().Detect(smoothed.SmoothedSeries, context);
    if (!extremaResult.IsSuccess)
    {
        Console.Error.WriteLine($"Turning-point analysis failed for window {windowSize}: {extremaResult.ErrorCode}: {extremaResult.ErrorMessage}");
        return 1;
    }

    foreach (TurningPoint turningPoint in extremaResult.Value.TurningPoints.Take(3))
    {
        Console.WriteLine($"Observed smoothed-signal {turningPoint.Kind}: local representative={turningPoint.RepresentativeIndex}, plateau=[{turningPoint.PlateauStartIndex},{turningPoint.PlateauEndIndex}], confirmation/availability={turningPoint.AvailabilityIndex}; original coordinates add offset {offset}, including confirmation. This is not a prediction or a claim about raw-input extrema.");
    }

    BackwardDifferenceAnalyzer differenceAnalyzer = new();
    NumericResult<FirstDifferenceResult> rawDifferenceResult = differenceAnalyzer.FirstDifference(smoothed.SmoothedSeries, context);
    if (!rawDifferenceResult.IsSuccess)
    {
        Console.Error.WriteLine($"First-difference analysis failed for window {windowSize}: {rawDifferenceResult.ErrorCode}: {rawDifferenceResult.ErrorMessage}");
        return 1;
    }

    NumericResult<SecondDifferenceResult> secondDifferenceResult = differenceAnalyzer.SecondDifference(smoothed.SmoothedSeries, context);
    if (!secondDifferenceResult.IsSuccess)
    {
        Console.Error.WriteLine($"Second-difference analysis failed for window {windowSize}: {secondDifferenceResult.ErrorCode}: {secondDifferenceResult.ErrorMessage}");
        return 1;
    }

    NumericResult<SecondDividedDifferenceResult> secondDividedDifferenceResult = differenceAnalyzer.SecondDividedDifference(smoothed.SmoothedSeries, context);
    if (!secondDividedDifferenceResult.IsSuccess)
    {
        Console.Error.WriteLine($"Second divided-difference analysis failed for window {windowSize}: {secondDividedDifferenceResult.ErrorCode}: {secondDividedDifferenceResult.ErrorMessage}");
        return 1;
    }

    NumericResult<FirstDividedDifferenceResult> dividedDifferenceResult = differenceAnalyzer.FirstDividedDifference(smoothed.SmoothedSeries, context);
    if (!dividedDifferenceResult.IsSuccess)
    {
        Console.Error.WriteLine($"First divided-difference analysis failed for window {windowSize}: {dividedDifferenceResult.ErrorCode}: {dividedDifferenceResult.ErrorMessage}");
        return 1;
    }

    DifferentialDiagnostics differenceDiagnostics = rawDifferenceResult.Value.Diagnostics;
    double originalEvaluationCoordinate = offset + differenceDiagnostics.EvaluationCoordinateOffset;
    double originalAvailabilityCoordinate = offset + differenceDiagnostics.AvailabilityCoordinateOffset;
    HarmonicFitOptions fitOptions = new([lowFrequency, highFrequency, perturbationFrequency], includeLinearTrend: true);
    NumericResult<HarmonicFitResult> fitResult = new HarmonicRegressor().Fit(smoothed.SmoothedSeries, fitOptions, context);
    if (!fitResult.IsSuccess)
    {
        Console.Error.WriteLine($"Harmonic fit failed for window {windowSize}: {fitResult.ErrorCode}: {fitResult.ErrorMessage}");
        return 1;
    }

    HarmonicFitResult fit = fitResult.Value;
    HarmonicFitResult? residualFit = null;
    if (windowSize > 1)
    {
        NumericResult<HarmonicFitResult> residualFitResult = new HarmonicRegressor().Fit(
            smoothed.ResidualSeries,
            new HarmonicFitOptions([lowFrequency, highFrequency, perturbationFrequency]),
            context);
        if (!residualFitResult.IsSuccess)
        {
            Console.Error.WriteLine($"Residual fit failed for window {windowSize}: {residualFitResult.ErrorCode}: {residualFitResult.ErrorMessage}");
            return 1;
        }

        residualFit = residualFitResult.Value;
    }

    NumericResult<SpectrumResult> spectrumResult = new SpectralEstimator().Estimate(
        smoothed.SmoothedSeries,
        WindowFunction.Create(outputCount, WindowType.Rectangular),
        context);
    if (!spectrumResult.IsSuccess)
    {
        Console.Error.WriteLine($"Spectrum failed for window {windowSize}: {spectrumResult.ErrorCode}: {spectrumResult.ErrorMessage}");
        return 1;
    }

    SpectrumDescription spectrumDescription = Require(
        new SpectrumDescriber().Describe(
            spectrumResult.Value,
            smoothed.SmoothedSeries.ValueUnit,
            new SpectrumDescriptionOptions(
                SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare | SpectrumMetricSelection.DominantFrequency),
            context),
        $"Spectrum description for window {windowSize}");
    ResidualDescription residualDescription = Require(
        new ResidualDescriber().Describe(
            fitResult.Value,
            new ResidualDescriptionOptions(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.All), includeEnergy: true),
            context),
        $"Harmonic-fit residual description for window {windowSize}");
    DescriptiveStatisticsResult smoothedResidualStatistics = Require(
        new DescriptiveStatisticsAnalyzer().Analyze(
            smoothed.ResidualSeries,
            DescriptiveStatisticsOptions.All,
            context),
        $"Smoothing-residual statistics for window {windowSize}");
    LinearTrendResult globalTrend = Require(
        new TrendAnalyzer().AnalyzeGlobal(smoothed.SmoothedSeries, context),
        $"Global trend for window {windowSize}");
    RollingTrendResult trailingTrend = Require(
        new TrendAnalyzer().AnalyzeTrailing(
            smoothed.SmoothedSeries,
            new TrailingTrendOptions(Math.Min(10, outputCount)),
            context),
        $"Trailing trend for window {windowSize}");

    Console.WriteLine($"Algorithm: {smoothed.Diagnostics.AlgorithmDescriptor.Id} v{smoothed.Diagnostics.AlgorithmDescriptor.Version}");
    Console.WriteLine($"Counts: input={smoothed.Diagnostics.InputSampleCount}, output={smoothed.Diagnostics.OutputSampleCount}, window={windowSize}, warm-up={smoothed.Diagnostics.WarmupSampleCount}, offset={offset}, group delay={delay:R} samples");
    Console.WriteLine($"Coordinates: originalIndex=localIndex+{offset}; local center={fit.Diagnostics.CenterSampleIndex:R}, original center={fit.Diagnostics.CenterSampleIndex + offset:R}");
    Console.WriteLine($"Differences: first raw/divided={rawDifferenceResult.Value.Series.Count}/{dividedDifferenceResult.Value.Series.Count}; second raw/divided={secondDifferenceResult.Value.Series.Count}/{secondDividedDifferenceResult.Value.Series.Count}; units={rawDifferenceResult.Value.Series.ValueUnit}/{dividedDifferenceResult.Value.Series.ValueUnit}; original evaluation=j+{originalEvaluationCoordinate:R}, availability=j+{originalAvailabilityCoordinate:R}");
    Console.WriteLine($"Spectrum: bins={spectrumResult.Value.Bins.Length}, df={spectrumResult.Value.FrequencyResolution:R} cycles/{sampleIntervalUnit}; nearest-bin measurements include record-length leakage/window effects");
    Console.WriteLine($"Optional descriptions: dominant-frequency state={spectrumDescription.DominantFrequency.State}; fit-residual energy state={residualDescription.Energy.State}; smoothed-residual mean state={smoothedResidualStatistics.Mean.State}");
    Console.WriteLine($"Optional trends: global slope={globalTrend.RegressionSlopePerInterval:R} {globalTrend.SlopePerIntervalUnit}; trailing outputs={trailingTrend.OutputCount}, upstream offset={trailingTrend.OutputToInputIndexOffset}, evaluation center={trailingTrend.EvaluationCenterOffset:R}, causal right-endpoint={trailingTrend.IsCausalAtRightEndpoint}");

    foreach ((double frequency, double knownAmplitude, double knownPhase, string label) in new[]
    {
        (lowFrequency, lowAmplitude, lowPhase, "low"),
        (highFrequency, highAmplitude, highPhase, "high"),
        (perturbationFrequency, perturbationAmplitude, perturbationPhase, "perturbation")
    })
    {
        (double responseReal, double responseImaginary) = CalculateResponse(frequency, windowSize);
        double expectedAmplitude = knownAmplitude * Hypot(responseReal, responseImaginary);
        double expectedPhase = WrapPhase(
            (2 * Math.PI * frequency * (offset + fit.Diagnostics.CenterSampleIndex))
            + knownPhase
            + Math.Atan2(responseImaginary, responseReal));
        FittedHarmonicComponent measuredComponent = fit.Components.Single(component => component.FrequencyCyclesPerSample == frequency);
        double amplitudeError = Math.Abs(measuredComponent.Amplitude - expectedAmplitude);
        double relativeAmplitudeError = expectedAmplitude == 0 ? 0 : amplitudeError / Math.Abs(expectedAmplitude);
        double phaseError = Math.Abs(WrapPhase(measuredComponent.PhaseRadians!.Value - expectedPhase));
        int nearestBin = Math.Clamp((int)Math.Round(frequency * outputCount), 0, spectrumResult.Value.Bins.Length - 1);
        double measuredBinAmplitude = spectrumResult.Value.Bins[nearestBin].OneSidedAmplitude;
        double? measuredResidualAmplitude = residualFit?.Components
            .Single(component => component.FrequencyCyclesPerSample == frequency)
            .Amplitude;
        double expectedResidualAmplitude = knownAmplitude * Hypot(1 - responseReal, -responseImaginary);

        Console.WriteLine($"  {label} f={frequency:R}: H=({responseReal:R},{responseImaginary:R}), |H|={Hypot(responseReal, responseImaginary):R}, expected amplitude={expectedAmplitude:R}, fitted={measuredComponent.Amplitude:R}, abs error={amplitudeError:R}, relative error={relativeAmplitudeError:R}, expected centered phase={expectedPhase:R}, fitted phase={measuredComponent.PhaseRadians:R}, wrapped error={phaseError:R}");
        Console.WriteLine($"    FFT nearest bin={nearestBin}, fbin={spectrumResult.Value.Bins[nearestBin].FrequencyCyclesPerSample:R}, measured amplitude={measuredBinAmplitude:R}; leakage makes this a descriptive bin value, not a pure-tone response estimate");
        Console.WriteLine($"    Residual component: expected amplitude={expectedResidualAmplitude:R}, fitted={(measuredResidualAmplitude?.ToString("R", CultureInfo.InvariantCulture) ?? "0 (identity)")}");
    }

    double residualRms = CalculateRms(smoothed.ResidualSeries.Values);
    double maximumAbsoluteResidual = smoothed.ResidualSeries.Values.Max(Math.Abs);
    Console.WriteLine($"Reconstruction RMS={fit.ResidualRootMeanSquare:R}; aligned residual RMS={residualRms:R}, max |residual|={maximumAbsoluteResidual:R}");
    Console.WriteLine($"Residual convention: input[localIndex+{offset}] - smoothed[localIndex]; residual is signal content, not presumed noise");

    HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();
    double[] localCoordinates = [0, fit.Diagnostics.CenterSampleIndex, outputCount - 1d];
    HarmonicModelSnapshot evaluationModel = snapshot;
    if (windowSize == 5)
    {
        NumericResult<string> serialized = HarmonicModelJson.Serialize(snapshot);
        if (!serialized.IsSuccess)
        {
            Console.Error.WriteLine($"Snapshot serialization failed: {serialized.ErrorCode}: {serialized.ErrorMessage}");
            return 1;
        }

        NumericResult<HarmonicModelSnapshot> restored = HarmonicModelJson.Deserialize(serialized.Value);
        if (!restored.IsSuccess)
        {
            Console.Error.WriteLine($"Snapshot restoration failed: {restored.ErrorCode}: {restored.ErrorMessage}");
            return 1;
        }

        evaluationModel = restored.Value;
        Console.WriteLine($"Snapshot JSON roundtrip: {serialized.Value.Length} chars, restored training count={evaluationModel.Parameters.TrainingSampleCount}, local center={evaluationModel.Parameters.CenterSampleIndex:R}; smoothing metadata remains consumer-owned");
    }

    foreach (double localCoordinate in localCoordinates)
    {
        NumericResult<double> evaluation = new HarmonicModelEvaluator().Evaluate(evaluationModel, localCoordinate, context);
        if (!evaluation.IsSuccess)
        {
            Console.Error.WriteLine($"Model evaluation failed at local {localCoordinate:R}: {evaluation.ErrorCode}: {evaluation.ErrorMessage}");
            return 1;
        }

        double originalCoordinate = localCoordinate + offset;
        Console.WriteLine($"Model evaluation: local={localCoordinate:R} -> original={originalCoordinate:R}, value={evaluation.Value:R} {valueUnit}");
    }

    Console.WriteLine();
}

const int fftWindowSize = 5;
const int fftOutputCount = 252;
const int fftInputCount = fftOutputCount + fftWindowSize - 1;
const int fftToneBin = 7;
double fftToneFrequency = (double)fftToneBin / fftOutputCount;
double[] coherentTone = Enumerable.Range(0, fftInputCount)
    .Select(index => 2.4 * Math.Cos((2 * Math.PI * fftToneFrequency * index) + 0.23))
    .ToArray();
SampledSeries coherentInput = new(
    coherentTone,
    TimeAxis.CreateUniform(fftInputCount, sampleInterval, sampleIntervalUnit),
    valueUnit);
SmoothingResult coherentSmoothed = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(fftWindowSize))
    .Smooth(coherentInput, context).Value;
SampledSeries endpointAlignedOriginal = new(
    coherentTone[(fftWindowSize - 1)..],
    TimeAxis.CreateUniform(fftOutputCount, sampleInterval, sampleIntervalUnit),
    valueUnit);
SpectralEstimator fftEstimator = new();
SpectrumResult smoothedFft = fftEstimator.Estimate(
    coherentSmoothed.SmoothedSeries,
    WindowFunction.Create(fftOutputCount, WindowType.Rectangular),
    context).Value;
SpectrumResult alignedFft = fftEstimator.Estimate(
    endpointAlignedOriginal,
    WindowFunction.Create(fftOutputCount, WindowType.Rectangular),
    context).Value;
(double expectedResponseReal, double expectedResponseImaginary) = CalculateResponse(fftToneFrequency, fftWindowSize);
double expectedFftAttenuation = Hypot(expectedResponseReal, expectedResponseImaginary);
double measuredFftAttenuation = smoothedFft.Bins[fftToneBin].OneSidedAmplitude
    / alignedFft.Bins[fftToneBin].OneSidedAmplitude;
Console.WriteLine($"Coherent FFT isolation: input N={fftInputCount}, transformed/aligned N={fftOutputCount}, bin={fftToneBin}, f={fftToneFrequency:R}");
Console.WriteLine($"  expected |H|={expectedFftAttenuation:R}, measured same-length smoothed/aligned-original amplitude ratio={measuredFftAttenuation:R}, absolute error={Math.Abs(expectedFftAttenuation - measuredFftAttenuation):R}, relative error={Math.Abs(expectedFftAttenuation - measuredFftAttenuation) / expectedFftAttenuation:R}");
Console.WriteLine($"  Both spectra use df={smoothedFft.FrequencyResolution:R} cycles/{sampleIntervalUnit}, a rectangular window, identical endpoint-aligned record lengths, and the same coherent bin.");

Console.WriteLine("No external data, network access, forecasting method, or domain-specific interpretation was used.");

Console.WriteLine();
Console.WriteLine("Standalone public capabilities (independent of an analysis pipeline)");
foreach ((int windowSize, ISignalSmoother smoother) in configurations)
{
    SmoothingResult standaloneSmoothing = Require(smoother.Smooth(original, context), $"Standalone smoothing width {windowSize}");
    Console.WriteLine($"Smoothing width {windowSize}: output N={standaloneSmoothing.SmoothedSeries.Count}, input offset={standaloneSmoothing.Diagnostics.OutputToInputIndexOffset}, phase delay={standaloneSmoothing.Diagnostics.TheoreticalGroupDelaySamples:R}");
}

DescriptiveStatisticsResult standaloneStatistics = Require(
    new DescriptiveStatisticsAnalyzer().Analyze(original, DescriptiveStatisticsOptions.All, context),
    "Standalone descriptive statistics");
TurningPointResult standaloneExtrema = Require(
    new LocalExtremaDetector().Detect(original, context),
    "Standalone observed extrema");
BackwardDifferenceAnalyzer standaloneDifferences = new();
_ = Require(standaloneDifferences.FirstDifference(original, context), "Standalone first difference");
_ = Require(standaloneDifferences.FirstDividedDifference(original, context), "Standalone first divided difference");
_ = Require(standaloneDifferences.SecondDifference(original, context), "Standalone second difference");
_ = Require(standaloneDifferences.SecondDividedDifference(original, context), "Standalone second divided difference");
LinearTrendResult standaloneGlobalTrend = Require(new TrendAnalyzer().AnalyzeGlobal(original, context), "Standalone global trend");
RollingTrendResult standaloneTrailingTrend = Require(
    new TrendAnalyzer().AnalyzeTrailing(original, new TrailingTrendOptions(10), context),
    "Standalone trailing trend");
SpectrumResult standaloneSpectrum = Require(
    new SpectralEstimator().Estimate(original, WindowFunction.Create(original.Count, WindowType.Rectangular), context),
    "Standalone spectrum estimation");
SpectrumDescription standaloneSpectrumDescription = Require(
    new SpectrumDescriber().Describe(
        standaloneSpectrum,
        original.ValueUnit,
        new SpectrumDescriptionOptions(SpectrumMetricSelection.DominantFrequency),
        context),
    "Standalone spectral description");
ResidualDescriptionOptions residualOptions = new(new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.All), includeEnergy: true);
SampledSeries directResiduals = new(
    [0.25, -0.5, 0.75, -1, 0.5, 0],
    TimeAxis.CreateUniform(6, sampleInterval, sampleIntervalUnit),
    valueUnit);
ResidualDescription directResidualDescription = Require(
    new ResidualDescriber().Describe(directResiduals, residualOptions, context),
    "Standalone direct-residual description");
HarmonicFitResult standaloneFit = Require(
    new HarmonicRegressor().Fit(
        original,
        new HarmonicFitOptions([lowFrequency, highFrequency, perturbationFrequency], includeLinearTrend: true),
        context),
    "Standalone harmonic regression");
ResidualDescription fitResidualDescription = Require(
    new ResidualDescriber().Describe(standaloneFit, residualOptions, context),
    "Standalone harmonic-fit residual description");
double standaloneEvaluation = Require(
    new HarmonicModelEvaluator().Evaluate(standaloneFit.ToModelSnapshot(), standaloneFit.Diagnostics.CenterSampleIndex, context),
    "Standalone harmonic model evaluation");
Console.WriteLine($"Standalone statistics mean state={standaloneStatistics.Mean.State}; extrema count={standaloneExtrema.TurningPoints.Length}; global slope={standaloneGlobalTrend.RegressionSlopePerInterval:R}; trailing outputs={standaloneTrailingTrend.OutputCount}");
Console.WriteLine($"Standalone spectrum bins={standaloneSpectrum.Bins.Length}, dominant-frequency state={standaloneSpectrumDescription.DominantFrequency.State}; direct-residual energy state={directResidualDescription.Energy.State}; fit-residual RMS state={fitResidualDescription.Statistics.RootMeanSquare.State}; independent model evaluation={standaloneEvaluation:R}");
Console.WriteLine("Combinations above are optional examples. Coordinates, outputs, and declared units remain explicit; smoothing's upstream offset and phase delay are distinct.");
return 0;

static (double Real, double Imaginary) CalculateResponse(double frequency, int windowSize)
{
    if (windowSize == 1)
    {
        return (1, 0);
    }

    double factor = Math.Sin(Math.PI * windowSize * frequency)
        / (windowSize * Math.Sin(Math.PI * frequency));
    double phase = -Math.PI * frequency * (windowSize - 1);
    return (factor * Math.Cos(phase), factor * Math.Sin(phase));
}

static double Hypot(double first, double second)
{
    double scale = Math.Max(Math.Abs(first), Math.Abs(second));
    return scale == 0 ? 0 : scale * Math.Sqrt(Math.Pow(first / scale, 2) + Math.Pow(second / scale, 2));
}

static double WrapPhase(double phase) => Math.Atan2(Math.Sin(phase), Math.Cos(phase));

static double CalculateRms(IReadOnlyList<double> values)
{
    double sumSquares = 0;
    foreach (double value in values)
    {
        sumSquares += value * value;
    }

    return Math.Sqrt(sumSquares / values.Count);
}

static T Require<T>(NumericResult<T> result, string operation)
{
    if (!result.IsSuccess)
    {
        throw new InvalidOperationException($"{operation} failed: {result.ErrorCode}: {result.ErrorMessage}");
    }

    return result.Value;
}
