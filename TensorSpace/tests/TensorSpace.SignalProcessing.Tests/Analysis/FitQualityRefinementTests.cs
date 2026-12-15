using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.FitQuality;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Analysis;

// T2.6.2-R1 refinement contracts F84-F88. Resource estimates are asserted against
// independently recomputed literals; numerical expectations come from the
// independent BigInteger exact-rational references below, never from production
// helpers and never from a tuned tolerance.
public class FitQualityRefinementTests
{
    private static readonly FitQualityOptions _predicateAll =
        new(FitQualitySelection.All, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _identityAll =
        new(FitQualitySelection.All, SourceVerificationMode.ReferenceIdentity);
    private static readonly FitQualityOptions _identityNone =
        new(FitQualitySelection.None, SourceVerificationMode.ReferenceIdentity);
    private static readonly FitQualityOptions _predicateSstOnly =
        new(FitQualitySelection.TotalSumOfSquares, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _predicateNone =
        new(FitQualitySelection.None, SourceVerificationMode.ConsistencyPredicate);

    // F85/F89: the fixture series uses a 6-character axis unit and a 4-character value
    // unit, so the inventoried metadata work is
    //   U = 6 + (6+6) + (6+6) + (6+6) + (4+4) + (4+4) = 58
    // (the first term is the diagnostic interval-unit whitespace validation) and
    // W_gof = N*(3+2V) + K + U + 9 = 3*5 + 2 + 58 + 9 = 84.
    private const int _fixtureWorkUnits = 84;

    // M_gof = 4 032 exact scratch + 4 096 fixed allowance + 50 label allowance.
    private const long _fixtureMemoryBytes = 8_178;

    private static NumericContext Context(int maxIterations, int maxMemoryMegabytes = 16)
    {
        return new(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static HarmonicFitResult Fit(SampledSeries source, bool retainSource = true)
    {
        HarmonicFitOptions options = new(
            [],
            false,
            IllConditioningPolicy.Reject,
            HarmonicSingularValueRetention.None,
            retainSource);
        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(
            source,
            options,
            Context(100_000));
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        return result.Value;
    }

    private static SampledSeries Source()
    {
        return SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
    }

    private static string UnitOfLength(int length, char fill)
    {
        char[] buffer = new char[length];
        for (int index = 0; index < length; index++)
        {
            buffer[index] = fill;
        }

        return new string(buffer);
    }

    // ---------------------------------------------------------------------
    // F84 - atomic final publication
    // ---------------------------------------------------------------------

    [Fact]
    public void CancellationAtFinalPublicationDiscardsTheCompletedResult()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        using CancellationTokenSource cancellation = new();
        List<string> checkpoints = [];
        FitQualityAnalyzer analyzer = new(
            phase =>
            {
                checkpoints.Add(phase);
                if (phase == "final publication")
                {
                    cancellation.Cancel();
                }
            },
            _ => TimeSpan.Zero);

        NumericResult<FitQualityResult> result = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.Equal("final publication", checkpoints[checkpoints.Count - 1]);
        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
        Assert.False(result.TryGetValue(out FitQualityResult? published));
        Assert.True(published is null);
    }

    [Fact]
    public void ExactDeadlineEqualityAtFinalPublicationSuppressesTheCompletedResult()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        TimeSpan budget = TimeSpan.FromTicks(1_000);
        FitQualityAnalyzer analyzer = new(
            _ => { },
            phase => phase == "final publication" ? budget : TimeSpan.Zero);

        NumericResult<FitQualityResult> expired = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            new NumericContext(budget: new NumericBudget(maxIterations: 100_000, maxMemoryMegabytes: 16, maxWallClockTime: budget)));

        Assert.False(expired.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, expired.ErrorCode);
        Assert.False(expired.TryGetValue(out FitQualityResult? published));
        Assert.True(published is null);
    }

    [Fact]
    public void DeadlineOneTickBelowEqualityAtFinalPublicationStillPublishes()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        TimeSpan budget = TimeSpan.FromTicks(1_000);
        FitQualityAnalyzer analyzer = new(
            _ => { },
            phase => phase == "final publication" ? budget - TimeSpan.FromTicks(1) : TimeSpan.Zero);

        NumericResult<FitQualityResult> published = analyzer.Analyze(
            source,
            fit,
            _predicateAll,
            new NumericContext(budget: new NumericBudget(maxIterations: 100_000, maxMemoryMegabytes: 16, maxWallClockTime: budget)));

        Assert.True(published.IsSuccess, published.IsSuccess ? string.Empty : published.ErrorCode + ": " + published.ErrorMessage);
        Assert.True(published.TryGetValue(out FitQualityResult? quality));
        Assert.Equal(SourceVerificationVerdict.ConsistentNotVerified, quality!.SourceVerification);
    }

    [Fact]
    public void DescriptiveStatisticsDeadlineAtFinalPublicationPublishesNoMetric()
    {
        SampledSeries source = Source();
        TimeSpan budget = TimeSpan.FromTicks(1_000);
        DescriptiveStatisticsAnalyzer analyzer = new(
            _ => { },
            phase => phase == "final publication" ? budget : TimeSpan.Zero);

        NumericResult<DescriptiveStatisticsResult> result = analyzer.Analyze(
            source,
            DescriptiveStatisticsOptions.All,
            new NumericContext(budget: new NumericBudget(maxIterations: 100_000, maxMemoryMegabytes: 16, maxWallClockTime: budget)));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.False(result.TryGetValue(out DescriptiveStatisticsResult? published));
        Assert.True(published is null);
    }

    [Fact]
    public void DescriptiveStatisticsCancellationAtFinalPublicationPublishesNoMetric()
    {
        SampledSeries source = Source();
        using CancellationTokenSource cancellation = new();
        DescriptiveStatisticsAnalyzer analyzer = new(
            phase =>
            {
                if (phase == "final publication")
                {
                    cancellation.Cancel();
                }
            },
            _ => TimeSpan.Zero);

        NumericResult<DescriptiveStatisticsResult> result = analyzer.Analyze(
            source,
            DescriptiveStatisticsOptions.All,
            new NumericContext(cancellationToken: cancellation.Token));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
        Assert.False(result.TryGetValue(out DescriptiveStatisticsResult? published));
        Assert.True(published is null);
    }

    [Fact]
    public void ResidualDescriptionDeadlineAtFinalPublicationPublishesNoCarrier()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        TimeSpan budget = TimeSpan.FromTicks(1_000);
        ResidualDescriber describer = new(
            _ => { },
            phase => phase == "final publication" ? budget : TimeSpan.Zero);
        ResidualDescriptionOptions options = new(
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.MeanAbsoluteValue | DescriptiveStatisticSelection.Mean),
            includeEnergy: true);

        NumericResult<ResidualDescription> result = describer.Describe(
            fit,
            options,
            new NumericContext(budget: new NumericBudget(maxIterations: 100_000, maxMemoryMegabytes: 16, maxWallClockTime: budget)));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, result.ErrorCode);
        Assert.False(result.TryGetValue(out ResidualDescription? published));
        Assert.True(published is null);
    }

    // ---------------------------------------------------------------------
    // F85 - metadata validation and resource accounting
    // ---------------------------------------------------------------------

    [Fact]
    public void MetadataCharacterCountIsInventoriedAndBudgetEqualityIsExact()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);

        NumericResult<FitQualityResult> accepted = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(_fixtureWorkUnits));

        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorCode + ": " + accepted.ErrorMessage);
        Assert.Equal((long)_fixtureWorkUnits, accepted.Value.EstimatedWorkUnits);
        Assert.Equal(_fixtureMemoryBytes, accepted.Value.EstimatedAdditionalMemoryBytes);

        NumericResult<FitQualityResult> rejected = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context(_fixtureWorkUnits - 1));

        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.True(rejected.ErrorMessage.Contains("estimate v1", StringComparison.Ordinal));
    }

    [Fact]
    public void LongMetadataUnitsAreAdmittedUsingTheInventoriedCharacterCount()
    {
        string longIntervalUnit = UnitOfLength(4_000, 'i');
        string longValueUnit = UnitOfLength(3_000, 'v');
        SampledSeries source = SeriesFactory.CreateUniformSeries(
            [1d, 1d, 2d],
            1d,
            longIntervalUnit,
            longValueUnit);
        HarmonicFitResult fit = Fit(source);

        // F89: U = 4000 + (4000+4000) + (4000+4000) + (4000+4000) + (3000+3000) + (3000+3000) = 40_000
        long expectedWork = (3L * 5L) + 2L + 40_000L + 9L;
        long expectedMemory = 4_032L + 4_096L + (32L + (2L * ((2L * 3_000L) + 1L)));

        NumericResult<FitQualityResult> accepted = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context((int)expectedWork));

        Assert.True(accepted.IsSuccess, accepted.IsSuccess ? string.Empty : accepted.ErrorCode + ": " + accepted.ErrorMessage);
        Assert.Equal(expectedWork, accepted.Value.EstimatedWorkUnits);
        Assert.Equal(expectedMemory, accepted.Value.EstimatedAdditionalMemoryBytes);
    }

    // F89: the same long-metadata inventory is rejected one work unit below the
    // inventoried estimate, so the corrected charge is the one actually used for
    // admission. The estimate is exercised at a large but modest length; enormous
    // strings are not allocated merely to probe the saturating long arithmetic.
    [Fact]
    public void LongMetadataUnitsAreRejectedOneWorkUnitBelowTheInventoriedEstimate()
    {
        string longIntervalUnit = UnitOfLength(4_000, 'i');
        string longValueUnit = UnitOfLength(3_000, 'v');
        SampledSeries source = SeriesFactory.CreateUniformSeries(
            [1d, 1d, 2d],
            1d,
            longIntervalUnit,
            longValueUnit);
        HarmonicFitResult fit = Fit(source);

        long inventoriedWork = (3L * 5L) + 2L + 40_000L + 9L;
        NumericResult<FitQualityResult> rejected = new FitQualityAnalyzer().Analyze(
            source,
            fit,
            _predicateAll,
            Context((int)inventoriedWork - 1));

        Assert.False(rejected.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.True(rejected.ErrorMessage.Contains("estimate v1", StringComparison.Ordinal));
    }

    [Fact]
    public void MismatchedSourceMetadataFailsHardForEverySelection()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        SampledSeries mismatched = SeriesFactory.CreateUniformSeries([1d, 1d, 2d], 2d, "sample", "unit");

        foreach (FitQualityOptions options in new[] { _predicateAll, _predicateSstOnly, _predicateNone, _identityAll, _identityNone })
        {
            NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
                mismatched,
                fit,
                options,
                Context(100_000));

            Assert.False(result.IsSuccess);
            Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
        }
    }

    // ---------------------------------------------------------------------
    // F86 - MeanAbsoluteValue resource inventory
    // ---------------------------------------------------------------------

    [Fact]
    public void MeanAbsoluteValueAloneChargesTheAccumulatorAndConversionWorkspace()
    {
        SampledSeries source = Source();

        NumericResult<DescriptiveStatisticsResult> baseline = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.None),
            Context(100_000));
        NumericResult<DescriptiveStatisticsResult> withFlag = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.MeanAbsoluteValue),
            Context(100_000));

        Assert.True(baseline.IsSuccess && withFlag.IsSuccess);
        Assert.Equal(6L, withFlag.Value.EstimatedWorkUnits - baseline.Value.EstimatedWorkUnits);
        Assert.Equal(808L, withFlag.Value.EstimatedAdditionalMemoryBytes - baseline.Value.EstimatedAdditionalMemoryBytes);
        Assert.Equal(AnalysisMetricState.Available, withFlag.Value.MeanAbsoluteValue.State);
        Assert.Equal(AnalysisMetricState.NotRequested, baseline.Value.MeanAbsoluteValue.State);
    }

    [Fact]
    public void MeanAbsoluteValueAlongsideAnotherAggregateAddsOneAccumulationPass()
    {
        SampledSeries source = Source();

        NumericResult<DescriptiveStatisticsResult> meanOnly = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean),
            Context(100_000));
        NumericResult<DescriptiveStatisticsResult> meanAndMae = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.MeanAbsoluteValue),
            Context(100_000));

        Assert.True(meanOnly.IsSuccess && meanAndMae.IsSuccess);
        Assert.Equal(3L, meanAndMae.Value.EstimatedWorkUnits - meanOnly.Value.EstimatedWorkUnits);
        Assert.Equal(536L, meanAndMae.Value.EstimatedAdditionalMemoryBytes - meanOnly.Value.EstimatedAdditionalMemoryBytes);
    }

    [Fact]
    public void ResidualDescriptionCombinesMeanAbsoluteValueEnergyAndAuthoritativeRms()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);

        ResidualDescriptionOptions withoutFlag = new(
            new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.RootMeanSquare),
            includeEnergy: true);
        ResidualDescriptionOptions withFlag = new(
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.RootMeanSquare | DescriptiveStatisticSelection.MeanAbsoluteValue),
            includeEnergy: true);

        NumericResult<ResidualDescription> baseline = new ResidualDescriber().Describe(fit, withoutFlag, Context(100_000));
        NumericResult<ResidualDescription> combined = new ResidualDescriber().Describe(fit, withFlag, Context(100_000));

        Assert.True(baseline.IsSuccess && combined.IsSuccess);
        Assert.Equal(6L, combined.Value.Diagnostics.EstimatedWorkUnits - baseline.Value.Diagnostics.EstimatedWorkUnits);
        Assert.Equal(808L, combined.Value.Diagnostics.EstimatedAdditionalMemoryBytes - baseline.Value.Diagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(AnalysisMetricState.Available, combined.Value.Statistics.MeanAbsoluteValue.State);
        Assert.Equal(AnalysisMetricState.NotRequested, baseline.Value.Statistics.MeanAbsoluteValue.State);
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(fit.ResidualRootMeanSquare),
            BitConverter.DoubleToInt64Bits(combined.Value.Statistics.RootMeanSquare.Value));
    }

    // ---------------------------------------------------------------------
    // F87 - scientific fixture completeness
    // ---------------------------------------------------------------------

    // F87 (Q9): the shared exact-arithmetic path is exercised through the public
    // TrendAnalyzer entry point, which calls the same TrendR2Calculator used by
    // FitQualityAnalyzer. The observations are nonconstant, so C > 0, and the
    // published residual RMS bounds B = sum(r_i^2) far below the point where
    // N*B/C could change the correctly rounded value of 1 - N*B/C: with
    // RMS <= 2^-40 and N = 4, N*B/C <= 4*(4*2^-80)/20 < 2^-76, so the exact
    // rational rounds to exactly 1. This is a predeclared bound, not a tolerance
    // fitted to the implementation output.
    [Fact]
    public void SharedArithmeticPathPublishesExactUnitR_squaredForNonconstantObservations()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 3d, 5d, 7d], 0.5d, "s", "m");

        NumericResult<LinearTrendResult> result = new TrendAnalyzer().AnalyzeGlobal(source, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        BigInteger central = CentralNumerator(source);
        Assert.True(central.Sign > 0, "nonconstant observations must give a strictly positive central numerator C");
        double residualRootMeanSquare = result.Value.ResidualRootMeanSquare;
        Assert.True(double.IsFinite(residualRootMeanSquare) && residualRootMeanSquare >= 0d);
        Assert.True(residualRootMeanSquare <= 5.960464477539063e-13d, "the published residual RMS must bound N*B/C below 2^-76");
        Assert.Equal(AnalysisMetricState.Available, result.Value.CoefficientOfDetermination.State);
        Assert.Equal(0x3ff0_0000_0000_0000L, BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    // F90: the production exact-arithmetic path itself, not an independent
    // re-implementation. Observations [1,3,5,7] paired with a bitwise-zero residual
    // vector are fed to the actual internal TrendR2Calculator.TryEvaluate, using the
    // same accumulators and non-overlapping workspaces FitQualityAnalyzer builds. No
    // public harmonic fit is manufactured to reach this state, and the expected bits
    // come from the independent BigInteger rational reference, never from production
    // helpers.
    [Fact]
    public void ProductionExactArithmeticGivesUnitR_squaredForNonconstantObservationsWithZeroResiduals()
    {
        double[] observations = [1d, 3d, 5d, 7d];
        double[] residuals = [0d, 0d, 0d, 0d];

        BigInteger sum = BigInteger.Zero;
        BigInteger squares = BigInteger.Zero;
        BigInteger residualSquareSum = BigInteger.Zero;
        for (int index = 0; index < observations.Length; index++)
        {
            BigInteger sourceUnits = ToUnits(observations[index]);
            BigInteger residualUnits = ToUnits(residuals[index]);
            sum += sourceUnits;
            squares += sourceUnits * sourceUnits;
            residualSquareSum += residualUnits * residualUnits;
        }

        BigInteger count = (BigInteger)observations.Length;
        BigInteger central = (count * squares) - (sum * sum);
        BigInteger referenceNumerator = central - (count * residualSquareSum);

        // N = 4 and the arithmetic mean is exactly 4. The unscaled central numerator
        // N*sum(y^2) - sum(y)^2 = 4*84 - 16^2 = 80, so the exact integer-unit central
        // moment is C = 80 * 2^2148. SST is C/N * 2^-2148 = 20, which is a different
        // quantity from the unscaled central numerator 80.
        Assert.True(count == 4, "N must be four");
        Assert.True(sum / count == ((BigInteger)4 << 1_074), "the arithmetic mean must be exactly 4");
        Assert.True(central == ((BigInteger)80 << 2_148), "the unscaled central numerator must be 80, so C = 80 * 2^2148 integer units");
        Assert.True(central.Sign > 0, "C must be strictly positive for nonconstant observations");
        Assert.True(residualSquareSum.IsZero, "B must be exactly zero");
        Assert.True(central / count == ((BigInteger)20 << 2_148), "SST must be 20, distinct from the unscaled central numerator 80");
        Assert.True(referenceNumerator == central, "the exact R-squared numerator must equal C when B = 0");
        Assert.True(referenceNumerator.Sign > 0, "the exact R-squared numerator must be positive");
        long referenceBits = RoundReal(referenceNumerator, central, 0);
        Assert.Equal(0x3ff0_0000_0000_0000L, referenceBits);

        ExactBinary64Accumulator sourceSum = new();
        ulong[] sourceSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] residualSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        for (int index = 0; index < observations.Length; index++)
        {
            Assert.True(sourceSum.TryAdd(observations[index]));
            Assert.True(FixedBinary64Math.TryAddSquare(sourceSquares, observations[index]));
            Assert.True(FixedBinary64Math.TryAddSquare(residualSquares, residuals[index]));
        }

        ulong[] centralProduct = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] centralMoment = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] scaledResidualSquares = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] numeratorMagnitude = new ulong[FixedBinary64Math.MomentLimbCount];
        ulong[] conversionWorkspace = new ulong[FixedBinary64Math.RationalConversionWorkspaceLimbCount];

        bool evaluated = TrendR2Calculator.TryEvaluate(
            observations.Length,
            sourceSum.Magnitude,
            sourceSum.Sign,
            sourceSquares,
            residualSquares,
            centralProduct,
            centralMoment,
            scaledResidualSquares,
            numeratorMagnitude,
            conversionWorkspace,
            out AnalysisMetric coefficientOfDetermination,
            out int exactNumeratorSign,
            out bool nonzeroUnderflow);

        Assert.True(evaluated, "the production exact R-squared evaluation must succeed");
        Assert.Equal(AnalysisMetricState.Available, coefficientOfDetermination.State);
        Assert.Equal(0x3ff0_0000_0000_0000L, BitConverter.DoubleToInt64Bits(coefficientOfDetermination.Value));
        Assert.Equal(referenceBits, BitConverter.DoubleToInt64Bits(coefficientOfDetermination.Value));
        Assert.Equal(1, exactNumeratorSign);
        Assert.False(nonzeroUnderflow);

        // The production accumulators agree with the independent reference.
        Assert.True(LimbsToBigInteger(centralMoment) == central, "the production central moment must equal the reference C");
        Assert.True(LimbsToBigInteger(numeratorMagnitude) == referenceNumerator, "the production exact numerator must equal C");
        Assert.True(LimbsToBigInteger(scaledResidualSquares).IsZero, "N*B must be exactly zero");
    }

    [Fact]
    public void NegativeR_squaredFixtureEstablishesANonzeroExactResidualMean()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);

        BigInteger residualSum = BigInteger.Zero;
        foreach (double residual in fit.ResidualSeries.Values)
        {
            residualSum += ToUnits(residual);
        }

        Assert.NotEqual(BigInteger.Zero, residualSum);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context(100_000));

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        BigInteger central = CentralNumerator(source);
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger count = (BigInteger)source.Count;
        BigInteger rSquaredNumerator = central - (count * residualSquares);
        Assert.True(rSquaredNumerator.Sign < 0, "the exact R-squared numerator must be negative for this fixture");
        Assert.Equal(
            RoundReal(rSquaredNumerator, central, 0),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    // ---------------------------------------------------------------------
    // F88 - empty metric selection contract
    // ---------------------------------------------------------------------

    [Fact]
    public void ReferenceIdentityMismatchFailsHardEvenWithEmptySelection()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);

        NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
            lookalike,
            fit,
            _identityNone,
            Context(100_000));

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
    }

    [Fact]
    public void PredicateMismatchFailsHardWhenSourceDependentMetricsAreSelected()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2.5d]);

        foreach (FitQualityOptions options in new[] { _predicateAll, _predicateSstOnly })
        {
            NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
                lookalike,
                fit,
                options,
                Context(100_000));

            Assert.False(result.IsSuccess);
            Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
        }
    }

    [Fact]
    public void PredicateMismatchWithEmptySelectionSucceedsWithRejectedVerdictAndNoMetric()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2.5d]);

        NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
            lookalike,
            fit,
            _predicateNone,
            Context(100_000));

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.Rejected, result.Value.SourceVerification);
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.CoefficientOfDetermination.State);
        Assert.DoesNotContain(
            result.Warnings,
            warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);
    }

    [Fact]
    public void RejectedVerdictNeverCoexistsWithAvailableSourceDependentMetrics()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2.5d]);

        foreach (FitQualityOptions options in new[] { _predicateNone, _predicateSstOnly, _predicateAll })
        {
            NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
                lookalike,
                fit,
                options,
                Context(100_000));

            if (result.IsSuccess)
            {
                Assert.Equal(SourceVerificationVerdict.Rejected, result.Value.SourceVerification);
                Assert.NotEqual(AnalysisMetricState.Available, result.Value.TotalSumOfSquares.State);
                Assert.NotEqual(AnalysisMetricState.Available, result.Value.CoefficientOfDetermination.State);
            }
            else
            {
                Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
            }
        }
    }

    [Fact]
    public void SuccessfulPredicateVerificationNeverEstablishesIdentity()
    {
        SampledSeries source = Source();
        HarmonicFitResult fit = Fit(source);

        foreach (FitQualityOptions options in new[] { _predicateAll, _predicateSstOnly, _predicateNone })
        {
            NumericResult<FitQualityResult> result = new FitQualityAnalyzer().Analyze(
                source,
                fit,
                options,
                Context(100_000));

            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
            Assert.NotEqual(SourceVerificationVerdict.VerifiedByReferenceIdentity, result.Value.SourceVerification);
            if (options.Selection != FitQualitySelection.None)
            {
                Assert.Equal(SourceVerificationVerdict.ConsistentNotVerified, result.Value.SourceVerification);
                Assert.Contains(
                    result.Warnings,
                    warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);
            }
        }
    }

    // ---------------------------------------------------------------------
    // Independent exact-rational references
    // ---------------------------------------------------------------------

    private static readonly FitQualityAnalyzer _analyzer = new();

    private static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        ulong exponent = (bits >> 52) & 0x7ff;
        ulong significand = bits & ((1UL << 52) - 1);
        BigInteger units = exponent == 0
            ? (BigInteger)significand
            : (BigInteger)(significand | (1UL << 52)) << ((int)exponent - 1);
        return (bits >> 63) == 0 ? units : -units;
    }

    private static BigInteger CentralNumerator(SampledSeries source)
    {
        BigInteger sum = BigInteger.Zero;
        BigInteger squares = BigInteger.Zero;
        foreach (double value in source.Values)
        {
            BigInteger units = ToUnits(value);
            sum += units;
            squares += units * units;
        }

        return ((BigInteger)source.Count * squares) - (sum * sum);
    }

    private static BigInteger ResidualSquareSum(SampledSeries residuals)
    {
        BigInteger squares = BigInteger.Zero;
        foreach (double residual in residuals.Values)
        {
            BigInteger units = ToUnits(residual);
            squares += units * units;
        }

        return squares;
    }

    // Little-endian 64-bit limb magnitude, matching the exact accumulator layout.
    private static BigInteger LimbsToBigInteger(ulong[] limbs)
    {
        BigInteger magnitude = BigInteger.Zero;
        for (int index = limbs.Length - 1; index >= 0; index--)
        {
            magnitude = (magnitude << 64) | limbs[index];
        }

        return magnitude;
    }

    // Correctly rounded binary64 bits of (numerator / denominator) * 2^-powerOfTwo.
    private static long RoundReal(BigInteger numerator, BigInteger denominator, int powerOfTwo)
    {
        if (denominator <= BigInteger.Zero || powerOfTwo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(powerOfTwo));
        }

        bool negative = numerator.Sign < 0;
        BigInteger magnitude = BigInteger.Abs(numerator);
        BigInteger target = magnitude << 1_074;
        BigInteger scale = denominator << powerOfTwo;
        const long maximumFiniteBits = 0x7fef_ffff_ffff_ffff;
        long low = 0;
        long high = maximumFiniteBits;
        while (low < high)
        {
            long distance = high - low;
            long candidate = low + (distance / 2) + (distance & 1);
            if (UnitsFromBits(candidate) * scale <= target)
            {
                low = candidate;
            }
            else
            {
                high = candidate - 1;
            }
        }

        BigInteger lowerUnits = UnitsFromBits(low);
        BigInteger upperUnits = low == maximumFiniteBits
            ? lowerUnits + (BigInteger.One << 2_098)
            : UnitsFromBits(low + 1);
        int comparison = (target << 1).CompareTo((lowerUnits + upperUnits) * scale);
        bool roundsUp = comparison > 0 || (comparison == 0 && (low & 1) != 0);
        if (roundsUp && low == maximumFiniteBits)
        {
            throw new ArithmeticException("the exact rational result rounds beyond finite binary64");
        }

        ulong rounded = roundsUp ? (ulong)low + 1UL : (ulong)low;
        if (negative && !magnitude.IsZero)
        {
            rounded |= 1UL << 63;
        }

        return unchecked((long)rounded);
    }

    private static BigInteger UnitsFromBits(long bits)
    {
        ulong pattern = (ulong)bits;
        ulong exponent = (pattern >> 52) & 0x7ff;
        ulong significand = pattern & ((1UL << 52) - 1);
        return exponent == 0
            ? (BigInteger)significand
            : (BigInteger)(significand | (1UL << 52)) << ((int)exponent - 1);
    }
}
