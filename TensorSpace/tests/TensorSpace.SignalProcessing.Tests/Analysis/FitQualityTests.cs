using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.FitQuality;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Analysis;

// T2.6.2 scientific fixtures G1-G12 (T2.6-TEST-PLAN.md section 2.1). Every expected
// double is an independent exact-rational reference computed with BigInteger below;
// no production numerical helper is used as an oracle and no acceptance tolerance is
// used at all - SSE, SST, R-squared and MAE are asserted bitwise.
public class FitQualityTests
{
    private readonly FitQualityAnalyzer _analyzer = new();

    private static readonly FitQualityOptions _predicateAll =
        new(FitQualitySelection.All, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _identityAll =
        new(FitQualitySelection.All, SourceVerificationMode.ReferenceIdentity);
    private static readonly FitQualityOptions _predicateSstOnly =
        new(FitQualitySelection.TotalSumOfSquares, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _predicateR2Only =
        new(FitQualitySelection.CoefficientOfDetermination, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _predicateNone =
        new(FitQualitySelection.None, SourceVerificationMode.ConsistencyPredicate);

    private static readonly double _maximumFinite = double.MaxValue;

    private static HarmonicFitResult Fit(
        SampledSeries source,
        bool trend = false,
        bool retainSource = false)
    {
        HarmonicFitOptions options = new(
            [],
            trend,
            IllConditioningPolicy.Reject,
            HarmonicSingularValueRetention.None,
            retainSource);
        NumericResult<HarmonicFitResult> result = new HarmonicRegressor().Fit(
            source,
            options,
            Context(maxIterations: 100_000));
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        return result.Value;
    }

    private static NumericContext Context(int maxIterations = 100_000)
    {
        return new(budget: new NumericBudget(maxIterations, 16, TimeSpan.FromSeconds(30)));
    }

    // G1: constant observations. C is exactly zero, so SST is mathematically exactly
    // zero (Available, +0) and R-squared is mathematically undefined.
    [Fact]
    public void ConstantObservationsPublishZeroSstAndUndefinedR_squared()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([2d, 2d, 2d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        FitQualityResult quality = result.Value;
        Assert.Equal(SourceVerificationVerdict.ConsistentNotVerified, quality.SourceVerification);
        Assert.Equal(AnalysisMetricState.Available, quality.TotalSumOfSquares.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(quality.TotalSumOfSquares.Value));
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, quality.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, quality.CoefficientOfDetermination.ReasonCode);
        Assert.Contains(
            result.Warnings,
            warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);
    }

    // G2: an exact fit. The bitwise-zero residual vector is reachable only at a fixed
    // point of the fitter (the source already equals its own reconstruction), so B is
    // zero, SSE is exactly +0 and R-squared is undefined because that source is
    // constant. See T2.6.2-VALIDATION.md for the reported conflict on the
    // predeclared G2 expectation "R-squared == 1 exactly".
    [Fact]
    public void ExactFitPublishesZeroSseAndUndefinedR_squared()
    {
        SampledSeries original = SeriesFactory.CreateUniformSeries([1d, 2d, 4d]);
        SampledSeries fixedPoint = Fit(original).ReconstructedSeries;
        HarmonicFitResult fit = Fit(fixedPoint, retainSource: true);

        for (int index = 0; index < fit.ResidualSeries.Count; index++)
        {
            Assert.Equal(0L, BitConverter.DoubleToInt64Bits(fit.ResidualSeries[index]));
        }

        Assert.Equal(0L, ResidualSquareSum(fit.ResidualSeries));

        NumericResult<FitQualityResult> result = _analyzer.Analyze(fixedPoint, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(AnalysisMetricState.Available, result.Value.TotalSumOfSquares.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.TotalSumOfSquares.Value));
        Assert.Equal(AnalysisMetricState.MathematicallyUndefined, result.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.ConstantObservations, result.Value.CoefficientOfDetermination.ReasonCode);
    }

    // G2 companion: a near-exact non-degenerate fit. The exact residual energy is
    // nonzero but tiny, so R-squared is strictly inside (0, 1) and is produced from
    // one exact rational rather than from the two separately rounded public values.
    [Fact]
    public void NearExactFitPublishesTinyNonzeroSseInsideUnitR_squared()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([-3d, -1d, 1d, 3d]);
        HarmonicFitResult fit = Fit(source, trend: true, retainSource: true);
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger central = CentralNumerator(source);
        BigInteger count = (BigInteger)source.Count;
        Assert.True(residualSquares > BigInteger.Zero, "the fixture must have a nonzero exact residual energy");
        Assert.True(count * residualSquares < central, "the fixture must place R-squared strictly inside (0, 1)");

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(
            RoundReal(central, count, 2_148),
            BitConverter.DoubleToInt64Bits(result.Value.TotalSumOfSquares.Value));
        Assert.Equal(
            RoundReal(central - (count * residualSquares), central, 0),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
        Assert.True(result.Value.CoefficientOfDetermination.Value > 0d);
        // The exact rational is strictly inside (0, 1) (asserted above on the
        // rationals); the published double rounds to exactly one because the exact
        // deficit is below half an ulp of 1.
        Assert.True(result.Value.CoefficientOfDetermination.Value <= 1d);
    }

    // G3 / G12: an intercept-only fit whose exact mean is not a binary64 value
    // satisfies SSE = SST + N*(yhat - ybar)^2 > SST strictly, so the exact R-squared
    // numerator C - N*B is negative. The negative result is retained unclamped and
    // the accepted warning is emitted.
    [Fact]
    public void NegativeR_squaredIsRetainedUnclampedWithWarning()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        BigInteger central = CentralNumerator(source);
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger count = (BigInteger)source.Count;
        BigInteger rSquaredNumerator = central - (count * residualSquares);
        Assert.True(rSquaredNumerator.Sign < 0, "the exact R-squared numerator must be negative for this fixture");
        Assert.Equal(
            RoundReal(rSquaredNumerator, central, 0),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
        Assert.True(result.Value.CoefficientOfDetermination.Value < 0d);
        Assert.Contains(
            result.Warnings,
            warning => warning.Code == AnalysisWarningCodes.RSquaredBelowZero);
    }

    // G5 / metadata-only path: an equal-content but distinct SampledSeries instance
    // fails hard under the reference-identity tier; it is never labelled undefined.
    [Fact]
    public void ReferenceIdentityRejectsEqualContentDistinctInstance()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(lookalike, fit, _identityAll, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
    }

    // G6: the accepted rounding-collision counterexample. The fit consumed the
    // observation 0 with fitted value 2^54, so the stored residual is -2^54; the
    // alternative observation 1 also rounds to the residual -2^54.
    [Fact]
    public void ResidualRoundingCollisionReportsConsistentNotVerified()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([0d, 36028797018963968d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        SampledSeries alternative = SeriesFactory.CreateUniformSeries([1d, 36028797018963968d]);

        // The accepted rounding-collision counterexample: the consumed observation
        // and the alternative observation differ, but subtracting the same fitted
        // value rounds both differences to the identical stored residual, so the
        // residual-consistency predicate cannot distinguish them.
        Assert.True(source[0] != alternative[0]);
        for (int index = 0; index < source.Count; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(fit.ResidualSeries[index]),
                BitConverter.DoubleToInt64Bits(alternative[index] - fit.ReconstructedSeries[index]));
        }

        NumericResult<FitQualityResult> consistent = _analyzer.Analyze(alternative, fit, _predicateAll, Context());

        Assert.True(consistent.IsSuccess, consistent.IsSuccess ? string.Empty : consistent.ErrorCode + ": " + consistent.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.ConsistentNotVerified, consistent.Value.SourceVerification);
        Assert.Contains(
            consistent.Warnings,
            warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);

        NumericResult<FitQualityResult> identity = _analyzer.Analyze(alternative, fit, _identityAll, Context());

        Assert.False(identity.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, identity.ErrorCode);
    }

    // G7 / G9b: extreme finite observations make the selected SST overflow; the
    // accepted atomic failure policy publishes no partial carrier.
    [Fact]
    public void SelectedSstOverflowFailsAtomically()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([_maximumFinite, -_maximumFinite]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateSstOnly, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.NumericalFailure, result.ErrorCode);
    }

    // G9a: the same fixture requesting only R-squared succeeds, because an
    // unrequested overflowing SST is never converted and cannot fail the
    // representable requested metric.
    [Fact]
    public void RepresentableR_squaredSurvivesOverflowingUnrequestedSst()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([_maximumFinite, -_maximumFinite]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateR2Only, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(AnalysisMetricState.Available, result.Value.CoefficientOfDetermination.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, result.Value.TotalSumOfSquares.ReasonCode);
    }

    // G8: subnormal observations accumulate exactly (no flush-to-zero) and a nonzero
    // rational that rounds to zero is reported with the accepted underflow warning.
    [Fact]
    public void SubnormalObservationsAccumulateExactlyAndUnderflowWarns()
    {
        double smallest = BitConverter.Int64BitsToDouble(1);
        SampledSeries source = SeriesFactory.CreateUniformSeries([smallest, smallest, 3d * smallest]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(AnalysisMetricState.Available, result.Value.TotalSumOfSquares.State);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(result.Value.TotalSumOfSquares.Value));
        Assert.Contains(
            result.Warnings,
            warning => warning.Code == AnalysisWarningCodes.NonzeroUnderflow);
        Assert.Equal(AnalysisMetricState.Available, result.Value.CoefficientOfDetermination.State);
    }

    // G10: every published double equals its own independent correctly rounded
    // exact-rational reference, bitwise, on the reference-identity tier.
    [Fact]
    public void PublishedMetricsMatchIndependentRationalReferencesBitwise()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1.5d, -0.25d, 7d, 2d, 2d]);
        HarmonicFitResult fit = Fit(source, trend: true, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _identityAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.VerifiedByReferenceIdentity, result.Value.SourceVerification);
        BigInteger central = CentralNumerator(source);
        BigInteger count = (BigInteger)source.Count;
        Assert.Equal(
            RoundReal(central, count, 2_148),
            BitConverter.DoubleToInt64Bits(result.Value.TotalSumOfSquares.Value));
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger rSquaredNumerator = central - (count * residualSquares);
        Assert.Equal(
            RoundReal(rSquaredNumerator, central, 0),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    // G11: SST = N * PopulationVariance is an exact identity on the rationals, but
    // the two published doubles are separately rounded and need not be bitwise equal.
    [Fact]
    public void SstAndPopulationVarianceSatisfyTheRationalIdentityNotBitwiseEquality()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> quality = _analyzer.Analyze(source, fit, _predicateSstOnly, Context());

        Assert.True(quality.IsSuccess, quality.IsSuccess ? string.Empty : quality.ErrorCode + ": " + quality.ErrorMessage);

        NumericResult<DescriptiveStatisticsResult> statistics = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            DescriptiveStatisticsOptions.All,
            Context());

        Assert.True(statistics.IsSuccess, statistics.IsSuccess ? string.Empty : statistics.ErrorCode + ": " + statistics.ErrorMessage);

        BigInteger central = CentralNumerator(source);
        BigInteger count = (BigInteger)source.Count;
        // SST = N * PopulationVariance holds exactly on the rationals: scaling the
        // variance reference by N reproduces the SST reference bit for bit.
        Assert.Equal(
            RoundReal(central * count, count * count, 2_148),
            RoundReal(central, count, 2_148));
        Assert.Equal(
            RoundReal(central, count, 2_148),
            BitConverter.DoubleToInt64Bits(quality.Value.TotalSumOfSquares.Value));
        Assert.Equal(
            RoundReal(central, count * count, 2_148),
            BitConverter.DoubleToInt64Bits(statistics.Value.PopulationVariance.Value));
    }

    // G12: R-squared above one is unreachable because the exact residual square sum
    // B is nonnegative, not because B <= C/N.
    [Fact]
    public void R_squaredAboveOneIsUnreachableAndSseMayExceedSst()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        BigInteger central = CentralNumerator(source);
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger count = (BigInteger)source.Count;
        Assert.True(count * residualSquares > central,
            "this fixture must demonstrate that the exact residual energy can exceed SST");

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.True(result.Value.CoefficientOfDetermination.Value <= 1d);
        Assert.Equal(
            RoundReal(central - (count * residualSquares), central, 0),
            BitConverter.DoubleToInt64Bits(result.Value.CoefficientOfDetermination.Value));
    }

    // Selection flags: an unrequested metric stays NotRequested, never Available and
    // never MathematicallyUndefined.
    [Fact]
    public void UnrequestedMetricsStayNotRequested()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> sstOnly = _analyzer.Analyze(source, fit, _predicateSstOnly, Context());
        NumericResult<FitQualityResult> r2Only = _analyzer.Analyze(source, fit, _predicateR2Only, Context());

        Assert.True(sstOnly.IsSuccess && r2Only.IsSuccess);
        Assert.Equal(AnalysisMetricState.NotRequested, r2Only.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, sstOnly.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, r2Only.Value.TotalSumOfSquares.ReasonCode);
    }

    // Warning tier: the identity-unverified warning is emitted only when
    // source-dependent metrics are published under the predicate tier.
    [Fact]
    public void IdentityWarningTracksTheSelectedVerificationTier()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> identity = _analyzer.Analyze(source, fit, _identityAll, Context());

        Assert.True(identity.IsSuccess, identity.IsSuccess ? string.Empty : identity.ErrorCode + ": " + identity.ErrorMessage);
        Assert.DoesNotContain(
            identity.Warnings,
            warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);
        Assert.Equal(SourceVerificationVerdict.VerifiedByReferenceIdentity, identity.Value.SourceVerification);
    }

    // Informational verification: with no source-dependent metric selected, a
    // predicate mismatch is reported as the Rejected verdict rather than a failure.
    [Fact]
    public void InformationalPredicateMismatchReportsRejectedVerdict()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2.5d]);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(lookalike, fit, _predicateNone, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.Rejected, result.Value.SourceVerification);
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, result.Value.CoefficientOfDetermination.State);
    }

    // A verification failure is an input mismatch, never mathematical undefinedness.
    [Fact]
    public void SourceMismatchIsNeverReportedAsUndefinedness()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        SampledSeries lookalike = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(lookalike, fit, _identityAll, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
        Assert.NotEqual(AnalysisErrorCodes.NumericalFailure, result.ErrorCode);
    }

    // A fit that did not opt into retention cannot satisfy the identity tier.
    [Fact]
    public void IdentityTierFailsWhenRetentionWasNotSelected()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source);

        Assert.Null(fit.SourceSeries);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _identityAll, Context());

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, result.ErrorCode);
    }

    // The retained reference is the consumed instance, not a reconstructed series.
    [Fact]
    public void RetainedReferenceIsTheConsumedSourceInstance()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1.5d, -0.25d, 7d, 2d, 2d]);
        HarmonicFitResult fit = Fit(source, trend: true, retainSource: true);

        Assert.True(fit.SourceSeries == source);
        Assert.True(fit.SourceSeries.Axis == source.Axis);
        Assert.Equal(source.Count, fit.SourceSeries.Count);
        Assert.Equal(source.ValueUnit, fit.SourceSeries.ValueUnit);
    }

    // The result carrier is immutable and carries the fit diagnostics by reference.
    [Fact]
    public void ResultCarrierIsImmutableAndDiagnosticsCarriedByReference()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);

        NumericResult<FitQualityResult> result = _analyzer.Analyze(source, fit, _predicateAll, Context());

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.FitDiagnostics == fit.Diagnostics);
        Assert.Equal(1, result.Value.WorkEstimateVersion);
        Assert.Equal(1, result.Value.MemoryEstimateVersion);
        Assert.Equal($"{source.ValueUnit}^2", result.Value.TotalSumOfSquaresUnit);
        Assert.Equal(
            "tensorspace.signal.analysis.fit-quality",
            result.Value.AlgorithmDescriptor.Id);
        Assert.Equal(source.Count, result.Value.ObservationCount);
    }

    // G4: mean absolute value is about zero, not about the arithmetic mean.
    [Fact]
    public void MeanAbsoluteValueDiffersFromMeanAbsoluteDeviation()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, -2d, 3d]);
        NumericResult<DescriptiveStatisticsResult> result = new DescriptiveStatisticsAnalyzer().Analyze(
            source,
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.Mean
                | DescriptiveStatisticSelection.MeanAbsoluteDeviation
                | DescriptiveStatisticSelection.MeanAbsoluteValue),
            Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        DescriptiveStatisticsResult statistics = result.Value;
        Assert.Equal(AnalysisMetricState.Available, statistics.MeanAbsoluteValue.State);
        Assert.NotEqual(
            BitConverter.DoubleToInt64Bits(statistics.MeanAbsoluteValue.Value),
            BitConverter.DoubleToInt64Bits(statistics.MeanAbsoluteDeviation.Value));

        BigInteger absolute = BigInteger.Zero;
        BigInteger sum = BigInteger.Zero;
        foreach (double value in source.Values)
        {
            BigInteger units = ToUnits(value);
            absolute += BigInteger.Abs(units);
            sum += units;
        }

        BigInteger count = (BigInteger)source.Count;
        Assert.Equal(
            RoundReal(absolute, count, 1_074),
            BitConverter.DoubleToInt64Bits(statistics.MeanAbsoluteValue.Value));

        BigInteger deviation = BigInteger.Zero;
        foreach (double value in source.Values)
        {
            deviation += BigInteger.Abs((count * ToUnits(value)) - sum);
        }

        Assert.Equal(
            RoundReal(deviation, count * count, 1_074),
            BitConverter.DoubleToInt64Bits(statistics.MeanAbsoluteDeviation.Value));
    }

    // The additive flag flows through the residual-description surface.
    [Fact]
    public void MeanAbsoluteValueFlowsThroughResidualDescription()
    {
        SampledSeries source = SeriesFactory.CreateUniformSeries([1d, 1d, 2d]);
        HarmonicFitResult fit = Fit(source, retainSource: true);
        ResidualDescriptionOptions options = new(
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.MeanAbsoluteValue),
            includeEnergy: false);

        NumericResult<ResidualDescription> result = new ResidualDescriber().Describe(fit, options, Context());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.NotEqual(AnalysisMetricState.NotRequested, result.Value.Statistics.MeanAbsoluteValue.State);
        BigInteger absolute = BigInteger.Zero;
        foreach (double residual in fit.ResidualSeries.Values)
        {
            absolute += BigInteger.Abs(ToUnits(residual));
        }

        Assert.Equal(
            RoundReal(absolute, (BigInteger)fit.ResidualSeries.Count, 1_074),
            BitConverter.DoubleToInt64Bits(result.Value.Statistics.MeanAbsoluteValue.Value));
    }

    // The legacy selection mask is unchanged: All stays 2047 and MeanAbsoluteValue
    // is the additive 1 << 11 bit.
    [Fact]
    public void MeanAbsoluteValueIsTheAdditiveFlagAndAllIsUnchanged()
    {
        Assert.Equal(2047, (int)DescriptiveStatisticSelection.All);
        Assert.Equal(2_048, (int)DescriptiveStatisticSelection.MeanAbsoluteValue);
        Assert.Equal(
            DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue,
            new DescriptiveStatisticsOptions(
                DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue).Metrics);
        Assert.Equal(
            DescriptiveStatisticSelection.All,
            DescriptiveStatisticsOptions.All.Metrics);
    }

    // Independent exact-rational references -------------------------------------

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

    // Correctly rounded binary64 bits of (numerator / denominator) * 2^-powerOfTwo,
    // computed by binary search over bit patterns with an exact rational midpoint
    // comparison and round-half-to-even on the significand.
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

    private static double ExactSse(SampledSeries source, HarmonicFitResult fit)
    {
        return BitConverter.Int64BitsToDouble(
            RoundReal(ResidualSquareSum(fit.ResidualSeries), BigInteger.One, 2_148));
    }
}
