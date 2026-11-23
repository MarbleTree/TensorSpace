using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Pipeline;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Integration;

public sealed class SignalProcessingPipelineTests
{
    private readonly SignalProcessingPipeline _pipeline = new();

    [Fact]
    public void Analyze_RecoversIndependentTwoToneFixtureAndPublishesConsistentDiagnostics()
    {
        const int sampleCount = 256;
        const double sampleInterval = 0.25;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = (2 * Math.Cos(2 * Math.PI * 5 * n / sampleCount))
                + (0.75 * Math.Cos(2 * Math.PI * 40 * n / sampleCount));
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(samples, sampleInterval, "seconds", "volts");
        double[] original = input.Values.ToArray();
        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.RemoveMean,
            windowType: WindowType.Rectangular,
            peakDetectionOptions: new PeakDetectionOptions(maximumCandidateCount: 2));

        NumericResult<SignalProcessingPipelineResult> result = _pipeline.Analyze(input, options, new NumericContext());

        Assert.True(result.IsSuccess);
        SignalProcessingPipelineResult analysis = result.Value;
        Assert.Collection(analysis.Diagnostics.SelectedPeaks,
            peak =>
            {
                Assert.Equal(5, peak.BinIndex);
                Assert.Equal(2, peak.OneSidedAmplitude, precision: 11);
                Assert.Equal(5d / (sampleCount * sampleInterval), peak.Frequency, precision: 14);
            },
            peak =>
            {
                Assert.Equal(40, peak.BinIndex);
                Assert.Equal(0.75, peak.OneSidedAmplitude, precision: 11);
            });
        Assert.Equal(sampleCount, analysis.Diagnostics.SampleCount);
        Assert.Equal("tensorspace.signal-processing.pipeline", analysis.Diagnostics.AlgorithmDescriptor.Id);
        Assert.Equal(new Version(1, 0, 0), analysis.Diagnostics.AlgorithmDescriptor.Version);
        Assert.Equal("1", analysis.Diagnostics.AlgorithmDescriptor.OptionsSchemaVersion);
        Assert.Equal("1", analysis.Diagnostics.AlgorithmDescriptor.OutputSchemaVersion);
        Assert.Same(options, analysis.Diagnostics.Options);
        Assert.Equal(sampleInterval, analysis.Diagnostics.SampleInterval);
        Assert.Equal("seconds", analysis.Diagnostics.SampleIntervalUnit);
        Assert.Equal("cycles per seconds", analysis.Diagnostics.FrequencyUnit);
        Assert.Equal(SignalPreprocessingMethod.RemoveMean, analysis.Diagnostics.PreprocessingMethod);
        Assert.NotNull(analysis.Diagnostics.RemovedMean);
        Assert.Null(analysis.Diagnostics.TrendSlope);
        Assert.Equal(WindowType.Rectangular, analysis.Diagnostics.WindowType);
        Assert.Equal(WindowConvention.Symmetric, analysis.Diagnostics.WindowConvention);
        Assert.Equal(1, analysis.Diagnostics.WindowCoherentGain);
        Assert.Equal(sampleCount, analysis.Diagnostics.WindowEnergy);
        Assert.Equal(DftScalingConvention.UnnormalizedForward, analysis.Diagnostics.FftScalingConvention);
        Assert.Equal(1d / (sampleCount * sampleInterval), analysis.Diagnostics.FrequencyResolution);
        Assert.Empty(analysis.Diagnostics.Warnings);
        Assert.Empty(result.Warnings);
        Assert.Equal(original, input.Values);
    }

    [Fact]
    public void Analyze_ReportsZeroAndConstantSignalsExplicitly()
    {
        SampledSeries zero = SeriesFactory.CreateUniformSeries(new double[32]);
        NumericResult<SignalProcessingPipelineResult> zeroResult = _pipeline.Analyze(
            zero,
            SignalProcessingPipelineOptions.Default,
            new NumericContext());

        double[] constantValues = Enumerable.Repeat(3.25, 32).ToArray();
        SampledSeries constant = SeriesFactory.CreateUniformSeries(constantValues, sampleInterval: 2, sampleIntervalUnit: "seconds");
        SignalProcessingPipelineOptions constantOptions = new(
            preprocessingMethod: SignalPreprocessingMethod.None,
            peakDetectionOptions: new PeakDetectionOptions(includeDc: true, maximumCandidateCount: 1));
        NumericResult<SignalProcessingPipelineResult> constantResult = _pipeline.Analyze(
            constant,
            constantOptions,
            new NumericContext());

        Assert.True(zeroResult.IsSuccess);
        Assert.Empty(zeroResult.Value.Diagnostics.SelectedPeaks);
        Assert.Equal(PeakDetectionErrorCodes.ZeroSpectrumWarning, Assert.Single(zeroResult.Warnings).Code);
        Assert.Equal(zeroResult.Warnings, zeroResult.Value.Diagnostics.Warnings);
        Assert.True(constantResult.IsSuccess);
        SpectralPeak dcPeak = Assert.Single(constantResult.Value.Diagnostics.SelectedPeaks);
        Assert.Equal(0, dcPeak.BinIndex);
        Assert.Equal(3.25, dcPeak.OneSidedAmplitude, precision: 12);
        Assert.Equal(SignalPreprocessingMethod.None, constantResult.Value.Diagnostics.PreprocessingMethod);
        Assert.Null(constantResult.Value.Diagnostics.PreprocessingResidualRootMeanSquare);
    }

    [Fact]
    public void Analyze_HandlesOneSampleAndRejectsEmptySeriesAtCoreBoundary()
    {
        SampledSeries single = SeriesFactory.CreateUniformSeries([1.25], sampleInterval: 2, sampleIntervalUnit: "seconds");
        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.None,
            peakDetectionOptions: new PeakDetectionOptions(includeDc: true));

        SignalProcessingPipelineResult result = _pipeline.Analyze(single, options, new NumericContext()).Value;

        Assert.Equal(0.5, result.Diagnostics.FrequencyResolution);
        Assert.Equal(1.25, Assert.Single(result.Diagnostics.SelectedPeaks).OneSidedAmplitude, precision: 14);
        Assert.Throws<ArgumentException>(() => new SampledSeries(
            Array.Empty<double>(),
            TimeAxis.CreateUniform(1, 1, "sample"),
            "unit"));
    }

    [Fact]
    public void Analyze_RecoversToneInDeterministicallyNoisySignal()
    {
        const int sampleCount = 128;
        double[] samples = new double[sampleCount];
        uint state = 0x12345678;
        for (int n = 0; n < sampleCount; n++)
        {
            state = unchecked((state * 1664525) + 1013904223);
            double noise = (((state >> 8) / 16777216d) - 0.5) * 0.08;
            samples[n] = (1.75 * Math.Cos(2 * Math.PI * 11 * n / sampleCount)) + noise;
        }

        SignalProcessingPipelineOptions options = new(
            peakDetectionOptions: new PeakDetectionOptions(maximumCandidateCount: 1));

        SignalProcessingPipelineResult result = _pipeline.Analyze(
            SeriesFactory.CreateUniformSeries(samples),
            options,
            new NumericContext(seed: 123)).Value;

        SpectralPeak peak = Assert.Single(result.Diagnostics.SelectedPeaks);
        Assert.Equal(11, peak.BinIndex);
        Assert.InRange(peak.OneSidedAmplitude, 1.7, 1.8);
    }

    [Fact]
    public void Analyze_ReportsDetrendingParametersAndResidualSpectrum()
    {
        const int sampleCount = 128;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = 4 + (0.02 * n);
        }

        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.DetrendLinear,
            peakDetectionOptions: new PeakDetectionOptions(maximumCandidateCount: 1));

        SignalProcessingPipelineResult result = _pipeline.Analyze(
            SeriesFactory.CreateUniformSeries(samples),
            options,
            new NumericContext()).Value;

        Assert.Equal(4, result.Diagnostics.TrendIntercept!.Value, precision: 11);
        Assert.Equal(0.02, result.Diagnostics.TrendSlope!.Value, precision: 11);
        Assert.True(result.Diagnostics.PreprocessingResidualRootMeanSquare.HasValue);
        Assert.InRange(result.Diagnostics.PreprocessingResidualRootMeanSquare!.Value, 0, 1e-12);
    }

    [Fact]
    public void Analyze_AppliesWindowExactlyOnceBeforeSpectralNormalization()
    {
        const int sampleCount = 128;
        const int binIndex = 9;
        const double amplitude = 2.25;
        double[] samples = new double[sampleCount];
        for (int n = 0; n < sampleCount; n++)
        {
            samples[n] = amplitude * Math.Cos(2 * Math.PI * binIndex * n / sampleCount);
        }

        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.None,
            windowType: WindowType.Hann,
            windowConvention: WindowConvention.Periodic,
            peakDetectionOptions: new PeakDetectionOptions(maximumCandidateCount: 1));

        SignalProcessingPipelineResult result = _pipeline.Analyze(
            SeriesFactory.CreateUniformSeries(samples),
            options,
            new NumericContext()).Value;

        SpectralPeak peak = Assert.Single(result.Diagnostics.SelectedPeaks);
        Assert.Equal(binIndex, peak.BinIndex);
        Assert.Equal(amplitude, peak.OneSidedAmplitude, precision: 12);
    }

    [Theory]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, true)]
    [InlineData(double.NegativeInfinity, true)]
    public void Analyze_RejectsMissingAndInfiniteObservations(double invalidValue, bool isInfinity)
    {
        double[] samples = Enumerable.Repeat(1d, 16).ToArray();
        samples[7] = invalidValue;
        SampledSeries input = new(
            samples,
            TimeAxis.CreateUniform(samples.Length, 1, "sample"),
            "unit",
            MissingValuePolicy.AllowMissing,
            InfiniteValuePolicy.AllowInfinity);

        NumericResult<SignalProcessingPipelineResult> result = _pipeline.Analyze(
            input,
            SignalProcessingPipelineOptions.Default,
            new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.NonFiniteInput, result.ErrorCode);
        Assert.Contains("Mean removal", result.ErrorMessage);
        Assert.Equal(isInfinity, double.IsInfinity(invalidValue));
    }

    [Fact]
    public void Analyze_RejectsTimestampedAxisWithoutInferringUniformSampling()
    {
        SampledSeries input = SeriesFactory.CreateTimestampedSeries([1, 2, 3, 4]);
        SignalProcessingPipelineOptions options = new(SignalPreprocessingMethod.None);

        NumericResult<SignalProcessingPipelineResult> result = _pipeline.Analyze(input, options, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.InvalidAxisKind, result.ErrorCode);
        Assert.Contains("Spectral estimation", result.ErrorMessage);
    }

    [Fact]
    public void Analyze_PreservesStageFailureCodeAndWarnings()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);
        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.None,
            windowType: WindowType.Hann,
            windowConvention: WindowConvention.Symmetric);

        NumericResult<SignalProcessingPipelineResult> result = _pipeline.Analyze(input, options, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(SpectrumErrorCodes.ZeroCoherentGain, result.ErrorCode);
        Assert.Contains("Spectral estimation", result.ErrorMessage);
        Assert.Equal(SpectrumErrorCodes.ZeroWindowEnergy, Assert.Single(result.Warnings).Code);
    }

    [Fact]
    public void Analyze_IsDeterministicAndDoesNotMutateInput()
    {
        double[] samples = Enumerable.Range(0, 64)
            .Select(static n => 1.5 * Math.Cos(2 * Math.PI * 9 * n / 64) + (n / 100d))
            .ToArray();
        SampledSeries input = SeriesFactory.CreateUniformSeries(samples);
        double[] original = input.Values.ToArray();
        SignalProcessingPipelineOptions options = new(
            preprocessingMethod: SignalPreprocessingMethod.DetrendLinear,
            windowType: WindowType.Hann,
            windowConvention: WindowConvention.Periodic,
            peakDetectionOptions: new PeakDetectionOptions(maximumCandidateCount: 3));

        SignalProcessingPipelineResult first = _pipeline.Analyze(input, options, new NumericContext(seed: 99)).Value;
        SignalProcessingPipelineResult second = _pipeline.Analyze(input, options, new NumericContext(seed: 99)).Value;

        Assert.True(first.Diagnostics.SelectedPeaks.SequenceEqual(second.Diagnostics.SelectedPeaks));
        Assert.True(first.Spectrum.Bins.SequenceEqual(second.Spectrum.Bins));
        Assert.True(first.PreprocessedSeries.Values.SequenceEqual(second.PreprocessedSeries.Values));
        Assert.True(first.WindowApplication.WindowedSeries.Values.SequenceEqual(second.WindowApplication.WindowedSeries.Values));
        Assert.Equal(original, input.Values);
    }

    [Fact]
    public void Analyze_EnforcesAggregateIterationAndMemoryBudgets()
    {
        SampledSeries small = SeriesFactory.CreateUniformSeries(new double[32]);
        NumericContext exactIterations = new(budget: new NumericBudget(633, 32, null));
        NumericContext insufficientIterations = new(budget: new NumericBudget(632, 32, null));

        Assert.True(_pipeline.Analyze(small, SignalProcessingPipelineOptions.Default, exactIterations).IsSuccess);
        NumericResult<SignalProcessingPipelineResult> iterationFailure = _pipeline.Analyze(
            small,
            SignalProcessingPipelineOptions.Default,
            insufficientIterations);
        Assert.False(iterationFailure.IsSuccess);
        Assert.Equal(SignalProcessingErrorCodes.ResourceBudgetExceeded, iterationFailure.ErrorCode);

        SampledSeries larger = SeriesFactory.CreateUniformSeries(new double[7000]);
        NumericContext insufficientMemory = new(budget: new NumericBudget(1_000_000, 1, null));
        NumericResult<SignalProcessingPipelineResult> memoryFailure = _pipeline.Analyze(
            larger,
            SignalProcessingPipelineOptions.Default,
            insufficientMemory);
        Assert.False(memoryFailure.IsSuccess);
        Assert.Equal(SignalProcessingErrorCodes.ResourceBudgetExceeded, memoryFailure.ErrorCode);
    }

    [Fact]
    public void Analyze_RespectsCancellationAndEndToEndTimeBudget()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries(new double[64]);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<SignalProcessingPipelineResult> canceled = _pipeline.Analyze(
            input,
            SignalProcessingPipelineOptions.Default,
            new NumericContext(cancellationToken: cancellation.Token));
        NumericResult<SignalProcessingPipelineResult> timedOut = _pipeline.Analyze(
            input,
            SignalProcessingPipelineOptions.Default,
            new NumericContext(budget: new NumericBudget(10_000, 32, TimeSpan.FromTicks(1))));

        Assert.Equal(SignalProcessingErrorCodes.CancellationRequested, canceled.ErrorCode);
        Assert.Equal(SignalProcessingErrorCodes.TimeBudgetExceeded, timedOut.ErrorCode);
    }

    [Fact]
    public void SignalProcessingPipelineOptions_RejectInvalidPublicEnums()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignalProcessingPipelineOptions(
            preprocessingMethod: (SignalPreprocessingMethod)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignalProcessingPipelineOptions(windowType: (WindowType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignalProcessingPipelineOptions(windowConvention: (WindowConvention)99));
    }
}
