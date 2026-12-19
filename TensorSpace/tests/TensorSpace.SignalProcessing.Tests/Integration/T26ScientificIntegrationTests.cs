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
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Tests.Analysis;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Integration;

// T2.6.3 scientific integration scenarios A-F (T2.6-TEST-PLAN.md section 3).
//
// These fixtures exercise the completed T2.6 capabilities together through the
// public APIs only. They reuse the accepted T2.6.1 and T2.6.2 fixtures and
// references rather than restating them: the S1-S8 design fixtures, the G1-G12
// goodness-of-fit fixtures, the F88 verification matrix and the F90 exact-rational
// arithmetic fixture all stay in their own files and stay green. Every expected
// double here is either an exact-rational BigInteger reference (bitwise, no
// tolerance) or an analytic closed form compared inside the predeclared
// T2.6-NUMERICAL-SPEC.md section 5 tolerance, which is never widened. The
// reproducible reference generator is TensorSpace/scripts/t2-6-3-scenario-references.py
// with its raw output TensorSpace/scripts/t2-6-3-scenario-references-output.txt.
public sealed class T26ScientificIntegrationTests
{
    private readonly HarmonicRegressor _regressor = new();
    private readonly FitQualityAnalyzer _qualityAnalyzer = new();
    private readonly ResidualDescriber _describer = new();
    private readonly HarmonicModelEvaluator _evaluator = new();

    // binary64 machine epsilon, exactly 2^-52.
    private const double MachineEpsilon = 2.2204460492503131e-16;

    // 1 / sqrt(epsilon) = 2^26 exactly; the accepted ill-conditioning threshold.
    private const double IllConditioningThreshold = 67108864d;

    // Accepted relative tolerance for a derived condition number.
    private const double ConditionRelativeTolerance = 9.094967017729283e-7;

    // T2.6-NUMERICAL-SPEC.md section 5, general rule 2^-44 * sigma_max for N <= 128.
    private const double SingularValueTolerance = 5.6843418860808015e-14;

    // Scenario A fixture: N = 64, frequencies {1/16, 1/32}, no trend, p = 5.
    private const int SampleCount = 64;
    private const double FirstFrequency = 1d / 16d;
    private const double SecondFrequency = 1d / 32d;
    private const int ParameterCount = 5;

    private static readonly FitQualityOptions _identityAll =
        new(FitQualitySelection.All, SourceVerificationMode.ReferenceIdentity);
    private static readonly FitQualityOptions _predicateAll =
        new(FitQualitySelection.All, SourceVerificationMode.ConsistencyPredicate);
    private static readonly FitQualityOptions _predicateNone =
        new(FitQualitySelection.None, SourceVerificationMode.ConsistencyPredicate);

    private static NumericContext Context(int maxIterations = 200_000)
    {
        return new(budget: new NumericBudget(maxIterations, 16, TimeSpan.FromSeconds(30)));
    }

    private static HarmonicFitOptions Options(
        bool retainSourceSeries = false,
        HarmonicSingularValueRetention retention = HarmonicSingularValueRetention.None,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject)
    {
        return new(
            [FirstFrequency, SecondFrequency],
            includeLinearTrend: false,
            illConditioningPolicy,
            retention,
            retainSourceSeries);
    }

    // The fixture observations are an exact sum of two harmonic components about a
    // known offset, evaluated in the accepted production centring t = j - (N-1)/2.
    private static SampledSeries CreateKnownToneSeries()
    {
        double[] values = new double[SampleCount];
        double centre = (SampleCount - 1) / 2d;
        for (int index = 0; index < SampleCount; index++)
        {
            double t = index - centre;
            values[index] = 0.75
                + (2.5 * Math.Cos((2d * Math.PI * FirstFrequency * t) + 0.4))
                + (1.25 * Math.Cos((2d * Math.PI * SecondFrequency * t) - 0.9));
        }

        return SeriesFactory.CreateUniformSeries(values, 1, "sample", "volts");
    }

    private static int CountAboveThreshold(ImmutableArray<double> values, double threshold)
    {
        int count = 0;
        foreach (double value in values)
        {
            if (value > threshold)
            {
                count++;
            }
        }

        return count;
    }

    private static bool AllWithinUnitBand(ImmutableArray<double> values, double tolerance)
    {
        foreach (double value in values)
        {
            if (Math.Abs(value - 1d) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AnyOutsideUnitBand(ImmutableArray<double> values, double tolerance)
    {
        foreach (double value in values)
        {
            if (Math.Abs(value - 1d) > tolerance)
            {
                return true;
            }
        }

        return false;
    }

    // Multiset comparison of an unsorted provider-order observation against a sorted
    // independent reference, using the caller-supplied absolute band.
    private static bool MultisetWithinReference(ImmutableArray<double> observed, double[] reference, double tolerance)
    {
        if (observed.Length != reference.Length)
        {
            return false;
        }

        double[] left = new double[observed.Length];
        double[] right = new double[reference.Length];
        for (int index = 0; index < observed.Length; index++)
        {
            left[index] = observed[index];
            right[index] = reference[index];
        }

        SortAscending(left);
        SortAscending(right);
        for (int index = 0; index < left.Length; index++)
        {
            if (Math.Abs(left[index] - right[index]) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    private static void SortAscending(double[] values)
    {
        for (int index = 1; index < values.Length; index++)
        {
            double key = values[index];
            int shift = index - 1;
            while (shift >= 0 && values[shift] > key)
            {
                values[shift + 1] = values[shift];
                shift--;
            }

            values[shift + 1] = key;
        }
    }

    private static double MaximumOf(ImmutableArray<double> values)
    {
        double maximum = double.NegativeInfinity;
        foreach (double value in values)
        {
            maximum = Math.Max(maximum, value);
        }

        return maximum;
    }

    private static double MinimumOf(ImmutableArray<double> values)
    {
        double minimum = double.PositiveInfinity;
        foreach (double value in values)
        {
            minimum = Math.Min(minimum, value);
        }

        return minimum;
    }

    // Exact-rational references over the accepted BigInteger converters. Units are
    // the exact integer scaling of every binary64 value, so a sum of units squared
    // has scale 2^2148 and a sum of units 2^1074.
    private static BigInteger ToUnits(double value)
    {
        ulong bits = (ulong)BitConverter.DoubleToInt64Bits(value);
        ulong exponent = (bits >> 52) & 0x7ff;
        ulong significand = bits & ((1UL << 52) - 1);
        if (exponent == 0x7ff)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        BigInteger units = exponent == 0
            ? (BigInteger)significand
            : (BigInteger)(significand | (1UL << 52)) << ((int)exponent - 1);
        return (bits >> 63) == 0 ? units : -units;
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

    private static BigInteger CentralNumerator(SampledSeries source)
    {
        BigInteger sum = BigInteger.Zero;
        BigInteger squares = BigInteger.Zero;
        for (int index = 0; index < source.Count; index++)
        {
            BigInteger units = ToUnits(source[index]);
            sum += units;
            squares += units * units;
        }

        return ((BigInteger)source.Count * squares) - (sum * sum);
    }

    private static BigInteger ResidualSquareSum(SampledSeries residuals)
    {
        BigInteger squares = BigInteger.Zero;
        for (int index = 0; index < residuals.Count; index++)
        {
            BigInteger units = ToUnits(residuals[index]);
            squares += units * units;
        }

        return squares;
    }

    private static BigInteger AbsoluteUnitSum(SampledSeries series)
    {
        BigInteger total = BigInteger.Zero;
        for (int index = 0; index < series.Count; index++)
        {
            total += BigInteger.Abs(ToUnits(series[index]));
        }

        return total;
    }

    // Scenario A: successful harmonic fitting against the analytic closed form.
    // The raw design Gram matrix of this fixture is diag(64, 32, 32, 32, 32): 64 is
    // a multiple of both period lengths, so the trigonometric addition theorems make
    // every distinct column pair orthogonal and every column norm 8 or 4*sqrt(2). The
    // column-normalized design is therefore orthonormal, every singular value is
    // mathematically 1, kappa is 1 and the numerical rank is p = 5. The reference
    // generator confirms that claim at 60 significant digits through two independent
    // routes and prints the trace identity sum(sigma_i^2) = p = 5.
    [Fact]
    public void ScenarioA_KnownTwoToneFitPublishesFullRankAndOrthonormalDesignReferences()
    {
        SampledSeries observations = CreateKnownToneSeries();
        NumericResult<HarmonicFitResult> fit = _regressor.Fit(
            observations,
            Options(retention: HarmonicSingularValueRetention.FullArray, retainSourceSeries: true),
            Context());

        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorCode + ": " + fit.ErrorMessage);
        HarmonicFitResult result = fit.Value;

        HarmonicSolverDiagnostics solver = Assert.IsType<HarmonicSolverDiagnostics>(result.SolverDiagnostics);
        Assert.Equal(HarmonicDesignConvention.ColumnNormalized, solver.DesignConvention);
        Assert.Equal(HarmonicSingularValueRetention.FullArray, solver.Retention);
        Assert.Equal(SampleCount, solver.SampleCount);
        Assert.Equal(ParameterCount, solver.ParameterCount);
        Assert.Equal(ParameterCount, solver.SingularValues.Length);

        double tolerance = SingularValueTolerance * solver.MaximumSingularValue;
        Assert.True(AllWithinUnitBand(solver.SingularValues, tolerance),
            "every retained singular value must sit inside the predeclared 2^-44 * sigma_max "
            + "band around the analytic closed-form value 1");
        Assert.True(solver.MinimumSingularValue > 0d, "an orthonormal design has no zero singular value");
        Assert.Equal(MaximumOf(solver.SingularValues), solver.MaximumSingularValue);
        Assert.Equal(MinimumOf(solver.SingularValues), solver.MinimumSingularValue);

        Assert.Equal(ParameterCount, result.Diagnostics.NumericalRank);
        Assert.Equal(ParameterCount, CountAboveThreshold(solver.SingularValues, result.Diagnostics.RankTolerance));
        Assert.Equal(
            Math.Max(SampleCount, ParameterCount) * MachineEpsilon * solver.MaximumSingularValue,
            result.Diagnostics.RankTolerance);
        Assert.Equal(solver.MaximumSingularValue / solver.MinimumSingularValue, result.Diagnostics.ConditionNumber);
        Assert.True(result.Diagnostics.ConditionNumber >= 1d, "a condition number is never below one");
        Assert.True(
            result.Diagnostics.ConditionNumber <= 1d + (2d * tolerance),
            "the published condition number must stay inside the band implied by the singular-value references");
        Assert.True(result.Diagnostics.ConditionNumber < IllConditioningThreshold,
            "an orthonormal design must stay far below the ill-conditioning threshold");
        Assert.Empty(result.Diagnostics.Warnings);

        Assert.Equal(SampleCount - ParameterCount, result.ResidualDegreesOfFreedom);
        Assert.Equal(2, result.Components.Length);
        Assert.Equal(FirstFrequency, result.Components[0].FrequencyCyclesPerSample);
        Assert.Equal(SecondFrequency, result.Components[1].FrequencyCyclesPerSample);

        // The published residual series is exactly the definition input - reconstructed,
        // evaluated in binary64 at the same sample, with no tolerance.
        for (int index = 0; index < SampleCount; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(observations[index] - result.ReconstructedSeries[index]),
                BitConverter.DoubleToInt64Bits(result.ResidualSeries[index]));
        }
    }

    // Scenario A companion: the extended entry point wraps the same shared fit, so
    // Extrema retention publishes the same scalars and no retained array.
    [Fact]
    public void ScenarioA_AttemptPublishesTheSameFitAsTheLegacyEntryPoint()
    {
        SampledSeries observations = CreateKnownToneSeries();
        HarmonicFitAttempt attempt = _regressor.Attempt(
            observations,
            Options(retention: HarmonicSingularValueRetention.Extrema, retainSourceSeries: true),
            Context());

        Assert.Equal(HarmonicFitOutcome.Succeeded, attempt.Outcome);
        Assert.True(attempt.Fit.IsSuccess);
        Assert.True(attempt.FailureStage is null, "a succeeded attempt carries no failure stage");
        Assert.True(attempt.Diagnostics is null, "a succeeded attempt carries no failure diagnostics");

        HarmonicFitResult result = attempt.Fit.Value;
        HarmonicSolverDiagnostics solver = Assert.IsType<HarmonicSolverDiagnostics>(result.SolverDiagnostics);
        Assert.Equal(HarmonicSingularValueRetention.Extrema, solver.Retention);
        Assert.Empty(solver.SingularValues);
        Assert.True(solver.MaximumSingularValue >= solver.MinimumSingularValue,
            "the retained extrema must be ordered");
        Assert.Equal(ParameterCount, result.Diagnostics.NumericalRank);
        Assert.Equal(
            Math.Max(SampleCount, ParameterCount) * MachineEpsilon * solver.MaximumSingularValue,
            result.Diagnostics.RankTolerance);
        Assert.Equal(solver.MaximumSingularValue / solver.MinimumSingularValue, result.Diagnostics.ConditionNumber);
        Assert.True(result.Diagnostics.ConditionNumber < IllConditioningThreshold);
        Assert.Empty(attempt.Warnings);
    }

    // Scenario C: goodness of fit of the Scenario A fixture against independent exact-rational
    // references. The fixture is near-exact, so the exact deficit N*B of the R-squared numerator
    // C - N*B is tiny relative to C (SSE/SST is about 3.2e-31): the numerator itself is positive
    // and essentially equal to C, and the single correctly rounded rational (C - N*B)/C is
    // therefore exactly one. This is the accepted near-exact rounding case (the F90 arithmetic
    // fixture is the exact counterpart), not a clamped one.
    [Fact]
    public void ScenarioC_GoodnessOfFitMatchesIndependentExactRationalReferencesBitwise()
    {
        SampledSeries observations = CreateKnownToneSeries();
        HarmonicFitResult fit = _regressor.Fit(
            observations,
            Options(retainSourceSeries: true),
            Context()).Value;

        BigInteger central = CentralNumerator(observations);
        BigInteger residualSquares = ResidualSquareSum(fit.ResidualSeries);
        BigInteger count = (BigInteger)SampleCount;
        Assert.True(central > BigInteger.Zero, "the observations must be nonconstant");
        Assert.True(count * residualSquares < central, "the exact residual energy must stay below SST");
        Assert.True(central - (count * residualSquares) > BigInteger.Zero,
            "the exact R-squared numerator must be positive for a near-exact fit");

        NumericResult<FitQualityResult> quality = _qualityAnalyzer.Analyze(
            observations,
            fit,
            _identityAll,
            Context());
        Assert.True(quality.IsSuccess, quality.IsSuccess ? string.Empty : quality.ErrorCode + ": " + quality.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.VerifiedByReferenceIdentity, quality.Value.SourceVerification);
        Assert.Equal(AnalysisMetricState.Available, quality.Value.TotalSumOfSquares.State);
        Assert.Equal(
            RoundReal(central, (BigInteger)SampleCount, 2_148),
            BitConverter.DoubleToInt64Bits(quality.Value.TotalSumOfSquares.Value));
        Assert.Equal(
            RoundReal(central - (count * residualSquares), central, 0),
            BitConverter.DoubleToInt64Bits(quality.Value.CoefficientOfDetermination.Value));
        Assert.Equal(0x3ff0_0000_0000_0000L,
            BitConverter.DoubleToInt64Bits(quality.Value.CoefficientOfDetermination.Value));
        Assert.Empty(quality.Warnings);

        NumericResult<ResidualDescription> description = _describer.Describe(
            fit,
            new ResidualDescriptionOptions(
                new(DescriptiveStatisticSelection.RootMeanSquare
                    | DescriptiveStatisticSelection.MeanAbsoluteValue),
                includeEnergy: true),
            Context());
        Assert.True(description.IsSuccess, description.IsSuccess ? string.Empty : description.ErrorCode + ": " + description.ErrorMessage);
        Assert.True(description.Value.Diagnostics.IsFromHarmonicFit,
            "the residual description must know it describes a harmonic fit");
        Assert.Equal(
            RoundReal(residualSquares, BigInteger.One, 2_148),
            BitConverter.DoubleToInt64Bits(description.Value.Energy.Value));
        Assert.Equal(
            RoundReal(AbsoluteUnitSum(fit.ResidualSeries), (BigInteger)SampleCount, 1_074),
            BitConverter.DoubleToInt64Bits(description.Value.Statistics.MeanAbsoluteValue.Value));

        // The population RMS of the residual vector is sqrt(B / (N * 2^2148)) where B is
        // the exact sum of squared residual units; the accepted square-root converter
        // already carries the 2^2148 unit scale, so no rebasing is required.
        Assert.Equal(
            StatisticsExactReference.RoundSquareRootRatio(residualSquares, (ulong)SampleCount),
            BitConverter.DoubleToInt64Bits(description.Value.Statistics.RootMeanSquare.Value));

        // The accepted contract: the fit's own residual RMS is the population RMS of
        // the residual vector, so the independently selected ResidualDescriber surface
        // must publish the identical value, and ResidualDegreesOfFreedom is a separate
        // informational count rather than a divisor of this RMS.
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(fit.ResidualRootMeanSquare),
            BitConverter.DoubleToInt64Bits(description.Value.Statistics.RootMeanSquare.Value));
        Assert.Equal(SampleCount - ParameterCount, fit.ResidualDegreesOfFreedom);
    }

    // Scenario B: the accepted rank-deficient design (the S5 fixture) rejects through
    // both entry points. The ordinary Fit publishes no fabricated fit, and the
    // rejection carries its machine-readable diagnostic payload.
    [Fact]
    public void ScenarioB_RankDeficientDesignRejectsThroughBothEntryPointsWithDiagnostics()
    {
        const int deficientSampleCount = 2048;
        const double firstFrequency = 0.1;
        double secondFrequency = Math.BitIncrement(firstFrequency);
        double[] values = new double[deficientSampleCount];
        double centre = (deficientSampleCount - 1) / 2d;
        for (int index = 0; index < deficientSampleCount; index++)
        {
            values[index] = Math.Cos((2d * Math.PI * firstFrequency * (index - centre)) + 0d);
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        HarmonicFitOptions options = new(
            [firstFrequency, secondFrequency],
            includeLinearTrend: false,
            IllConditioningPolicy.Reject,
            HarmonicSingularValueRetention.FullArray,
            retainSourceSeries: false);
        NumericContext budget = Context(maxIterations: 1_000_000);

        NumericResult<HarmonicFitResult> ordinary = _regressor.Fit(input, options, budget);
        Assert.False(ordinary.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, ordinary.ErrorCode);
        // A failed NumericResult exposes no value accessor at all, so a rejection
        // cannot publish a fabricated fit.

        HarmonicFitAttempt attempt = _regressor.Attempt(input, options, budget);
        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.False(attempt.Fit.IsSuccess);
        Assert.Equal(HarmonicFitErrorCodes.RankDeficient, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.RankRejection, attempt.FailureStage);

        HarmonicFitFailureDiagnostics diagnostics = Assert.IsType<HarmonicFitFailureDiagnostics>(attempt.Diagnostics);
        Assert.True(diagnostics.NumericalRank < 5 && diagnostics.NumericalRank > 0,
            "the published numerical rank must be deficient but non-zero");
        Assert.Equal(5, diagnostics.SingularValues.Length);
        Assert.Equal(
            diagnostics.NumericalRank,
            CountAboveThreshold(diagnostics.SingularValues, diagnostics.RankTolerance));
        Assert.True(diagnostics.MinimumSingularValue <= diagnostics.RankTolerance,
            "the smallest singular value must not exceed the rank tolerance for this rejection");
        Assert.False(diagnostics.ConditionNumberAvailable,
            "rank rejection must not mark a condition number available");
        Assert.Equal(0d, diagnostics.ConditionNumber);
    }

    // Scenario B: the accepted ill-conditioned-but-full-rank design (the S6 fixture)
    // rejects under the default policy with an available condition number, and the
    // same design succeeds under AllowWithWarning with the accepted warning code.
    [Fact]
    public void ScenarioB_IllConditionedDesignRejectsAndAllowWithWarningSucceeds()
    {
        const int closeSampleCount = 128;
        const double firstFrequency = 8d / closeSampleCount;
        const double secondFrequency = firstFrequency + 1e-11;
        double centre = (closeSampleCount - 1) / 2d;
        double[] values = new double[closeSampleCount];
        for (int index = 0; index < closeSampleCount; index++)
        {
            double t = index - centre;
            values[index] = (1d * Math.Cos((2d * Math.PI * firstFrequency * t) + 0.23))
                + (0.8d * Math.Cos((2d * Math.PI * secondFrequency * t) - 0.41));
        }

        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        HarmonicFitAttempt rejected = _regressor.Attempt(
            input,
            new([firstFrequency, secondFrequency], false, IllConditioningPolicy.Reject, HarmonicSingularValueRetention.Extrema),
            Context());
        Assert.Equal(HarmonicFitOutcome.Rejected, rejected.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.IllConditioned, rejected.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.ConditionRejection, rejected.FailureStage);
        HarmonicFitFailureDiagnostics rejection = Assert.IsType<HarmonicFitFailureDiagnostics>(rejected.Diagnostics);
        Assert.True(rejection.ConditionNumberAvailable, "condition rejection must mark the condition number available");
        Assert.True(double.IsFinite(rejection.ConditionNumber), "the published condition number must be finite");
        Assert.True(rejection.ConditionNumber > IllConditioningThreshold,
            "the published condition number must exceed the threshold for this rejection");
        Assert.Equal(5, rejection.NumericalRank);
        Assert.Empty(rejection.SingularValues);
        Assert.True(rejection.MinimumSingularValue > 0d, "a full-rank design has a positive minimum singular value");

        HarmonicFitAttempt allowed = _regressor.Attempt(
            input,
            new([firstFrequency, secondFrequency], false, IllConditioningPolicy.AllowWithWarning, HarmonicSingularValueRetention.Extrema),
            Context());
        Assert.Equal(HarmonicFitOutcome.Succeeded, allowed.Outcome);
        Assert.True(allowed.Fit.IsSuccess);
        HarmonicSolverDiagnostics solver = Assert.IsType<HarmonicSolverDiagnostics>(allowed.Fit.Value.SolverDiagnostics);
        Assert.Single(allowed.Warnings);
        Assert.Equal(HarmonicFitErrorCodes.IllConditioned, allowed.Warnings[0].Code);
        Assert.Equal(5, allowed.Fit.Value.Diagnostics.NumericalRank);
        Assert.Equal(
            solver.MaximumSingularValue / solver.MinimumSingularValue,
            allowed.Fit.Value.Diagnostics.ConditionNumber);
    }

    // Scenario B: an execution-control rejection never carries a diagnostic payload, so
    // the accepted stage-dependent availability contract holds for the integration
    // fixture as well (F76, F82).
    [Fact]
    public void ScenarioB_CancellationAtPublicationSuppressesRejectedAttemptDiagnostics()
    {
        const int closeSampleCount = 128;
        const double firstFrequency = 8d / closeSampleCount;
        const double secondFrequency = firstFrequency + 1e-11;
        double centre = (closeSampleCount - 1) / 2d;
        double[] values = new double[closeSampleCount];
        for (int index = 0; index < closeSampleCount; index++)
        {
            double t = index - centre;
            values[index] = (1d * Math.Cos((2d * Math.PI * firstFrequency * t) + 0.23))
                + (0.8d * Math.Cos((2d * Math.PI * secondFrequency * t) - 0.41));
        }

        using CancellationTokenSource cancellation = new();
        HarmonicRegressor regressor = new(phase =>
        {
            if (phase == "SVD completion")
            {
                cancellation.Cancel();
            }

            return TimeSpan.Zero;
        });

        HarmonicFitAttempt attempt = regressor.Attempt(
            SeriesFactory.CreateUniformSeries(values),
            new([firstFrequency, secondFrequency], false, IllConditioningPolicy.Reject, HarmonicSingularValueRetention.Extrema),
            new NumericContext(
                budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(10)),
                cancellationToken: cancellation.Token));

        Assert.Equal(HarmonicFitOutcome.Rejected, attempt.Outcome);
        Assert.Equal(HarmonicFitErrorCodes.CancellationRequested, attempt.FailureCode);
        Assert.Equal(HarmonicFitFailureStage.Cancellation, attempt.FailureStage);
        Assert.True(attempt.Diagnostics is null,
            "a publication checkpoint that cancels an ordinary rejection publishes no diagnostics");
    }

    // Scenario D: source-reference retention stores a pointer to the actual immutable
    // instance the fit consumed, and the reference-identity tier verifies it. The
    // residual-consistency tier reports consistency without ever claiming identity.
    [Fact]
    public void ScenarioD_RetainedSourceIsTheConsumedInstanceAndIdentityTierVerifiesIt()
    {
        SampledSeries observations = CreateKnownToneSeries();
        HarmonicFitResult fit = _regressor.Fit(
            observations,
            Options(retainSourceSeries: true),
            Context()).Value;

        Assert.Same(observations, Assert.IsType<SampledSeries>(fit.SourceSeries));
        Assert.True(fit.Options.RetainSourceSeries, "the option selection must be visible on the result");

        NumericResult<FitQualityResult> verified = _qualityAnalyzer.Analyze(
            observations,
            fit,
            _identityAll,
            Context());
        Assert.True(verified.IsSuccess, verified.IsSuccess ? string.Empty : verified.ErrorCode + ": " + verified.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.VerifiedByReferenceIdentity, verified.Value.SourceVerification);
        Assert.Empty(verified.Warnings);

        NumericResult<FitQualityResult> consistent = _qualityAnalyzer.Analyze(
            observations,
            fit,
            _predicateAll,
            Context());
        Assert.True(consistent.IsSuccess, consistent.IsSuccess ? string.Empty : consistent.ErrorCode + ": " + consistent.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.ConsistentNotVerified, consistent.Value.SourceVerification);
        Assert.Contains(
            consistent.Warnings,
            warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified);
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(verified.Value.TotalSumOfSquares.Value),
            BitConverter.DoubleToInt64Bits(consistent.Value.TotalSumOfSquares.Value));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(verified.Value.CoefficientOfDetermination.Value),
            BitConverter.DoubleToInt64Bits(consistent.Value.CoefficientOfDetermination.Value));
    }

    // Scenario D: the accepted F88 verification matrix applied to the integration
    // fixture. Equal-content distinct instances fail hard under the identity tier,
    // incompatible metadata fails hard, and an empty selection reports a Rejected
    // verdict with no available source-dependent metric.
    [Fact]
    public void ScenarioD_F88VerificationMatrixHoldsForTheIntegrationFixture()
    {
        SampledSeries observations = CreateKnownToneSeries();
        HarmonicFitResult fit = _regressor.Fit(
            observations,
            Options(retainSourceSeries: true),
            Context()).Value;

        SampledSeries lookalike = CreateKnownToneSeries();
        Assert.True(lookalike != observations, "the lookalike must be a distinct instance");
        Assert.Equal(observations.Count, lookalike.Count);
        for (int index = 0; index < observations.Count; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(observations[index]),
                BitConverter.DoubleToInt64Bits(lookalike[index]));
        }

        NumericResult<FitQualityResult> identity = _qualityAnalyzer.Analyze(
            lookalike,
            fit,
            _identityAll,
            Context());
        Assert.False(identity.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, identity.ErrorCode);
        // A failed NumericResult exposes no value accessor at all, so a failed
        // reference identity cannot publish a carrier.

        SampledSeries mismatchedMetadata = SeriesFactory.CreateUniformSeries(
            observations.Values.ToArray(),
            1,
            "sample",
            "millivolts");
        NumericResult<FitQualityResult> metadata = _qualityAnalyzer.Analyze(
            mismatchedMetadata,
            fit,
            _predicateAll,
            Context());
        Assert.False(metadata.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.SourceSeriesMismatch, metadata.ErrorCode);

        double[] perturbed = observations.Values.ToArray();
        perturbed[0] += 1d;
        SampledSeries inconsistent = SeriesFactory.CreateUniformSeries(perturbed, 1, "sample", "volts");
        NumericResult<FitQualityResult> rejected = _qualityAnalyzer.Analyze(
            inconsistent,
            fit,
            _predicateNone,
            Context());
        Assert.True(rejected.IsSuccess, rejected.IsSuccess ? string.Empty : rejected.ErrorCode + ": " + rejected.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.Rejected, rejected.Value.SourceVerification);
        Assert.Equal(AnalysisMetricState.NotRequested, rejected.Value.TotalSumOfSquares.State);
        Assert.Equal(AnalysisMetricState.NotRequested, rejected.Value.CoefficientOfDetermination.State);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, rejected.Value.TotalSumOfSquares.ReasonCode);
        Assert.Equal(AnalysisMetricReasonCodes.NotRequested, rejected.Value.CoefficientOfDetermination.ReasonCode);
        Assert.Empty(rejected.Warnings);
    }

    // Scenario E: a consumer selects identity, a trailing simple moving average,
    // harmonic fitting, goodness-of-fit analysis and residual description
    // independently. Alignment and transformation provenance are preserved, and the
    // source identity of a fit of a transformed series is that transformed series.
    [Fact]
    public void ScenarioE_IndependentTransformationCompositionPreservesAlignmentAndProvenance()
    {
        SampledSeries observations = CreateKnownToneSeries();

        NumericResult<SmoothingResult> identity = new IdentitySmoother().Smooth(observations, new NumericContext());
        Assert.True(identity.IsSuccess, identity.IsSuccess ? string.Empty : identity.ErrorCode + ": " + identity.ErrorMessage);
        Assert.Equal(SampleCount, identity.Value.SmoothedSeries.Count);
        Assert.Equal("input-sample", identity.Value.Diagnostics.EndpointAlignmentConvention);
        Assert.Equal(0, identity.Value.Diagnostics.WarmupSampleCount);
        Assert.Equal(0, identity.Value.Diagnostics.OutputToInputIndexOffset);
        Assert.Equal(0d, identity.Value.Diagnostics.TheoreticalGroupDelaySamples);
        Assert.Equal(observations.Values, identity.Value.SmoothedSeries.Values);

        // The trailing window consumes the identity stage's own output, so the chain is
        // an actual composition rather than two independent branches of one input.
        NumericResult<SmoothingResult> smoothed = new SimpleMovingAverageSmoother(
            new SimpleMovingAverageOptions(3)).Smooth(identity.Value.SmoothedSeries, new NumericContext());
        Assert.True(smoothed.IsSuccess, smoothed.IsSuccess ? string.Empty : smoothed.ErrorCode + ": " + smoothed.ErrorMessage);
        SampledSeries transformed = smoothed.Value.SmoothedSeries;
        SmoothingDiagnostics alignment = smoothed.Value.Diagnostics;
        Assert.Equal(SampleCount - 2, transformed.Count);
        Assert.Equal(SampleCount, alignment.InputSampleCount);
        Assert.Equal(SampleCount - 2, alignment.OutputSampleCount);
        Assert.Equal(3, alignment.WindowSize);
        Assert.Equal(2, alignment.WarmupSampleCount);
        Assert.Equal(2, alignment.OutputToInputIndexOffset);
        Assert.True(alignment.IsCausal, "a trailing window is causal");
        Assert.Equal(1d, alignment.TheoreticalGroupDelaySamples);
        Assert.Equal("trailing-window-endpoint", alignment.EndpointAlignmentConvention);
        Assert.Equal(1d, transformed.Axis.SampleInterval);
        Assert.Equal("sample", transformed.Axis.SampleIntervalUnit);
        Assert.Equal("volts", transformed.ValueUnit);

        HarmonicFitOptions options = new(
            [FirstFrequency, SecondFrequency],
            includeLinearTrend: false,
            IllConditioningPolicy.Reject,
            HarmonicSingularValueRetention.FullArray,
            retainSourceSeries: true);
        NumericResult<HarmonicFitResult> fit = _regressor.Fit(transformed, options, Context());
        Assert.True(fit.IsSuccess, fit.IsSuccess ? string.Empty : fit.ErrorCode + ": " + fit.ErrorMessage);
        HarmonicFitResult result = fit.Value;

        // Source identity refers to the actual transformed series, never the upstream
        // observations.
        Assert.Same(transformed, Assert.IsType<SampledSeries>(result.SourceSeries));
        Assert.NotSame(observations, result.SourceSeries);
        Assert.Equal(SampleCount - 2, result.Diagnostics.SampleCount);
        Assert.Equal((SampleCount - 3) / 2d, result.Diagnostics.CenterSampleIndex);
        Assert.Equal(ParameterCount, result.Diagnostics.NumericalRank);
        Assert.Equal(SampleCount - 2 - ParameterCount, result.ResidualDegreesOfFreedom);

        HarmonicSolverDiagnostics solver = Assert.IsType<HarmonicSolverDiagnostics>(result.SolverDiagnostics);
        Assert.Equal(ParameterCount, solver.SingularValues.Length);
        Assert.True(AnyOutsideUnitBand(solver.SingularValues, SingularValueTolerance * solver.MaximumSingularValue),
            "the transformed design is not orthonormal, so the analytic unit reference must not apply");

        // Independent reference for the transformed design: the reference generator's
        // scenario E design block reports the one-sided Jacobi and Gram eigensolver
        // routes agreeing to 3.2e-61, so the closed-form multiset is the reference and
        // the predeclared 2^-44 * sigma_max band applies.
        double[] expectedSingularValues = [
            0.94608678540337970d,
            0.99940136049616153d,
            1.0005982813489245d,
            1.0197766627065558d,
            1.0319764302948876d];
        Assert.True(MultisetWithinReference(
            solver.SingularValues,
            expectedSingularValues,
            SingularValueTolerance * solver.MaximumSingularValue),
            "the transformed design singular values must match the independent closed-form multiset");
        Assert.True(
            Math.Abs(result.Diagnostics.ConditionNumber - 1.0907841079873951d)
            <= ConditionRelativeTolerance * 1.0907841079873951d,
            "the published condition number must match the independent reference 1.0907841079873951");
        Assert.Equal(MaximumOf(solver.SingularValues), solver.MaximumSingularValue);
        Assert.Equal(MinimumOf(solver.SingularValues), solver.MinimumSingularValue);
        Assert.Equal(solver.MaximumSingularValue / solver.MinimumSingularValue, result.Diagnostics.ConditionNumber);
        Assert.True(result.Diagnostics.ConditionNumber < IllConditioningThreshold,
            "the transformed design must remain inside the accepted conditioning bound");

        NumericResult<FitQualityResult> quality = _qualityAnalyzer.Analyze(
            transformed,
            result,
            _identityAll,
            Context());
        Assert.True(quality.IsSuccess, quality.IsSuccess ? string.Empty : quality.ErrorCode + ": " + quality.ErrorMessage);
        Assert.Equal(SourceVerificationVerdict.VerifiedByReferenceIdentity, quality.Value.SourceVerification);
        BigInteger central = CentralNumerator(transformed);
        BigInteger residualSquares = ResidualSquareSum(result.ResidualSeries);
        BigInteger count = (BigInteger)(SampleCount - 2);
        Assert.Equal(
            RoundReal(central, (BigInteger)(SampleCount - 2), 2_148),
            BitConverter.DoubleToInt64Bits(quality.Value.TotalSumOfSquares.Value));
        Assert.Equal(
            RoundReal(central - (count * residualSquares), central, 0),
            BitConverter.DoubleToInt64Bits(quality.Value.CoefficientOfDetermination.Value));
        Assert.Equal(0x3ff0_0000_0000_0000L,
            BitConverter.DoubleToInt64Bits(quality.Value.CoefficientOfDetermination.Value));
        Assert.True(quality.Value.CoefficientOfDetermination.Value <= 1d,
            "a trailing window maps every tone at frequency f to a tone at the same frequency, "
            + "so the smoothed fixture stays inside the fitted span and R-squared rounds to one");

        NumericResult<ResidualDescription> description = _describer.Describe(
            result,
            new ResidualDescriptionOptions(DescriptiveStatisticsOptions.All, includeEnergy: true),
            Context());
        Assert.True(description.IsSuccess, description.IsSuccess ? string.Empty : description.ErrorCode + ": " + description.ErrorMessage);
        Assert.Equal(
            RoundReal(residualSquares, BigInteger.One, 2_148),
            BitConverter.DoubleToInt64Bits(description.Value.Energy.Value));
        Assert.Equal(SampleCount - 2, description.Value.Diagnostics.ObservationCount);
        Assert.Equal("volts", description.Value.Diagnostics.ValueUnit);
        Assert.Equal("volts^2", description.Value.Diagnostics.EnergyUnit);
    }

    // Scenario E companion: harmonic fitting stays available without any smoothing
    // step, so smoothing is never imposed as a prerequisite. The default selections
    // also stay disabled, which is the accepted legacy-compatibility contract.
    [Fact]
    public void ScenarioE_HarmonicFittingStaysAvailableWithoutSmoothing()
    {
        SampledSeries observations = CreateKnownToneSeries();
        NumericResult<HarmonicFitResult> direct = _regressor.Fit(observations, Options(), Context());

        Assert.True(direct.IsSuccess, direct.IsSuccess ? string.Empty : direct.ErrorCode + ": " + direct.ErrorMessage);
        Assert.True(direct.Value.SolverDiagnostics is null,
            "the default singular-value retention publishes no solver diagnostics carrier");
        Assert.True(direct.Value.SourceSeries is null,
            "source retention is disabled by default");
        Assert.Equal(ParameterCount, direct.Value.Diagnostics.NumericalRank);
        Assert.True(direct.Value.Diagnostics.ConditionNumber < IllConditioningThreshold);
    }

    // Scenario F: the portable snapshot payload is independent of the extended in-memory
    // solver diagnostics and of the retained source reference. Both snapshots must carry
    // bitwise-identical portable parameters and evaluate to bitwise-identical values.
    [Fact]
    public void ScenarioF_PortableModelStaysIndependentOfExtendedInMemoryDiagnostics()
    {
        SampledSeries observations = CreateKnownToneSeries();
        HarmonicFitResult extendedFit = _regressor.Fit(
            observations,
            Options(retention: HarmonicSingularValueRetention.FullArray, retainSourceSeries: true),
            Context()).Value;
        HarmonicFitResult legacyFit = _regressor.Fit(observations, Options(), Context()).Value;

        HarmonicModelSnapshot extendedModel = extendedFit.ToModelSnapshot();
        HarmonicModelSnapshot legacyModel = legacyFit.ToModelSnapshot();

        Assert.Equal(legacyModel.Parameters.TrainingSampleCount, extendedModel.Parameters.TrainingSampleCount);
        Assert.Equal(legacyModel.Parameters.CenterSampleIndex, extendedModel.Parameters.CenterSampleIndex);
        Assert.Equal(legacyModel.Parameters.SampleInterval, extendedModel.Parameters.SampleInterval);
        Assert.Equal(legacyModel.Parameters.SampleIntervalUnit, extendedModel.Parameters.SampleIntervalUnit);
        Assert.Equal(legacyModel.Parameters.ValueUnit, extendedModel.Parameters.ValueUnit);
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(legacyModel.Parameters.InterceptAtCenter),
            BitConverter.DoubleToInt64Bits(extendedModel.Parameters.InterceptAtCenter));
        Assert.True(extendedModel.Parameters.LinearTrendSlopePerSample is null,
            "a fit without a linear trend never smuggles a trend into the portable schema");
        Assert.Equal(2, extendedModel.Parameters.Harmonics.Length);
        for (int index = 0; index < extendedModel.Parameters.Harmonics.Length; index++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(legacyModel.Parameters.Harmonics[index].FrequencyCyclesPerSample),
                BitConverter.DoubleToInt64Bits(extendedModel.Parameters.Harmonics[index].FrequencyCyclesPerSample));
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(legacyModel.Parameters.Harmonics[index].CosineCoefficient),
                BitConverter.DoubleToInt64Bits(extendedModel.Parameters.Harmonics[index].CosineCoefficient));
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(legacyModel.Parameters.Harmonics[index].SineCoefficient),
                BitConverter.DoubleToInt64Bits(extendedModel.Parameters.Harmonics[index].SineCoefficient));
        }

        HarmonicFitProvenance provenance = Assert.IsType<HarmonicFitProvenance>(extendedModel.FitProvenance);
        Assert.Equal(SampleCount, provenance.SampleCount);
        Assert.Equal((SampleCount - 1) / 2d, provenance.CenterSampleIndex);
        Assert.Equal(ParameterCount, provenance.ParameterCount);
        Assert.Equal(ParameterCount, provenance.NumericalRank);
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(extendedFit.Diagnostics.RankTolerance),
            BitConverter.DoubleToInt64Bits(provenance.RankTolerance));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(extendedFit.Diagnostics.ConditionNumber),
            BitConverter.DoubleToInt64Bits(provenance.ConditionNumber));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(legacyFit.Diagnostics.RankTolerance),
            BitConverter.DoubleToInt64Bits(extendedFit.Diagnostics.RankTolerance));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(legacyFit.Diagnostics.ConditionNumber),
            BitConverter.DoubleToInt64Bits(extendedFit.Diagnostics.ConditionNumber));

        foreach (double coordinate in new[] { 0d, (SampleCount - 1) / 2d, SampleCount - 1d })
        {
            NumericResult<double> fromExtended = _evaluator.Evaluate(extendedModel, coordinate, Context());
            NumericResult<double> fromLegacy = _evaluator.Evaluate(legacyModel, coordinate, Context());
            Assert.True(fromExtended.IsSuccess, fromExtended.IsSuccess ? string.Empty : fromExtended.ErrorMessage);
            Assert.True(fromLegacy.IsSuccess, fromLegacy.IsSuccess ? string.Empty : fromLegacy.ErrorMessage);
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(fromExtended.Value),
                BitConverter.DoubleToInt64Bits(fromLegacy.Value));
        }
    }
}
