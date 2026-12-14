using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicSolverDiagnosticsTests
{
    private readonly HarmonicRegressor _regressor = new();

    // binary64 machine epsilon, exactly 2^-52.
    private const double MachineEpsilon = 2.2204460492503131e-16;

    // 1 / sqrt(epsilon) = 2^26 exactly.
    private const double IllConditioningThreshold = 67108864d;

    // Absolute tolerance 2^-45 for closed-form references.
    private const double ExactTolerance = 2.8421709430404007e-14;

    // Absolute tolerance 2^-44 for solver-computed references (T2.6-NUMERICAL-SPEC.md section 5).
    private const double RelativeTolerance = 5.6843418860808015e-14;

    // Relative tolerance for a published condition number. A binary64 SVD of a
    // matrix whose condition number is kappa bounds the absolute error of sigma_min
    // by O(epsilon * sigma_max), i.e. a relative error of O(epsilon * kappa). For the
    // S4 fixture epsilon * kappa = 1.3e-7, so 2^-20 is used with margin.
    private const double ConditionRelativeTolerance = 9.094967017729283e-7;

    // S3: closed-form eigenvalues of the column-normalized design Gram matrix.
    private const double S3MaximumSingularValue = 1.121694650850738935482513425990266824928;
    private const double S3MedianSingularValue = 1d;
    private const double S3MinimumSingularValue = 0.8612787645430710805418488805096569439589;
    private const double S3ConditionNumber = 1.302359580925955711378743777820451501778;

    // S4: N = 128, frequencies 1/16 and 1/16 + 2^-36, no trend (p = 5). The
    // generator and reproducibility record live in T2.6.1-VALIDATION.md.
    // F72: the T2.6-TEST-PLAN.md S4 decimals for the two largest singular values
    // (1.4142135624054212738309 and 1.414213562340768819760979) are superseded.
    // They were generated from the j = -N/2 .. N/2-1 centring, whereas the accepted
    // fitter centres at (N - 1) / 2 (HarmonicRegressor.cs line 163). The corrected
    // closed-form reference is sqrt(2): the two near-duplicate cosine and sine
    // column pairs each have unit-norm inner product 1 - O(2^-55), so each pair
    // contributes singular values sqrt(2 - O(2^-55)) and O(2^-28), and the
    // intercept column is exactly orthogonal to every harmonic column because
    // sum over 128 samples of exp(2 pi i (k/16) (j - 63.5)) vanishes for k = 1.
    private const double S4LargestSingularValue = 1.41421356237309504880168872420969807856967187537694807317668;
    private const double S4SecondSingularValue = 1.41421356237309504880168872420969807856967187537694807317668;
    private const double S4MedianSingularValue = 1d;
    private const double S4FourthSingularValue = 2.390128120344383817907173e-9;
    private const double S4MinimumSingularValue = 2.373063526850076750933509e-9;
    private const double S4ConditionNumber = 595944249.4498240088500203;

    // S1: an intercept-only design has one column whose only entry is 1, so the
    // column-normalized design is exactly [1] and its singular value is 1. The
    // unnormalized column would have singular value sqrt(5), which is the
    // convention check this fixture exists to protect.
    [Fact]
    public void SolverDiagnostics_InterceptOnlyNormalizedDesignReference()
    {
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(new double[] { 1.5, 2.25, -0.5, 3.125, 0.75 }),
            Options([], retention: HarmonicSingularValueRetention.Extrema),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(HarmonicDesignConvention.ColumnNormalized, diagnostics.DesignConvention);
        Assert.Equal(HarmonicSingularValueRetention.Extrema, diagnostics.Retention);
        Assert.Equal(5, diagnostics.SampleCount);
        Assert.Equal(1, diagnostics.ParameterCount);
        Assert.Empty(diagnostics.SingularValues);
        Assert.True(Math.Abs(diagnostics.MaximumSingularValue - 1d) <= ExactTolerance,
            "intercept-only normalized-design maximum singular value must equal 1, not sqrt(5)");
        Assert.True(Math.Abs(diagnostics.MinimumSingularValue - 1d) <= ExactTolerance,
            "intercept-only normalized-design minimum singular value must equal 1, not sqrt(5)");
        Assert.Equal(1, fit.Value.Diagnostics.NumericalRank);
        Assert.Equal(1d, fit.Value.Diagnostics.ConditionNumber);
        Assert.Equal(Math.Max(5, 1) * MachineEpsilon * diagnostics.MaximumSingularValue, fit.Value.Diagnostics.RankTolerance);
    }

    // S2: two frequencies plus the linear trend give p = 2*2 + 2 = 6.
    [Fact]
    public void SolverDiagnostics_TwoFrequencyDesignHasSixParameters()
    {
        var sampleCount = 64;
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, 1d / 16d, 2.5, 0.4, 1.25)),
            Options(new double[] { 1d / 16d, 1d / 32d }, includeLinearTrend: true, retention: HarmonicSingularValueRetention.FullArray),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(sampleCount, diagnostics.SampleCount);
        Assert.Equal(6, diagnostics.ParameterCount);
        Assert.Equal(6, diagnostics.SingularValues.Length);
        Assert.Equal(6, fit.Value.Diagnostics.NumericalRank);
        Assert.True(fit.Value.Diagnostics.ConditionNumber < IllConditioningThreshold,
            "the two-frequency trend design must stay well below the ill-conditioning threshold");
        Assert.Equal(diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue, fit.Value.Diagnostics.ConditionNumber);
        Assert.Equal(Math.Max(sampleCount, 6) * MachineEpsilon * diagnostics.MaximumSingularValue, fit.Value.Diagnostics.RankTolerance);
        Assert.True(AllSingularValuesFiniteAndNonNegative(diagnostics.SingularValues),
            "every retained singular value must be finite and non-negative");
        Assert.True(MaxOf(diagnostics.SingularValues) == diagnostics.MaximumSingularValue,
            "the retained array maximum must equal the retained extrema maximum");
        Assert.True(MinOf(diagnostics.SingularValues) == diagnostics.MinimumSingularValue,
            "the retained array minimum must equal the retained extrema minimum");
        Assert.Equal(6, CountAboveThreshold(diagnostics.SingularValues, fit.Value.Diagnostics.RankTolerance));
    }

    // S3: N = 5, frequency 1/4. The raw Gram matrix of the centred design is
    // [[5,-1,0],[-1,3,0],[0,0,2]], whose eigenvalues are 3 +- 1/sqrt(15) and 2.
    // Dividing by the squared column norms 5, 3 and 2 gives singular values
    // sqrt(1 + 1/sqrt(15)), 1 and sqrt(1 - 1/sqrt(15)), and the condition number
    // (sqrt(15) + 1)/sqrt(14).
    [Fact]
    public void SolverDiagnostics_NonorthogonalDesignMatchesAnalyticGramReference()
    {
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(new double[] { 1d, 2d, 3d, 4d, 5d }),
            Options(new double[] { 1d / 4d }, retention: HarmonicSingularValueRetention.FullArray),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(5, diagnostics.SampleCount);
        Assert.Equal(3, diagnostics.ParameterCount);
        Assert.Equal(3, fit.Value.Diagnostics.NumericalRank);
        Assert.True(AllSingularValuesFiniteAndNonNegative(diagnostics.SingularValues),
            "every retained singular value must be finite and non-negative");
        Assert.True(MultisetMatches(
                diagnostics.SingularValues,
                new double[] { S3MaximumSingularValue, S3MedianSingularValue, S3MinimumSingularValue },
                ExactTolerance * S3MaximumSingularValue),
            "the retained multiset must match the analytic Gram reference in provider order-independent form");
        Assert.True(Math.Abs(fit.Value.Diagnostics.ConditionNumber - S3ConditionNumber) <= ExactTolerance,
            "the condition number must match (sqrt(15) + 1) / sqrt(14)");
        Assert.True(fit.Value.Diagnostics.ConditionNumber == diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue,
            "the published condition number must be the ratio of the retained extrema");
    }

    // S4: N = 128, frequencies 1/16 and 1/16 + 2^-36, no trend (p = 5).
    [Theory]
    [InlineData(IllConditioningPolicy.Reject)]
    [InlineData(IllConditioningPolicy.AllowWithWarning)]
    public void SolverDiagnostics_IllConditionedDesignMatchesArbitraryPrecisionReference(IllConditioningPolicy policy)
    {
        var sampleCount = 128;
        var firstFrequency = 1d / 16d;
        var secondFrequency = firstFrequency + Math.Pow(2d, -36d);
        var attempt = _regressor.Attempt(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, firstFrequency, 1d, 0d, 0d)),
            Options(new double[] { firstFrequency, secondFrequency }, retention: HarmonicSingularValueRetention.FullArray, illConditioningPolicy: policy),
            Context());

        var retained = RetainedSingularValues(attempt);
        Assert.Equal(5, retained.Length);
        var retainedTolerance = RelativeTolerance * MaximumSingularValueOf(attempt);
        Assert.True(MultisetMatches(
                retained,
                new double[] { S4LargestSingularValue, S4SecondSingularValue, S4MedianSingularValue, S4FourthSingularValue, S4MinimumSingularValue },
                retainedTolerance),
            "the retained multiset must match the recorded reference within 2^-44 * sigma_max");
        Assert.True(Math.Abs(ConditionNumberOf(attempt) - S4ConditionNumber) <= ConditionRelativeTolerance * S4ConditionNumber,
            "the condition number must match the recorded reference within the sigma_min error bound");
        Assert.Equal(MaximumSingularValueOf(attempt) / MinimumSingularValueOf(attempt), ConditionNumberOf(attempt));
        Assert.Equal(Math.Max(sampleCount, 5) * MachineEpsilon * MaximumSingularValueOf(attempt), RankToleranceOf(attempt));
        Assert.Equal(5, CountAboveThreshold(retained, RankToleranceOf(attempt)));
        Assert.True(MinimumSingularValueOf(attempt) > RankToleranceOf(attempt),
            "the smallest singular value must exceed the rank tolerance");
        var rankMargin = MinimumSingularValueOf(attempt) / RankToleranceOf(attempt);
        Assert.True(rankMargin > 59000d && rankMargin < 59100d,
            "the rank margin sigma_min / rankTolerance is about 2^15.85");
        var referenceMargin = MinimumSingularValueOf(attempt) / (RelativeTolerance * MaximumSingularValueOf(attempt));
        Assert.True(referenceMargin > 29000d && referenceMargin < 30000d,
            "the F68 margin between the reference minimum singular value and the retained-value tolerance is about 29,500 = 2^14.8");

        if (policy == IllConditioningPolicy.Reject)
        {
            Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
            Assert.False(attempt.Fit.IsSuccess);
            Assert.Equal(HarmonicFitErrorCodes.IllConditioned, attempt.FailureCode);
            Assert.Equal(HarmonicFitFailureStage.ConditionRejection, attempt.FailureStage);
            Assert.True(FailureMessageOf(attempt).StartsWith("Normalized design condition number"),
                "the condition-rejection message must report the normalized design condition number");
            Assert.True(ConditionNumberOf(attempt) > IllConditioningThreshold,
                "the published condition number must exceed the threshold for this rejection");
            Assert.True(FailureDiagnosticsOf(attempt).ConditionNumberAvailable,
                "condition rejection must mark the condition number available");
        }
        else
        {
            Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
            Assert.True(attempt.Fit.IsSuccess);
            Assert.True(attempt.FailureStage is null, "a succeeded attempt carries no failure stage");
            Assert.Equal(5, attempt.Fit.Value.Diagnostics.NumericalRank);
            Assert.Single(attempt.Warnings);
            Assert.Equal(HarmonicFitErrorCodes.IllConditioned, attempt.Warnings[0].Code);
        }
    }

    // S5: N = 2048 with frequencies 0.1 and BitIncrement(0.1) is rank deficient.
    [Theory]
    [InlineData(IllConditioningPolicy.Reject)]
    [InlineData(IllConditioningPolicy.AllowWithWarning)]
    public void SolverDiagnostics_RankDeficientDesignPublishesRankRejectionDiagnostics(IllConditioningPolicy policy)
    {
        var sampleCount = 2048;
        var firstFrequency = 0.1;
        var secondFrequency = Math.BitIncrement(firstFrequency);
        var attempt = _regressor.Attempt(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, firstFrequency, 1d, 0d, 0d)),
            Options(new double[] { firstFrequency, secondFrequency }, retention: HarmonicSingularValueRetention.FullArray, illConditioningPolicy: policy),
            Context(maxIterations: 1000000, maxMemoryMegabytes: 16));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.False(attempt.Fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.RankRejection, attempt.FailureStage);
        Assert.True(FailureMessageOf(attempt).StartsWith("Normalized design numerical rank"),
            "the rank-rejection message must report the normalized design numerical rank");
        Assert.Contains("singular-value threshold is", FailureMessageOf(attempt), StringComparison.Ordinal);
        Assert.True(FailureDiagnosticsOf(attempt).NumericalRank < 5 && FailureDiagnosticsOf(attempt).NumericalRank > 0,
            "the published numerical rank must be deficient but non-zero");
        Assert.Equal(5, FailureDiagnosticsOf(attempt).SingularValues.Length);
        Assert.True(FailureDiagnosticsOf(attempt).RankTolerance > 0d, "the published rank tolerance must be positive");
        Assert.True(FailureDiagnosticsOf(attempt).RankTolerance < 1e-6,
            "the published rank tolerance must be small enough to admit the near-duplicate frequency");
        Assert.True(FailureDiagnosticsOf(attempt).MinimumSingularValue <= FailureDiagnosticsOf(attempt).RankTolerance,
            "the smallest singular value must not exceed the rank tolerance for this rejection");
        Assert.Equal(FailureDiagnosticsOf(attempt).NumericalRank, CountAboveThreshold(FailureDiagnosticsOf(attempt).SingularValues, FailureDiagnosticsOf(attempt).RankTolerance));
        Assert.False(FailureDiagnosticsOf(attempt).ConditionNumberAvailable,
            "rank rejection must not mark a condition number available");
        Assert.Equal(0d, FailureDiagnosticsOf(attempt).ConditionNumber);
    }

    // S6: the reachable ill-conditioned-but-full-rank design rejects under the
    // default policy and publishes a finite condition number.
    [Fact]
    public void SolverDiagnostics_IllConditionedRejectionPublishesFiniteConditionNumber()
    {
        var (input, firstFrequency, secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        var attempt = _regressor.Attempt(
            input,
            Options(new double[] { firstFrequency, secondFrequency }, retention: HarmonicSingularValueRetention.Extrema),
            Context());

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.IllConditioned, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.ConditionRejection, attempt.FailureStage);
        Assert.True(FailureDiagnosticsOf(attempt).ConditionNumberAvailable,
            "condition rejection must mark the condition number available");
        Assert.True(double.IsFinite(FailureDiagnosticsOf(attempt).ConditionNumber),
            "the published condition number must be finite");
        Assert.True(FailureDiagnosticsOf(attempt).ConditionNumber > IllConditioningThreshold,
            "the published condition number must exceed the threshold for this rejection");
        Assert.Empty(FailureDiagnosticsOf(attempt).SingularValues);
        Assert.Equal(5, FailureDiagnosticsOf(attempt).NumericalRank);
        Assert.True(FailureDiagnosticsOf(attempt).MinimumSingularValue > 0d,
            "the retained minimum singular value must be positive for a full-rank design");
    }

    // S7: the production predicates are exercised directly so exact threshold
    // equality is proven without injecting values into a completed regression.
    [Fact]
    public void SolverDiagnostics_PolicyDecisionMatchesExactThresholdEquality()
    {
        var threshold = HarmonicFitPolicy.IllConditioningThreshold();
        Assert.True(threshold == IllConditioningThreshold,
            "the production ill-conditioning threshold must equal 1/sqrt(epsilon) = 2^26 exactly");

        var condition = HarmonicFitPolicy.ConditionNumber(Math.Pow(2d, 26d), 1d);
        Assert.True(condition == IllConditioningThreshold,
            "the production condition predicate must return exactly 2^26 for sigma_max 2^26 and sigma_min 1");
        Assert.False(HarmonicFitPolicy.IllConditioned(condition, threshold),
            "condition number exactly 2^26 must not be ill-conditioned because the comparison is strict");
        Assert.True(HarmonicFitPolicy.IllConditioned(Math.BitIncrement(condition), threshold),
            "the successor of 2^26 must be ill-conditioned");

        var rankTolerance = HarmonicFitPolicy.RankTolerance(128, 1, Math.Pow(2d, 52d));
        Assert.True(rankTolerance == 128d,
            "max(N,p) * epsilon * sigma_max must equal 128 exactly for N = 128 and sigma_max = 2^52");
        Assert.False(HarmonicFitPolicy.CountSingularValue(128d, rankTolerance),
            "a singular value exactly equal to the rank tolerance must not count because the comparison is strict");
        Assert.True(HarmonicFitPolicy.CountSingularValue(Math.BitIncrement(128d), rankTolerance),
            "the successor of the rank tolerance must count toward the numerical rank");
        Assert.False(HarmonicFitPolicy.CountSingularValue(Math.BitDecrement(128d), rankTolerance),
            "the predecessor of the rank tolerance must not count toward the numerical rank");
    }

    // S8: the same design as S6 succeeds under AllowWithWarning, and the retained
    // extrema must agree with the numbers quoted in the warning message.
    [Fact]
    public void SolverDiagnostics_AllowWithWarningExtremaMatchWarningMessage()
    {
        var (input, firstFrequency, secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        var attempt = _regressor.Attempt(
            input,
            Options(new double[] { firstFrequency, secondFrequency }, retention: HarmonicSingularValueRetention.Extrema, illConditioningPolicy: IllConditioningPolicy.AllowWithWarning),
            Context());

        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.True(attempt.Fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(attempt.Fit.Value.SolverDiagnostics);
        Assert.Single(attempt.Warnings);
        Assert.Equal(HarmonicFitErrorCodes.IllConditioned, attempt.Warnings[0].Code);
        Assert.True(attempt.Warnings[0].Message.Contains(attempt.Fit.Value.Diagnostics.NumericalRank.ToString()),
            "the warning message must quote the numerical rank that the diagnostics report");
        Assert.True(MessageQuotesNumber(attempt.Warnings[0].Message, attempt.Fit.Value.Diagnostics.ConditionNumber),
            "the warning message must quote the condition number that the diagnostics report");
        Assert.True(attempt.Fit.Value.Diagnostics.ConditionNumber == diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue,
            "the published condition number must be the ratio of the retained extrema");
        Assert.True(attempt.Fit.Value.Diagnostics.NumericalRank == 5,
            "the design must remain full rank under AllowWithWarning");
    }

    // Retention selects the carrier shape; the underlying fit is unchanged.
    [Theory]
    [InlineData(HarmonicSingularValueRetention.None)]
    [InlineData(HarmonicSingularValueRetention.Extrema)]
    [InlineData(HarmonicSingularValueRetention.FullArray)]
    public void SolverDiagnostics_RetentionModesShapeTheCarrier(HarmonicSingularValueRetention retention)
    {
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(64, 1d / 16d, 2.5, 0.4, 1.25)),
            Options(new double[] { 1d / 16d, 1d / 32d }, includeLinearTrend: true, retention: retention),
            Context());

        Assert.True(fit.IsSuccess);
        Assert.Equal(6, fit.Value.Diagnostics.ParameterCount);
        Assert.Equal(6, fit.Value.Diagnostics.NumericalRank);
        if (retention == HarmonicSingularValueRetention.None)
        {
            Assert.True(fit.Value.SolverDiagnostics is null,
                "retention None must not construct the extended diagnostics carrier");
            return;
        }

        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(retention, diagnostics.Retention);
        Assert.Equal(64, diagnostics.SampleCount);
        Assert.Equal(6, diagnostics.ParameterCount);
        Assert.True(diagnostics.MaximumSingularValue >= diagnostics.MinimumSingularValue,
            "the retained maximum must not be below the retained minimum");
        Assert.True(fit.Value.Diagnostics.ConditionNumber == diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue,
            "the published condition number must be the ratio of the retained extrema");
        if (retention == HarmonicSingularValueRetention.Extrema)
        {
            Assert.Empty(diagnostics.SingularValues);
            return;
        }

        Assert.Equal(6, diagnostics.SingularValues.Length);
        Assert.True(MaxOf(diagnostics.SingularValues) == diagnostics.MaximumSingularValue,
            "the retained array maximum must equal the retained extrema maximum");
        Assert.True(MinOf(diagnostics.SingularValues) == diagnostics.MinimumSingularValue,
            "the retained array minimum must equal the retained extrema minimum");
        Assert.Equal(6, CountAboveThreshold(diagnostics.SingularValues, fit.Value.Diagnostics.RankTolerance));
    }

    // Every carrier field is consistent with the retained array and the existing
    // published diagnostics for the same operation.
    [Fact]
    public void SolverDiagnostics_CarrierInvariantsMatchRetainedArray()
    {
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(64, 1d / 16d, 2.5, 0.4, 1.25)),
            Options(new double[] { 1d / 16d, 1d / 32d }, includeLinearTrend: true, retention: HarmonicSingularValueRetention.FullArray),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(HarmonicDesignConvention.ColumnNormalized, diagnostics.DesignConvention);
        Assert.Equal(HarmonicSingularValueRetention.FullArray, diagnostics.Retention);
        Assert.Equal(64, diagnostics.SampleCount);
        Assert.Equal(6, diagnostics.ParameterCount);
        Assert.Equal(6, diagnostics.SingularValues.Length);
        Assert.True(AllSingularValuesFiniteAndNonNegative(diagnostics.SingularValues),
            "every retained singular value must be finite and non-negative");
        Assert.True(diagnostics.MinimumSingularValue > 0d, "the minimum singular value must be positive for a full-rank design");
        Assert.True(fit.Value.Diagnostics.ConditionNumber == diagnostics.MaximumSingularValue / diagnostics.MinimumSingularValue,
            "the published condition number must be the ratio of the retained extrema");
        Assert.Equal(6, CountAboveThreshold(diagnostics.SingularValues, fit.Value.Diagnostics.RankTolerance));
        Assert.Equal(fit.Value.Diagnostics.NumericalRank, CountAboveThreshold(diagnostics.SingularValues, fit.Value.Diagnostics.RankTolerance));
    }

    // The carrier names the convention instead of implying an unnormalised one.
    [Fact]
    public void SolverDiagnostics_NormalizedDesignConventionIsColumnNormalized()
    {
        var sampleCount = 100;
        var frequency = 9d / 100d;
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, frequency, 3d, 1.5, 0.5)),
            Options(new double[] { frequency }, retention: HarmonicSingularValueRetention.FullArray),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Equal(HarmonicDesignConvention.ColumnNormalized, diagnostics.DesignConvention);
        Assert.Equal(3, diagnostics.ParameterCount);
        Assert.Equal(3, diagnostics.SingularValues.Length);
        for (var index = 0; index < diagnostics.SingularValues.Length; index++)
        {
            Assert.True(Math.Abs(diagnostics.SingularValues[index] - 1d) <= RelativeTolerance,
                "every singular value of this orthogonal centred design must equal 1");
        }

        Assert.True(diagnostics.MaximumSingularValue < Math.Sqrt(50d),
            "the normalised design must not report the unnormalised column norm sqrt(50)");
        Assert.True(Math.Abs(diagnostics.MaximumSingularValue - 10d) > 1e-3,
            "the normalised design must not report the unnormalised intercept column norm 10");
    }

    // The retained array is immutable and independent of any caller-side copy.
    [Fact]
    public void SolverDiagnostics_RetainedArrayIsImmutableAndIndependentOfCallerCopies()
    {
        var fit = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(64, 1d / 16d, 2.5, 0.4, 1.25)),
            Options(new double[] { 1d / 16d, 1d / 32d }, includeLinearTrend: true, retention: HarmonicSingularValueRetention.FullArray),
            Context());

        Assert.True(fit.IsSuccess);
        var diagnostics = Assert.IsType<HarmonicSolverDiagnostics>(fit.Value.SolverDiagnostics);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)diagnostics.SingularValues)[0] = 100d);
        var copy = diagnostics.SingularValues.ToArray();
        Assert.Equal(diagnostics.SingularValues.Length, copy.Length);
        for (var index = 0; index < copy.Length; index++)
        {
            Assert.Equal(diagnostics.SingularValues[index], copy[index]);
        }

        copy[0] = -1d;
        Assert.NotEqual(copy[0], diagnostics.SingularValues[0]);
    }

    // Provider order is preserved within an operation and stable across
    // independent operations.
    [Fact]
    public void SolverDiagnostics_RetainedOrderMatchesProviderOrderAcrossIndependentRuns()
    {
        var (input, firstFrequency, secondFrequency) = CreateCloseFrequencySeries(1e-11, 1d);
        var options = Options(new double[] { firstFrequency, secondFrequency }, retention: HarmonicSingularValueRetention.FullArray, illConditioningPolicy: IllConditioningPolicy.AllowWithWarning);
        var first = _regressor.Attempt(input, options, Context());
        var second = _regressor.Attempt(input, options, Context());

        Assert.True(first.Fit.IsSuccess);
        Assert.True(second.Fit.IsSuccess);
        var firstValues = SolverDiagnosticsOf(first.Fit.Value).SingularValues;
        var secondValues = SolverDiagnosticsOf(second.Fit.Value).SingularValues;
        Assert.Equal(firstValues.Length, secondValues.Length);
        for (var index = 0; index < firstValues.Length; index++)
        {
            Assert.Equal(firstValues[index], secondValues[index]);
        }

        Assert.Equal(first.Fit.Value.Diagnostics.ConditionNumber, second.Fit.Value.Diagnostics.ConditionNumber);
        Assert.Equal(first.Fit.Value.Diagnostics.NumericalRank, second.Fit.Value.Diagnostics.NumericalRank);
    }

    // The three-parameter constructor keeps retention None and the existing
    // default behaviour, including the version-2 resource estimate.
    [Fact]
    public void SolverDiagnostics_LegacyFitDefaultsToNoneRetention()
    {
        var options = new HarmonicFitOptions(new double[] { 1d / 16d });
        Assert.Equal(HarmonicSingularValueRetention.None, options.SingularValueRetention);
        Assert.False(options.IncludeLinearTrend);
        Assert.Equal(IllConditioningPolicy.Reject, options.IllConditioningPolicy);

        const int sampleCount = 64;
        const int parameterCount = 3;
        const long estimatedWork = (2L * sampleCount * parameterCount)
            + (2L * sampleCount * parameterCount * parameterCount)
            + (4L * parameterCount * parameterCount * parameterCount)
            + (14L * sampleCount);

        var atBoundary = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, 7d / sampleCount, 1.2, 0.13, 0.2)),
            new HarmonicFitOptions(new double[] { 7d / sampleCount }),
            new NumericContext(budget: new NumericBudget((int)estimatedWork, 1, TimeSpan.FromSeconds(10))));
        var belowBoundary = _regressor.Fit(
            SeriesFactory.CreateUniformSeries(CreateTone(sampleCount, 7d / sampleCount, 1.2, 0.13, 0.2)),
            new HarmonicFitOptions(new double[] { 7d / sampleCount }),
            new NumericContext(budget: new NumericBudget((int)estimatedWork - 1, 1, TimeSpan.FromSeconds(10))));

        Assert.True(atBoundary.IsSuccess);
        Assert.True(atBoundary.Value.SolverDiagnostics is null,
            "legacy Fit must not construct the extended diagnostics carrier");
        Assert.Equal(3, atBoundary.Value.Diagnostics.ParameterCount);
        Assert.Equal(3, atBoundary.Value.Diagnostics.NumericalRank);
        Assert.False(belowBoundary.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.ResourceBudgetExceeded, belowBoundary.ErrorCode);
        Assert.Contains("work v2", belowBoundary.ErrorMessage);
    }

    // Unsupported retention values are rejected before fitting.
    [Fact]
    public void SolverDiagnostics_UnsupportedRetentionIsRejected()
    {
        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(
            () => new HarmonicFitOptions(new double[] { 1d / 16d }, false, IllConditioningPolicy.Reject, (HarmonicSingularValueRetention)(-1)));
        Assert.True(error.Message.Contains("singular-value retention"),
            "the message must identify the unsupported singular-value retention");
        Assert.True(error.Message.Contains("singularValueRetention"),
            "the argument name must identify the retention argument");
    }

    // The extended diagnostics never enter a portable snapshot or provenance.
    [Fact]
    public void SolverDiagnostics_ExtendedDiagnosticsRemainInMemoryOnly()
    {
        var frequencies = new double[] { 1d / 16d };
        var input = SeriesFactory.CreateUniformSeries(CreateTone(64, 1d / 16d, 2.5, 0.4, 1.25));
        var plain = _regressor.Fit(input, Options(frequencies, includeLinearTrend: true), Context());
        var extended = _regressor.Fit(input, Options(frequencies, includeLinearTrend: true, retention: HarmonicSingularValueRetention.FullArray), Context());

        Assert.True(plain.IsSuccess);
        Assert.True(extended.IsSuccess);
        Assert.True(plain.Value.SolverDiagnostics is null,
            "retention None must not construct the extended diagnostics carrier");
        var carrier = Assert.IsType<HarmonicSolverDiagnostics>(extended.Value.SolverDiagnostics);
        Assert.Equal(HarmonicSingularValueRetention.FullArray, carrier.Retention);

        var plainSnapshot = plain.Value.ToModelSnapshot();
        var extendedSnapshot = extended.Value.ToModelSnapshot();
        Assert.Equal(plainSnapshot.Descriptor.ModelTypeId, extendedSnapshot.Descriptor.ModelTypeId);
        Assert.Equal(plainSnapshot.Parameters.TrainingSampleCount, extendedSnapshot.Parameters.TrainingSampleCount);
        Assert.Equal(plainSnapshot.Parameters.CenterSampleIndex, extendedSnapshot.Parameters.CenterSampleIndex);
        Assert.Equal(plainSnapshot.Parameters.SampleInterval, extendedSnapshot.Parameters.SampleInterval);
        Assert.Equal(plainSnapshot.Parameters.SampleIntervalUnit, extendedSnapshot.Parameters.SampleIntervalUnit);
        Assert.Equal(plainSnapshot.Parameters.ValueUnit, extendedSnapshot.Parameters.ValueUnit);
        Assert.Equal(plainSnapshot.Parameters.InterceptAtCenter, extendedSnapshot.Parameters.InterceptAtCenter);
        Assert.Equal(plainSnapshot.Parameters.LinearTrendSlopePerSample, extendedSnapshot.Parameters.LinearTrendSlopePerSample);
        Assert.Equal(plainSnapshot.Parameters.Harmonics.Length, extendedSnapshot.Parameters.Harmonics.Length);
        for (var index = 0; index < plainSnapshot.Parameters.Harmonics.Length; index++)
        {
            var plainComponent = plainSnapshot.Parameters.Harmonics[index];
            var extendedComponent = extendedSnapshot.Parameters.Harmonics[index];
            Assert.Equal(BitConverter.DoubleToInt64Bits(plainComponent.FrequencyCyclesPerSample), BitConverter.DoubleToInt64Bits(extendedComponent.FrequencyCyclesPerSample));
            Assert.Equal(BitConverter.DoubleToInt64Bits(plainComponent.CosineCoefficient), BitConverter.DoubleToInt64Bits(extendedComponent.CosineCoefficient));
            Assert.Equal(BitConverter.DoubleToInt64Bits(plainComponent.SineCoefficient), BitConverter.DoubleToInt64Bits(extendedComponent.SineCoefficient));
        }

        var plainProvenance = Assert.IsType<HarmonicFitProvenance>(plainSnapshot.FitProvenance);
        var extendedProvenance = Assert.IsType<HarmonicFitProvenance>(extendedSnapshot.FitProvenance);
        Assert.Equal(plainProvenance.AlgorithmDescriptor, extendedProvenance.AlgorithmDescriptor);
        Assert.Equal(plainProvenance.SampleCount, extendedProvenance.SampleCount);
        Assert.Equal(plainProvenance.SampleInterval, extendedProvenance.SampleInterval);
        Assert.Equal(plainProvenance.SampleIntervalUnit, extendedProvenance.SampleIntervalUnit);
        Assert.Equal(plainProvenance.CenterSampleIndex, extendedProvenance.CenterSampleIndex);
        Assert.Equal(plainProvenance.ParameterCount, extendedProvenance.ParameterCount);
        Assert.Equal(plainProvenance.NumericalRank, extendedProvenance.NumericalRank);
        Assert.Equal(plainProvenance.RankTolerance, extendedProvenance.RankTolerance);
        Assert.Equal(plainProvenance.ConditionNumber, extendedProvenance.ConditionNumber);
        Assert.Equal(plainProvenance.IllConditioningPolicy, extendedProvenance.IllConditioningPolicy);
        Assert.Equal(plainProvenance.SolverName, extendedProvenance.SolverName);
        Assert.Equal(plainProvenance.SolverVersion, extendedProvenance.SolverVersion);
        Assert.Equal(plainProvenance.Warnings.Length, extendedProvenance.Warnings.Length);
        Assert.True(carrier.ParameterCount == plainProvenance.ParameterCount,
            "the extended carrier must agree with the portable provenance parameter count");
        Assert.True(carrier.SampleCount == plainProvenance.SampleCount,
            "the extended carrier must agree with the portable provenance sample count");
    }

    private static HarmonicFitOptions Options(
        double[] frequencies,
        bool includeLinearTrend = false,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject,
        HarmonicSingularValueRetention retention = HarmonicSingularValueRetention.None)
    {
        return new(frequencies, includeLinearTrend, illConditioningPolicy, retention);
    }

    private static NumericContext Context(int maxIterations = 100000, int maxMemoryMegabytes = 16)
    {
        return new(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, TimeSpan.FromSeconds(30)));
    }

    private static ImmutableArray<double> RetainedSingularValues(HarmonicFitAttempt attempt)
    {
        if (attempt.Outcome == HarmonicFitOutcome.Rejected)
        {
            return FailureDiagnosticsOf(attempt).SingularValues;
        }

        return SolverDiagnosticsOf(AttemptFitOf(attempt)).SingularValues;
    }

    private static double MaximumSingularValueOf(HarmonicFitAttempt attempt)
    {
        return MaxOf(RetainedSingularValues(attempt));
    }

    private static double MinimumSingularValueOf(HarmonicFitAttempt attempt)
    {
        return MinOf(RetainedSingularValues(attempt));
    }

    private static double RankToleranceOf(HarmonicFitAttempt attempt)
    {
        if (attempt.Outcome == HarmonicFitOutcome.Rejected)
        {
            return FailureDiagnosticsOf(attempt).RankTolerance;
        }

        return AttemptFitOf(attempt).Diagnostics.RankTolerance;
    }

    private static double ConditionNumberOf(HarmonicFitAttempt attempt)
    {
        if (attempt.Outcome == HarmonicFitOutcome.Rejected)
        {
            return FailureDiagnosticsOf(attempt).ConditionNumber;
        }

        return AttemptFitOf(attempt).Diagnostics.ConditionNumber;
    }

    private static HarmonicSolverDiagnostics SolverDiagnosticsOf(HarmonicFitResult fit)
    {
        return Assert.IsType<HarmonicSolverDiagnostics>(fit.SolverDiagnostics);
    }

    private static HarmonicFitFailureDiagnostics FailureDiagnosticsOf(HarmonicFitAttempt attempt)
    {
        return Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
    }

    private static string FailureMessageOf(HarmonicFitAttempt attempt)
    {
        return Assert.IsType<string>(attempt.FailureMessage);
    }

    private static HarmonicFitResult AttemptFitOf(HarmonicFitAttempt attempt)
    {
        return Assert.IsType<HarmonicFitResult>(attempt.Fit.Value);
    }

    private static double[] CreateTone(int sampleCount, double frequency, double amplitude, double phase, double offset)
    {
        var values = new double[sampleCount];
        var centre = (sampleCount - 1) / 2d;
        for (var index = 0; index < sampleCount; index++)
        {
            values[index] = offset + (amplitude * Math.Cos((2d * Math.PI * frequency * (index - centre)) + phase));
        }

        return values;
    }

    private static (SampledSeries Input, double FirstFrequency, double SecondFrequency) CreateCloseFrequencySeries(
        double separation,
        double observationScale)
    {
        const int sampleCount = 128;
        var firstFrequency = 8d / sampleCount;
        var secondFrequency = firstFrequency + separation;
        var first = CreateTone(sampleCount, firstFrequency, observationScale, 0.23, 0);
        var second = CreateTone(sampleCount, secondFrequency, 0.8 * observationScale, -0.41, 0);
        var values = new double[sampleCount];
        for (var index = 0; index < sampleCount; index++)
        {
            values[index] = first[index] + second[index];
        }

        return (SeriesFactory.CreateUniformSeries(values), firstFrequency, secondFrequency);
    }

    private static double MaxOf(ImmutableArray<double> values)
    {
        var maximum = double.NegativeInfinity;
        foreach (var value in values)
        {
            if (value > maximum)
            {
                maximum = value;
            }
        }

        return maximum;
    }

    private static double MinOf(ImmutableArray<double> values)
    {
        var minimum = double.PositiveInfinity;
        foreach (var value in values)
        {
            if (value < minimum)
            {
                minimum = value;
            }
        }

        return minimum;
    }

    private static bool AllSingularValuesFiniteAndNonNegative(ImmutableArray<double> values)
    {
        foreach (var value in values)
        {
            if (!double.IsFinite(value) || value < 0d)
            {
                return false;
            }
        }

        return true;
    }

    private static int CountAboveThreshold(ImmutableArray<double> values, double threshold)
    {
        var count = 0;
        foreach (var value in values)
        {
            if (value > threshold)
            {
                count++;
            }
        }

        return count;
    }

    // The warning message quotes the condition number using the production
    // formatting convention, whose exact digit layout is not part of the public
    // contract. Comparing rendered strings would couple the assertion to that
    // convention (and to a platform-specific value), so the numeric tokens are
    // parsed out of the message and compared instead.
    private static bool MessageQuotesNumber(string message, double value)
    {
        // The message renders the value to full double precision, so a faithful
        // quotation agrees far better than one part in 10^15. This allowance
        // covers the rendering of the last digit only; it is not a fitting
        // tolerance.
        const double quotationTolerance = 1e-15;
        var index = 0;
        while (index < message.Length)
        {
            if (!IsDigit(message[index]))
            {
                index++;
                continue;
            }

            var start = index;
            while (index < message.Length
                && (IsDigit(message[index])
                    || message[index] == '.'
                    || message[index] == 'e'
                    || message[index] == 'E'
                    || ((message[index] == '+' || message[index] == '-')
                        && (message[index - 1] == 'e' || message[index - 1] == 'E'))))
            {
                index++;
            }

            var token = message.Substring(start, index - start);
            if (double.TryParse(token, out var parsed) && RelativeDifference(parsed, value) <= quotationTolerance)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDigit(char character)
    {
        return character >= '0' && character <= '9';
    }

    // Relative comparison so the check does not depend on the magnitude of the
    // value that happens to be quoted in the message.
    private static double RelativeDifference(double observed, double expected)
    {
        if (expected == 0d)
        {
            return Math.Abs(observed);
        }

        return Math.Abs(observed - expected) / Math.Abs(expected);
    }

    // Order-independent comparison against an independent reference multiset:
    // TensorSpace never sorts the provider vector, so no fixture may depend on
    // the provider's ascending or descending order.
    private static bool MultisetMatches(ImmutableArray<double> observed, double[] references, double tolerance)
    {
        if (observed.Length != references.Length)
        {
            return false;
        }

        var consumed = new bool[observed.Length];
        for (var referenceIndex = 0; referenceIndex < references.Length; referenceIndex++)
        {
            var matched = false;
            for (var index = 0; index < observed.Length; index++)
            {
                if (!consumed[index] && Math.Abs(observed[index] - references[referenceIndex]) <= tolerance)
                {
                    consumed[index] = true;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                return false;
            }
        }

        return true;
    }
}
