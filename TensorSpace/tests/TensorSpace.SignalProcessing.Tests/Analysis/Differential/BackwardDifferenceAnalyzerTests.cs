using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Differential;
using TensorSpace.SignalProcessing.Numerics;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Analysis.Differential;

public sealed class BackwardDifferenceAnalyzerTests
{
    private static readonly string[] AlgorithmIds =
    [
        "tensorspace.signal.analysis.differential.backward-first-difference",
        "tensorspace.signal.analysis.differential.backward-first-divided-difference",
        "tensorspace.signal.analysis.differential.backward-second-difference",
        "tensorspace.signal.analysis.differential.backward-second-divided-difference"
    ];

    [Fact]
    public void ConstantAndSignedZeroInputsProduceCanonicalPositiveZeroForAllOperations()
    {
        double[][] fixtures =
        [
            [4d, 4d, 4d, 4d],
            [double.MaxValue, double.MaxValue, double.MaxValue],
            [-double.MaxValue, -double.MaxValue, -double.MaxValue],
            [-0d, 0d, -0d, 0d]
        ];

        foreach (double[] values in fixtures)
        {
            SampledSeries input = CreateSeries(values, 0.5);
            foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
            {
                OperationOutcome outcome = Run(input, operation);
                Assert.True(outcome.IsSuccess, outcome.ErrorCode ?? string.Empty);
                Assert.All(outcome.Series!.Values, value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
                Assert.Empty(outcome.Warnings);
            }
        }
    }

    [Fact]
    public void LinearAndQuadraticFixturesMatchFiniteDifferenceIdentitiesAndCoordinates()
    {
        SampledSeries linear = CreateSeries([1d, 3d, 5d, 7d, 9d], 2d, "s", "m");
        OperationOutcome first = Run(linear, DifferenceOperation.First);
        OperationOutcome firstDivided = Run(linear, DifferenceOperation.FirstDivided);
        OperationOutcome second = Run(linear, DifferenceOperation.Second);
        OperationOutcome secondDivided = Run(linear, DifferenceOperation.SecondDivided);

        Assert.Equal([2d, 2d, 2d, 2d], first.Series!.Values);
        Assert.Equal([1d, 1d, 1d, 1d], firstDivided.Series!.Values);
        Assert.All(second.Series!.Values, value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
        Assert.All(secondDivided.Series!.Values, value => Assert.Equal(0L, BitConverter.DoubleToInt64Bits(value)));
        Assert.Equal("m", first.Series.ValueUnit);
        Assert.Equal("m/s", firstDivided.Series.ValueUnit);
        Assert.Equal("m/(s)^2", secondDivided.Series.ValueUnit);
        Assert.Equal(0.5, first.Diagnostics!.EvaluationCoordinateOffset);
        Assert.Equal(1d, first.Diagnostics.AvailabilityCoordinateOffset);
        Assert.Equal(1d, second.Diagnostics!.EvaluationCoordinateOffset);
        Assert.Equal(2d, second.Diagnostics.AvailabilityCoordinateOffset);

        double h = 0.5;
        double[] quadraticValues = Enumerable.Range(0, 5)
            .Select(i => 1d + (2d * (i * h)) + (3d * (i * h) * (i * h)))
            .ToArray();
        SampledSeries quadratic = CreateSeries(quadraticValues, h);
        Assert.Equal([1.75d, 3.25d, 4.75d, 6.25d], Run(quadratic, DifferenceOperation.First).Series!.Values);
        Assert.Equal([3.5d, 6.5d, 9.5d, 12.5d], Run(quadratic, DifferenceOperation.FirstDivided).Series!.Values);
        Assert.Equal([1.5d, 1.5d, 1.5d], Run(quadratic, DifferenceOperation.Second).Series!.Values);
        Assert.Equal([6d, 6d, 6d], Run(quadratic, DifferenceOperation.SecondDivided).Series!.Values);
    }

    [Fact]
    public void StepAndImpulseFixturesHaveCompleteCausalStencils()
    {
        SampledSeries step = CreateSeries([0d, 0d, 5d, 5d, 5d]);
        Assert.Equal([0d, 5d, 0d, 0d], Run(step, DifferenceOperation.First).Series!.Values);
        Assert.Equal([5d, -5d, 0d], Run(step, DifferenceOperation.Second).Series!.Values);

        SampledSeries impulse = CreateSeries([0d, 3d, 0d, 0d, 0d]);
        Assert.Equal([3d, -3d, 0d, 0d], Run(impulse, DifferenceOperation.First).Series!.Values);
        Assert.Equal([-6d, 3d, 0d], Run(impulse, DifferenceOperation.Second).Series!.Values);
        Assert.Equal(4, Run(impulse, DifferenceOperation.First).Series!.Count);
        Assert.Equal(3, Run(impulse, DifferenceOperation.Second).Series!.Count);
    }

    [Fact]
    public void ExactStencilsPreserveCancellationAndRepresentableDividedResults()
    {
        double extreme = Math.ScaleB(1d, 1_023);
        SampledSeries cancellation = CreateSeries([extreme, double.Epsilon, -extreme]);
        NumericResult<SecondDifferenceResult> exactSecond = new BackwardDifferenceAnalyzer()
            .SecondDifference(cancellation, new NumericContext());
        Assert.True(exactSecond.IsSuccess, exactSecond.IsSuccess ? string.Empty : exactSecond.ErrorMessage);
        Assert.Equal(BitConverter.DoubleToInt64Bits(-2d * double.Epsilon),
            BitConverter.DoubleToInt64Bits(exactSecond.Value.Series[0]));

        SampledSeries oppositeExtremes = CreateSeries([-double.MaxValue, double.MaxValue], 2d);
        NumericResult<FirstDifferenceResult> raw = new BackwardDifferenceAnalyzer()
            .FirstDifference(oppositeExtremes, new NumericContext());
        AssertFailure(raw, AnalysisErrorCodes.NumericalFailure);
        NumericResult<FirstDividedDifferenceResult> divided = new BackwardDifferenceAnalyzer()
            .FirstDividedDifference(oppositeExtremes, new NumericContext());
        Assert.True(divided.IsSuccess, divided.IsSuccess ? string.Empty : divided.ErrorMessage);
        Assert.Equal(BitConverter.DoubleToInt64Bits(double.MaxValue), BitConverter.DoubleToInt64Bits(divided.Value.Series[0]));

        SampledSeries maxConstant = CreateSeries([double.MaxValue, double.MaxValue, double.MaxValue]);
        OperationOutcome secondConstant = Run(maxConstant, DifferenceOperation.Second);
        Assert.True(secondConstant.IsSuccess, secondConstant.IsSuccess ? string.Empty : secondConstant.ErrorCode);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(secondConstant.Series![0]));
    }

    [Fact]
    public void RawDifferencesMatchIndependentLiteralTiesAndBoundaryBits()
    {
        (double[] Values, long ExpectedBits)[] firstDifferenceFixtures =
        [
            ([0d, double.Epsilon], 0x0000_0000_0000_0001L),
            ([Math.ScaleB(1d, -54), 1d], 0x3ff0_0000_0000_0000L),
            ([1d, Math.ScaleB(1d, -54)], unchecked((long)0xbff0_0000_0000_0000UL)),
            ([0d, double.MaxValue], 0x7fef_ffff_ffff_ffffL),
            ([double.MaxValue, double.MaxValue], 0x0000_0000_0000_0000L)
        ];

        foreach ((double[] values, long expectedBits) in firstDifferenceFixtures)
        {
            OperationOutcome outcome = Run(CreateSeries(values), DifferenceOperation.First);
            Assert.True(outcome.IsSuccess, outcome.ErrorCode ?? string.Empty);
            Assert.Equal(expectedBits, BitConverter.DoubleToInt64Bits(outcome.Series![0]));
        }

        NumericResult<SecondDifferenceResult> secondDifference = new BackwardDifferenceAnalyzer()
            .SecondDifference(
                CreateSeries([0d, Math.ScaleB(1d, -55), 1d]),
                new NumericContext());
        Assert.True(secondDifference.IsSuccess, secondDifference.IsSuccess ? string.Empty : secondDifference.ErrorCode);
        Assert.Equal(0x3ff0_0000_0000_0000L, BitConverter.DoubleToInt64Bits(secondDifference.Value.Series[0]));
    }

    [Theory]
    [InlineData(-537, -1_074, 1d)]
    [InlineData(512, 1_023, 0.5d)]
    [InlineData(-538, -1_074, 4d)]
    public void SecondDividedDifference_HandlesUnrepresentableSquaredIntervals(
        int intervalExponent,
        int observationExponent,
        double expected)
    {
        double interval = Math.ScaleB(1d, intervalExponent);
        double observation = Math.ScaleB(1d, observationExponent);
        SampledSeries input = CreateSeries([0d, 0d, observation], interval);

        NumericResult<SecondDividedDifferenceResult> result = new BackwardDifferenceAnalyzer()
            .SecondDividedDifference(input, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(result.Value.Series[0]));
    }

    [Fact]
    public void SecondDividedDifference_HoistedIntervalSquarePreservesLiteralRoundedBits()
    {
        SampledSeries input = CreateSeries([0d, 0d, 3d], interval: 1.5d);

        NumericResult<SecondDividedDifferenceResult> result = new BackwardDifferenceAnalyzer()
            .SecondDividedDifference(input, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode + ": " + result.ErrorMessage);
        Assert.Equal(0x3ff5_5555_5555_5555L, BitConverter.DoubleToInt64Bits(result.Value.Series[0]));
    }

    [Fact]
    public void CorrectlyRoundedUnderflowPreservesSignAndWarnsOnceWithBoundedDiagnostics()
    {
        NumericResult<FirstDividedDifferenceResult> positive = new BackwardDifferenceAnalyzer()
            .FirstDividedDifference(CreateSeries([0d, double.Epsilon], 2d), new NumericContext());
        Assert.True(positive.IsSuccess);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(positive.Value.Series[0]));
        Assert.Equal(1, positive.Value.Diagnostics.NonzeroUnderflowCount);
        Assert.Equal(0, positive.Value.Diagnostics.FirstNonzeroUnderflowOutputIndex);
        Assert.Single(positive.Warnings);
        Assert.Equal(AnalysisWarningCodes.NonzeroUnderflow, positive.Warnings[0].Code);

        NumericResult<FirstDividedDifferenceResult> negative = new BackwardDifferenceAnalyzer()
            .FirstDividedDifference(CreateSeries([double.Epsilon, 0d], 2d), new NumericContext());
        Assert.True(negative.IsSuccess);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(negative.Value.Series[0]));
        Assert.Equal(1, negative.Value.Diagnostics.NonzeroUnderflowCount);

        NumericResult<FirstDifferenceResult> exactSubnormal = new BackwardDifferenceAnalyzer()
            .FirstDifference(CreateSeries([0d, double.Epsilon]), new NumericContext());
        Assert.True(exactSubnormal.IsSuccess);
        Assert.Equal(1L, BitConverter.DoubleToInt64Bits(exactSubnormal.Value.Series[0]));
        Assert.Empty(exactSubnormal.Warnings);
    }

    [Fact]
    public void LaterOverflowFailsAtomicallyWithoutPublishingPartialOutputs()
    {
        SampledSeries input = CreateSeries([0d, double.MaxValue, -double.MaxValue]);

        NumericResult<FirstDifferenceResult> result = new BackwardDifferenceAnalyzer()
            .FirstDifference(input, new NumericContext());

        AssertFailure(result, AnalysisErrorCodes.NumericalFailure);
        Assert.False(result.TryGetValue(out _));
    }

    [Fact]
    public void RationalConverterMatchesIndependentTiesAndOverflowBoundaryReferences()
    {
        ulong[] workspace = new ulong[FixedBinary64Math.MomentLimbCount];
        BigInteger lowerEvenUnits = DifferenceExactReference.ToUnits(BitConverter.Int64BitsToDouble(0x3ff0_0000_0000_0000L));
        BigInteger upperEvenUnits = DifferenceExactReference.ToUnits(BitConverter.Int64BitsToDouble(0x3ff0_0000_0000_0001L));
        BigInteger evenMidpoint = (lowerEvenUnits + upperEvenUnits) / 2;
        AssertConverterMatches(evenMidpoint, 1, 0, workspace);

        BigInteger lowerOddUnits = upperEvenUnits;
        BigInteger upperOddUnits = DifferenceExactReference.ToUnits(BitConverter.Int64BitsToDouble(0x3ff0_0000_0000_0002L));
        BigInteger oddMidpoint = (lowerOddUnits + upperOddUnits) / 2;
        AssertConverterMatches(oddMidpoint, 1, 0, workspace);
        AssertConverterMatches(BigInteger.One, 2, 0, workspace);
        AssertConverterMatches(new BigInteger(3), 2, 0, workspace);

        BigInteger maximumUnits = DifferenceExactReference.ToUnits(double.MaxValue);
        BigInteger overflowMidpoint = (maximumUnits + (BigInteger.One << 2_098)) / 2;
        AssertConverterMatches(overflowMidpoint - 1, 1, 0, workspace);
        AssertConverterMatches(overflowMidpoint, 1, 0, workspace);
        AssertConverterMatches(overflowMidpoint + 1, 1, 0, workspace);
    }

    [Fact]
    public void TryShiftLeftSupportsStencilBoundsAndRejectsCapacityOrAliasingBeforeMutation()
    {
        ulong[] shifted = new ulong[FixedBinary64Math.MomentLimbCount];
        Assert.True(FixedBinary64Math.TryShiftLeft([1], 2_148, shifted));
        Assert.Equal(1UL << 36, shifted[33]);
        Assert.All(shifted.Take(33), limb => Assert.Equal(0UL, limb));

        ulong[] highestLimb = new ulong[FixedBinary64Math.SumLimbCount];
        highestLimb[^1] = 1UL;
        Assert.True(FixedBinary64Math.TryShiftLeft(highestLimb, 2_148, shifted));
        Assert.Equal(1UL << 36, shifted[^1]);

        Array.Fill(shifted, 9UL);
        ulong[] original = (ulong[])shifted.Clone();
        ulong[] tooWide = new ulong[FixedBinary64Math.SumLimbCount];
        tooWide[^1] = 1UL << 63;
        Assert.False(FixedBinary64Math.TryShiftLeft(tooWide, 2_148, shifted));
        Assert.Equal(original, shifted);
        Assert.False(FixedBinary64Math.TryShiftLeft(shifted, 1, shifted));
        Assert.Equal(original, shifted);
    }

    [Fact]
    public void DeterministicRandomInputsMatchIndependentBigIntegerRationalReferences()
    {
        Random random = new(0x5a17);
        double[] intervals =
        [
            double.Epsilon,
            Math.ScaleB(1d, -538),
            Math.ScaleB(1d, -537),
            0.5d,
            1d,
            3d,
            10.5d,
            Math.ScaleB(1d, 512),
            Math.ScaleB(1d, 1_023),
            double.MaxValue
        ];
        double[] ordinary = [-3.25d, -1.5d, -0.125d, 0d, 0.25d, 2d, 7.5d];

        for (int iteration = 0; iteration < 36; iteration++)
        {
            int count = random.Next(3, 10);
            double[] values = new double[count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = iteration % 3 == 0
                    ? ordinary[random.Next(ordinary.Length)]
                    : iteration % 7 == 1 && i == 0
                        ? double.Epsilon
                        : iteration % 7 == 1 && i == 1
                            ? -2d * double.Epsilon
                            : RandomFinite(random);
            }

            double interval = iteration % 3 == 0 ? 1d : intervals[random.Next(intervals.Length)];
            SampledSeries input = CreateSeries(values, interval);
            foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
            {
                AssertMatchesIndependentReference(input, operation);
            }
        }
    }

    [Fact]
    public void ExtremeFiniteIntervalsMatchIndependentReferences()
    {
        double[] values = [double.Epsilon, 0d, -2d * double.Epsilon, Math.ScaleB(1d, 1_023), -double.MaxValue];
        foreach (double interval in new[] { double.Epsilon, double.MaxValue })
        {
            SampledSeries input = CreateSeries(values, interval);
            foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
            {
                AssertMatchesIndependentReference(input, operation);
            }
        }
    }

    [Fact]
    public void BackwardDifferencesArePrefixInvariantAtTheirAvailabilityCoordinates()
    {
        double[] prefix = [1d, 2d, -4d, 8d];
        double[] appended = [.. prefix, 16d, -32d];
        double[] changedFuture = [.. prefix, -64d, 128d];
        foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
        {
            OperationOutcome prefixResult = Run(CreateSeries(prefix), operation);
            OperationOutcome appendedResult = Run(CreateSeries(appended), operation);
            OperationOutcome changedResult = Run(CreateSeries(changedFuture), operation);
            Assert.True(prefixResult.IsSuccess && appendedResult.IsSuccess && changedResult.IsSuccess);
            int stableCount = prefixResult.Series!.Count;
            Assert.Equal(
                prefixResult.Series.Values.Select(BitConverter.DoubleToInt64Bits),
                appendedResult.Series!.Values.Take(stableCount).Select(BitConverter.DoubleToInt64Bits));
            Assert.Equal(
                prefixResult.Series.Values.Select(BitConverter.DoubleToInt64Bits),
                changedResult.Series!.Values.Take(stableCount).Select(BitConverter.DoubleToInt64Bits));
        }
    }

    [Fact]
    public void SmoothingCompositionKeepsLocalAxesAndExplicitCoordinateOffsets()
    {
        SampledSeries input = CreateSeries(Enumerable.Range(0, 16).Select(i => (double)(i * i - 2 * i)).ToArray(), 0.25, "s", "V");
        BackwardDifferenceAnalyzer analyzer = new();
        foreach (int window in new[] { 1, 2, 3, 5 })
        {
            SmoothingResult smoothed = window == 1
                ? new IdentitySmoother().Smooth(input, new NumericContext()).Value
                : new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(window))
                    .Smooth(input, new NumericContext()).Value;
            int smoothingOffset = smoothed.Diagnostics.OutputToInputIndexOffset;

            NumericResult<FirstDifferenceResult> first = analyzer.FirstDifference(smoothed.SmoothedSeries, new NumericContext());
            NumericResult<SecondDifferenceResult> second = analyzer.SecondDifference(smoothed.SmoothedSeries, new NumericContext());
            Assert.True(first.IsSuccess && second.IsSuccess);
            Assert.Equal(input.Count - window, first.Value.Series.Count);
            Assert.Equal(input.Count - window - 1, second.Value.Series.Count);
            Assert.Equal(window, smoothingOffset + first.Value.Diagnostics.OutputToInputIndexOffset);
            Assert.Equal(window + 1, smoothingOffset + second.Value.Diagnostics.OutputToInputIndexOffset);
            Assert.Equal(smoothingOffset + 0.5, smoothingOffset + first.Value.Diagnostics.EvaluationCoordinateOffset);
            Assert.Equal(smoothingOffset + 1d, smoothingOffset + second.Value.Diagnostics.EvaluationCoordinateOffset);
            Assert.Equal(smoothingOffset + 1d, smoothingOffset + first.Value.Diagnostics.AvailabilityCoordinateOffset);
            Assert.Equal(smoothingOffset + 2d, smoothingOffset + second.Value.Diagnostics.AvailabilityCoordinateOffset);
            Assert.Equal(input.Axis.SampleInterval, first.Value.Series.Axis.SampleInterval);
            Assert.Equal(input.Axis.SampleInterval, second.Value.Series.Axis.SampleInterval);
        }
    }

    [Fact]
    public void SinusoidGainAndPhaseMatchExactBackwardStencilResponses()
    {
        const int count = 128;
        const int bin = 7;
        const double interval = 0.25;
        double omega = 2d * Math.PI * bin / count;
        double[] values = Enumerable.Range(0, count).Select(i => Math.Cos(omega * i)).ToArray();
        SampledSeries input = CreateSeries(values, interval);
        OperationOutcome[] results = Enum.GetValues<DifferenceOperation>().Select(operation => Run(input, operation)).ToArray();
        Assert.All(results, result => Assert.True(result.IsSuccess, result.ErrorCode ?? string.Empty));

        for (int j = 0; j < results[0].Series!.Count; j++)
        {
            double endpoint = j + 1d;
            double expectedFirstRaw = 2d * Math.Sin(omega / 2d) * Math.Cos((omega * endpoint) + (Math.PI / 2d) - (omega / 2d));
            double expectedFirstDivided = expectedFirstRaw / interval;
            Assert.InRange(Math.Abs(results[0].Series![j] - expectedFirstRaw), 0d, 2e-13);
            Assert.InRange(Math.Abs(results[1].Series![j] - expectedFirstDivided), 0d, 2e-13);
        }

        for (int j = 0; j < results[2].Series!.Count; j++)
        {
            double endpoint = j + 2d;
            double expectedSecondRaw = 4d * Math.Pow(Math.Sin(omega / 2d), 2d)
                * Math.Cos((omega * endpoint) + Math.PI - omega);
            double expectedSecondDivided = expectedSecondRaw / (interval * interval);
            Assert.InRange(Math.Abs(results[2].Series![j] - expectedSecondRaw), 0d, 3e-13);
            Assert.InRange(Math.Abs(results[3].Series![j] - expectedSecondDivided), 0d, 3e-13);
        }
    }

    [Fact]
    public void SmoothedSinusoidResponseEqualsProductOfIndependentSmaAndDifferenceResponses()
    {
        const int count = 256;
        const int bin = 11;
        const int window = 3;
        const double interval = 0.5;
        double omega = 2d * Math.PI * bin / count;
        SampledSeries input = CreateSeries(
            Enumerable.Range(0, count).Select(i => Math.Cos(omega * i)).ToArray(),
            interval);
        SampledSeries smoothed = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(window))
            .Smooth(input, new NumericContext()).Value.SmoothedSeries;
        NumericResult<FirstDividedDifferenceResult> first = new BackwardDifferenceAnalyzer()
            .FirstDividedDifference(smoothed, new NumericContext());
        NumericResult<SecondDifferenceResult> second = new BackwardDifferenceAnalyzer()
            .SecondDifference(smoothed, new NumericContext());
        Assert.True(first.IsSuccess && second.IsSuccess);

        Complex smaResponse = Complex.Zero;
        for (int m = 0; m < window; m++)
        {
            smaResponse += Complex.FromPolarCoordinates(1d / window, -omega * m);
        }

        Complex firstResponse = smaResponse * (Complex.One - Complex.FromPolarCoordinates(1d, -omega)) / interval;
        Complex secondResponse = smaResponse * Complex.Pow(Complex.One - Complex.FromPolarCoordinates(1d, -omega), 2);
        for (int j = 0; j < first.Value.Series.Count; j++)
        {
            double expected = (firstResponse * Complex.FromPolarCoordinates(1d, omega * (j + window))).Real;
            Assert.InRange(Math.Abs(first.Value.Series[j] - expected), 0d, 3e-13);
        }

        for (int j = 0; j < second.Value.Series.Count; j++)
        {
            double expected = (secondResponse * Complex.FromPolarCoordinates(1d, omega * (j + window + 1))).Real;
            Assert.InRange(Math.Abs(second.Value.Series[j] - expected), 0d, 3e-13);
        }
    }

    [Fact]
    public void ValidationDescriptorsPoliciesAndOutputAxesFollowAnalysisContracts()
    {
        SampledSeries input = new(
            [1d, 3d, 8d, 15d],
            TimeAxis.CreateUniform(4, 0.25, "seconds"),
            "mV",
            MissingValuePolicy.AllowMissing,
            InfiniteValuePolicy.AllowInfinity);
        BackwardDifferenceAnalyzer analyzer = new();
        OperationOutcome[] outcomes = Enum.GetValues<DifferenceOperation>().Select(operation => Run(input, operation)).ToArray();
        Assert.All(outcomes, outcome => Assert.True(outcome.IsSuccess, outcome.ErrorCode ?? string.Empty));

        for (int i = 0; i < outcomes.Length; i++)
        {
            DifferentialDiagnostics diagnostics = outcomes[i].Diagnostics!;
            SampledSeries series = outcomes[i].Series!;
            Assert.Equal(AlgorithmIds[i], diagnostics.AlgorithmDescriptor.Id);
            Assert.Equal(new Version(1, 0, 0), diagnostics.AlgorithmDescriptor.Version);
            Assert.Equal(AlgorithmCapability.Transform, diagnostics.AlgorithmDescriptor.Capability);
            Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OptionsSchemaVersion);
            Assert.Equal("1.0", diagnostics.AlgorithmDescriptor.OutputSchemaVersion);
            Assert.Equal(4, diagnostics.InputSampleCount);
            Assert.Equal(i < 2 ? 3 : 2, diagnostics.OutputSampleCount);
            Assert.Equal(i < 2 ? 1 : 2, diagnostics.WarmupSampleCount);
            Assert.Equal(i < 2 ? 1 : 2, diagnostics.FirstInputEndpointIndex);
            Assert.Equal(3, diagnostics.LastInputEndpointIndex);
            Assert.True(diagnostics.IsCausal);
            Assert.Equal(0.25, diagnostics.SampleInterval);
            Assert.Equal("seconds", diagnostics.SampleIntervalUnit);
            Assert.Equal("mV", diagnostics.InputValueUnit);
            Assert.Equal(MissingValuePolicy.AllowMissing, series.MissingValuePolicy);
            Assert.Equal(InfiniteValuePolicy.AllowInfinity, series.InfiniteValuePolicy);
            Assert.Equal(series.Count, series.Axis.Count);
            Assert.Equal(TimeAxisKind.Uniform, series.Axis.Kind);
            Assert.Equal(0.25, series.Axis.SampleInterval);
            Assert.Equal("seconds", series.Axis.SampleIntervalUnit);
            Assert.Same(series, outcomes[i].Series);
        }

        Assert.Equal("mV", outcomes[0].Series!.ValueUnit);
        Assert.Equal("mV/seconds", outcomes[1].Series!.ValueUnit);
        Assert.Equal("mV", outcomes[2].Series!.ValueUnit);
        Assert.Equal("mV/(seconds)^2", outcomes[3].Series!.ValueUnit);
    }

    [Fact]
    public void InvalidInputsAndInsufficientCountsUseStableFailuresAndNullArgumentsThrow()
    {
        BackwardDifferenceAnalyzer analyzer = new();
        NumericContext context = new();
        Assert.Throws<ArgumentNullException>(() => analyzer.FirstDifference(null!, context));
        Assert.Throws<ArgumentNullException>(() => analyzer.FirstDifference(CreateSeries([1d, 2d]), null!));

        AssertFailure(analyzer.FirstDifference(CreateSeries([1d]), context), AnalysisErrorCodes.InsufficientSamples);
        AssertFailure(analyzer.FirstDividedDifference(CreateSeries([1d]), context), AnalysisErrorCodes.InsufficientSamples);
        AssertFailure(analyzer.SecondDifference(CreateSeries([1d, 2d]), context), AnalysisErrorCodes.InsufficientSamples);
        AssertFailure(analyzer.SecondDividedDifference(CreateSeries([1d, 2d]), context), AnalysisErrorCodes.InsufficientSamples);

        SampledSeries timestamped = new([1d, 2d, 3d], TimeAxis.FromTimestamps(
            [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1), DateTimeOffset.UnixEpoch.AddSeconds(2)]), "unit");
        foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
        {
            Assert.Equal(AnalysisErrorCodes.InvalidAxisKind, Run(timestamped, operation).ErrorCode);
        }

        SampledSeries nonfinite = new(
            [1d, double.NaN, 3d],
            TimeAxis.CreateUniform(3, 1d, "sample"),
            "unit",
            MissingValuePolicy.AllowMissing,
            InfiniteValuePolicy.AllowInfinity);
        AssertFailure(analyzer.FirstDifference(nonfinite, context), AnalysisErrorCodes.NonFiniteInput);
        SampledSeries infinite = CreateSeries([1d, double.PositiveInfinity]);
        AssertFailure(analyzer.FirstDividedDifference(infinite, context), AnalysisErrorCodes.NonFiniteInput);
    }

    [Fact]
    public void WorkAndMemoryBudgetsAcceptEqualityAndRejectAdjacentWorkBudget()
    {
        SampledSeries input = CreateSeries([0d, 1d, 4d, 9d, 16d, 25d], 0.5, "s", "m");
        foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
        {
            int order = GetOrder(operation);
            bool divided = IsDivided(operation);
            long work = BackwardDifferenceAnalyzer.EstimateWorkUnits(input.Count, order);
            long memory = BackwardDifferenceAnalyzer.EstimateAdditionalMemoryBytes(
                input.Count - order,
                input.ValueUnit.Length,
                input.Axis.SampleIntervalUnit.Length,
                order,
                divided);
            Assert.Equal(input.Count + (order == 1 ? 6 : 8) * (input.Count - order), work);
            long expectedMemory = 4_096 + (16L * (input.Count - order));
            if (divided)
            {
                int outputLabelLength = input.ValueUnit.Length + input.Axis.SampleIntervalUnit.Length + (order == 1 ? 1 : 5);
                expectedMemory += 24 + (2L * outputLabelLength);
            }

            Assert.Equal(expectedMemory, memory);
            NumericContext equality = new(budget: new NumericBudget((int)work, 1, null));
            Assert.True(Run(input, operation, equality).IsSuccess);
            NumericContext below = new(budget: new NumericBudget((int)work - 1, 1, null));
            Assert.Equal(AnalysisErrorCodes.ResourceBudgetExceeded, Run(input, operation, below).ErrorCode);
        }

        Assert.Equal(long.MaxValue, BackwardDifferenceAnalyzer.EstimateWorkUnits(1, 1));
        Assert.Equal(long.MaxValue, BackwardDifferenceAnalyzer.EstimateAdditionalMemoryBytes(0, 1, 1, 1, false));
        long maximumWork = BackwardDifferenceAnalyzer.EstimateWorkUnits(int.MaxValue, 2);
        long maximumMemory = BackwardDifferenceAnalyzer.EstimateAdditionalMemoryBytes(int.MaxValue - 2, int.MaxValue, int.MaxValue, 2, true);
        Assert.Equal((long)int.MaxValue + (8L * (int.MaxValue - 2)), maximumWork);
        long maximumMemoryExpected = 4_096 + (16L * (int.MaxValue - 2)) + 24 + (2L * ((2L * int.MaxValue) + 5));
        Assert.Equal(maximumMemoryExpected, maximumMemory);
        Assert.True(maximumMemory < long.MaxValue);
    }

    [Fact]
    public void CancellationAndElapsedTimeAreCheckedAtDeterministicBoundaries()
    {
        using CancellationTokenSource cancellation = new();
        BackwardDifferenceAnalyzer cancelDuringStencil = new(phase =>
        {
            if (phase == "exact stencil processing")
            {
                cancellation.Cancel();
            }
        });
        NumericContext cancelledContext = new(cancellationToken: cancellation.Token);
        AssertFailure(cancelDuringStencil.FirstDifference(CreateSeries([1d, 2d, 3d]), cancelledContext),
            AnalysisErrorCodes.CancellationRequested);

        BackwardDifferenceAnalyzer timeLimited = new(
            checkpointObserver: null,
            elapsedTimeProvider: phase => phase == "numerical conversion" ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext timeBudget = new(budget: new NumericBudget(100, 1, TimeSpan.FromMilliseconds(10)));
        AssertFailure(timeLimited.FirstDifference(CreateSeries([1d, 2d, 3d]), timeBudget),
            AnalysisErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void FinalPublicationBoundaryIsAtomicForAllOperations()
    {
        SampledSeries input = CreateSeries([0d, 1d, 4d, 9d]);
        foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
        {
            using CancellationTokenSource cancellation = new();
            BackwardDifferenceAnalyzer cancelAtPublication = new(phase =>
            {
                if (phase == "final result publication")
                {
                    cancellation.Cancel();
                }
            });
            OperationOutcome cancelled = Run(
                input,
                operation,
                new NumericContext(cancellationToken: cancellation.Token),
                cancelAtPublication);
            Assert.False(cancelled.IsSuccess);
            Assert.Equal(AnalysisErrorCodes.CancellationRequested, cancelled.ErrorCode);
            Assert.Null(cancelled.Series);

            BackwardDifferenceAnalyzer deadlineAtPublication = new(
                checkpointObserver: null,
                elapsedTimeProvider: phase => phase == "final result publication"
                    ? TimeSpan.FromMilliseconds(10)
                    : TimeSpan.Zero);
            OperationOutcome expired = Run(
                input,
                operation,
                new NumericContext(budget: new NumericBudget(1_000, 1, TimeSpan.FromMilliseconds(10))),
                deadlineAtPublication);
            Assert.False(expired.IsSuccess);
            Assert.Equal(AnalysisErrorCodes.TimeBudgetExceeded, expired.ErrorCode);
            Assert.Null(expired.Series);

            BackwardDifferenceAnalyzer beforeDeadline = new(
                checkpointObserver: null,
                elapsedTimeProvider: _ => TimeSpan.Zero);
            OperationOutcome successful = Run(
                input,
                operation,
                new NumericContext(budget: new NumericBudget(1_000, 1, TimeSpan.FromMilliseconds(10))),
                beforeDeadline);
            Assert.True(successful.IsSuccess, successful.ErrorCode ?? string.Empty);
            Assert.NotNull(successful.Series);
        }
    }

    [Fact]
    public void ConcurrentCallsOnOneAnalyzerAreIndependentAndDeterministic()
    {
        BackwardDifferenceAnalyzer analyzer = new();
        double[] inputValues = [1d, -2d, 3d, -4d, 5d, -6d];
        SampledSeries input = CreateSeries(inputValues);
        long[] inputBits = input.Values.Select(BitConverter.DoubleToInt64Bits).ToArray();
        foreach (DifferenceOperation operation in Enum.GetValues<DifferenceOperation>())
        {
            OperationOutcome expected = Run(input, operation, analyzer: analyzer);
            OperationOutcome[] concurrent = new OperationOutcome[8];
            Parallel.For(0, concurrent.Length, i => concurrent[i] = Run(input, operation, analyzer: analyzer));

            Assert.All(concurrent, outcome => AssertCompleteOutcomeEqual(expected, outcome));
            Assert.Equal(inputBits, input.Values.Select(BitConverter.DoubleToInt64Bits));
        }
    }

    private static void AssertCompleteOutcomeEqual(OperationOutcome expected, OperationOutcome actual)
    {
        Assert.True(expected.IsSuccess, expected.ErrorCode ?? string.Empty);
        Assert.True(actual.IsSuccess, actual.ErrorCode ?? string.Empty);
        Assert.NotNull(expected.Series);
        Assert.NotNull(actual.Series);
        Assert.Equal(expected.Series.Count, actual.Series.Count);
        Assert.Equal(expected.Series.ValueUnit, actual.Series.ValueUnit);
        Assert.Equal(expected.Series.Axis.Kind, actual.Series.Axis.Kind);
        Assert.Equal(expected.Series.Axis.SampleInterval, actual.Series.Axis.SampleInterval);
        Assert.Equal(expected.Series.Axis.SampleIntervalUnit, actual.Series.Axis.SampleIntervalUnit);
        Assert.Equal(
            expected.Series.Values.Select(BitConverter.DoubleToInt64Bits),
            actual.Series.Values.Select(BitConverter.DoubleToInt64Bits));

        DifferentialDiagnostics expectedDiagnostics = Assert.IsType<DifferentialDiagnostics>(expected.Diagnostics);
        DifferentialDiagnostics actualDiagnostics = Assert.IsType<DifferentialDiagnostics>(actual.Diagnostics);
        Assert.Equal(expectedDiagnostics.AlgorithmDescriptor.Id, actualDiagnostics.AlgorithmDescriptor.Id);
        Assert.Equal(expectedDiagnostics.InputSampleCount, actualDiagnostics.InputSampleCount);
        Assert.Equal(expectedDiagnostics.OutputSampleCount, actualDiagnostics.OutputSampleCount);
        Assert.Equal(expectedDiagnostics.Order, actualDiagnostics.Order);
        Assert.Equal(expectedDiagnostics.OutputToInputIndexOffset, actualDiagnostics.OutputToInputIndexOffset);
        Assert.Equal(expectedDiagnostics.EvaluationCoordinateOffset, actualDiagnostics.EvaluationCoordinateOffset);
        Assert.Equal(expectedDiagnostics.AvailabilityCoordinateOffset, actualDiagnostics.AvailabilityCoordinateOffset);
        Assert.Equal(expectedDiagnostics.SampleInterval, actualDiagnostics.SampleInterval);
        Assert.Equal(expectedDiagnostics.SampleIntervalUnit, actualDiagnostics.SampleIntervalUnit);
        Assert.Equal(expectedDiagnostics.InputValueUnit, actualDiagnostics.InputValueUnit);
        Assert.Equal(expectedDiagnostics.OutputValueUnit, actualDiagnostics.OutputValueUnit);
        Assert.Equal(expectedDiagnostics.NonzeroUnderflowCount, actualDiagnostics.NonzeroUnderflowCount);
        Assert.Equal(expectedDiagnostics.FirstNonzeroUnderflowOutputIndex, actualDiagnostics.FirstNonzeroUnderflowOutputIndex);
        Assert.Equal(expectedDiagnostics.EstimatedWorkUnits, actualDiagnostics.EstimatedWorkUnits);
        Assert.Equal(expectedDiagnostics.EstimatedAdditionalMemoryBytes, actualDiagnostics.EstimatedAdditionalMemoryBytes);
        Assert.Equal(expected.Warnings.Select(warning => (warning.Code, warning.Message)),
            actual.Warnings.Select(warning => (warning.Code, warning.Message)));
    }

    private static SampledSeries CreateSeries(
        double[] values,
        double interval = 1d,
        string intervalUnit = "sample",
        string valueUnit = "unit")
    {
        return new SampledSeries(
            values,
            TimeAxis.CreateUniform(values.Length, interval, intervalUnit),
            valueUnit,
            MissingValuePolicy.AllowMissing,
            InfiniteValuePolicy.AllowInfinity);
    }

    private static OperationOutcome Run(
        SampledSeries input,
        DifferenceOperation operation,
        NumericContext? context = null,
        BackwardDifferenceAnalyzer? analyzer = null)
    {
        analyzer ??= new BackwardDifferenceAnalyzer();
        NumericContext execution = context ?? new NumericContext();
        return operation switch
        {
            DifferenceOperation.First => Capture(analyzer.FirstDifference(input, execution), result => result.Series, result => result.Diagnostics),
            DifferenceOperation.FirstDivided => Capture(analyzer.FirstDividedDifference(input, execution), result => result.Series, result => result.Diagnostics),
            DifferenceOperation.Second => Capture(analyzer.SecondDifference(input, execution), result => result.Series, result => result.Diagnostics),
            DifferenceOperation.SecondDivided => Capture(analyzer.SecondDividedDifference(input, execution), result => result.Series, result => result.Diagnostics),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private static OperationOutcome Capture<T>(
        NumericResult<T> result,
        Func<T, SampledSeries> series,
        Func<T, DifferentialDiagnostics> diagnostics)
    {
        return result.IsSuccess
            ? new OperationOutcome(true, null, series(result.Value), diagnostics(result.Value), result.Warnings)
            : new OperationOutcome(false, result.ErrorCode, null, null, result.Warnings);
    }

    private static void AssertMatchesIndependentReference(SampledSeries input, DifferenceOperation operation)
    {
        int order = GetOrder(operation);
        bool divided = IsDivided(operation);
        BigInteger intervalUnits = DifferenceExactReference.ToUnits(input.Axis.SampleInterval);
        BigInteger denominator = divided
            ? order == 1 ? intervalUnits : intervalUnits * intervalUnits
            : BigInteger.One;
        int binaryExponent = !divided ? -1_074 : order == 1 ? 0 : 1_074;
        long?[] expectedBits = new long?[input.Count - order];
        int expectedUnderflowCount = 0;
        int? firstUnderflowIndex = null;
        bool expectedOverflow = false;

        for (int j = 0; j < expectedBits.Length; j++)
        {
            BigInteger exactNumerator = order == 1
                ? DifferenceExactReference.ToUnits(input[j + 1]) - DifferenceExactReference.ToUnits(input[j])
                : DifferenceExactReference.ToUnits(input[j + 2])
                    - (2 * DifferenceExactReference.ToUnits(input[j + 1]))
                    + DifferenceExactReference.ToUnits(input[j]);
            long? bits = DifferenceExactReference.RoundRational(exactNumerator, denominator, binaryExponent);
            expectedBits[j] = bits;
            if (!bits.HasValue)
            {
                expectedOverflow = true;
            }
            else if (!exactNumerator.IsZero && (bits.Value & long.MaxValue) == 0)
            {
                expectedUnderflowCount++;
                firstUnderflowIndex ??= j;
            }
        }

        OperationOutcome actual = Run(input, operation);
        if (expectedOverflow)
        {
            Assert.False(actual.IsSuccess);
            Assert.Equal(AnalysisErrorCodes.NumericalFailure, actual.ErrorCode);
            Assert.Null(actual.Series);
            return;
        }

        Assert.True(actual.IsSuccess, actual.ErrorCode ?? string.Empty);
        Assert.Equal(expectedBits.Select(bits => bits!.Value), actual.Series!.Values.Select(BitConverter.DoubleToInt64Bits));
        Assert.Equal(expectedUnderflowCount, actual.Diagnostics!.NonzeroUnderflowCount);
        Assert.Equal(firstUnderflowIndex, actual.Diagnostics.FirstNonzeroUnderflowOutputIndex);
        Assert.Equal(expectedUnderflowCount == 0 ? 0 : 1, actual.Warnings.Length);
        if (expectedUnderflowCount != 0)
        {
            Assert.Equal(AnalysisWarningCodes.NonzeroUnderflow, actual.Warnings[0].Code);
        }
    }

    private static void AssertConverterMatches(
        BigInteger numerator,
        UInt128 denominator,
        int unitScaleDown,
        Span<ulong> workspace)
    {
        ulong[] limbs = ToLimbs(numerator);
        bool converted = FixedBinary64Math.TryRoundRationalToDouble(
            limbs,
            denominator,
            unitScaleDown,
            workspace,
            out double value);
        long? expectedBits = DifferenceExactReference.RoundRational(
            numerator,
            (BigInteger)denominator,
            -1_074 - unitScaleDown);
        Assert.Equal(expectedBits.HasValue, converted);
        if (expectedBits.HasValue)
        {
            Assert.Equal(expectedBits.Value, BitConverter.DoubleToInt64Bits(value));
        }
    }

    private static ulong[] ToLimbs(BigInteger value)
    {
        ulong[] limbs = new ulong[FixedBinary64Math.MomentLimbCount];
        BigInteger remaining = value;
        for (int i = 0; i < limbs.Length && !remaining.IsZero; i++)
        {
            limbs[i] = (ulong)(remaining & ulong.MaxValue);
            remaining >>= 64;
        }

        Assert.True(remaining.IsZero);
        return limbs;
    }

    private static double RandomFinite(Random random)
    {
        int exponent = random.Next(0, 2_047);
        ulong fraction = (ulong)random.NextInt64(0, 1L << 52);
        ulong sign = random.Next(0, 2) == 0 ? 0UL : 1UL << 63;
        ulong bits = sign | ((ulong)exponent << 52) | fraction;
        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }

    private static int GetOrder(DifferenceOperation operation)
    {
        return operation is DifferenceOperation.First or DifferenceOperation.FirstDivided ? 1 : 2;
    }

    private static bool IsDivided(DifferenceOperation operation)
    {
        return operation is DifferenceOperation.FirstDivided or DifferenceOperation.SecondDivided;
    }

    private static void AssertFailure<T>(NumericResult<T> result, string errorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(errorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out _));
    }

    private enum DifferenceOperation
    {
        First,
        FirstDivided,
        Second,
        SecondDivided
    }

    private sealed record OperationOutcome(
        bool IsSuccess,
        string? ErrorCode,
        SampledSeries? Series,
        DifferentialDiagnostics? Diagnostics,
        System.Collections.Immutable.ImmutableArray<NumericWarning> Warnings);
}

internal static class DifferenceExactReference
{
    private const ulong SignMask = 1UL << 63;
    private const ulong FractionMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong MaximumFiniteBits = 0x7fef_ffff_ffff_ffff;

    internal static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & FractionMask;
        if (exponent == 0x7ff)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        int shift = 0;
        if (exponent != 0)
        {
            significand |= HiddenBit;
            shift = exponent - 1;
        }

        BigInteger units = (BigInteger)significand << shift;
        return (bits & SignMask) == 0 ? units : -units;
    }

    internal static long? RoundRational(BigInteger numerator, BigInteger denominator, int binaryExponent)
    {
        if (denominator.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator));
        }

        if (numerator.IsZero)
        {
            return 0L;
        }

        bool negative = numerator.Sign < 0;
        BigInteger magnitude = BigInteger.Abs(numerator);
        int unitExponent = binaryExponent + 1_074;
        if (unitExponent >= 0)
        {
            magnitude <<= unitExponent;
        }
        else
        {
            denominator <<= -unitExponent;
        }

        ulong lower = FindFloor(magnitude, denominator);
        ulong rounded;
        if (lower == MaximumFiniteBits)
        {
            BigInteger overflowUpperUnits = BigInteger.One << 2_098;
            BigInteger overflowMidpointTimesDenominator = (UnitsFromBits(lower) + overflowUpperUnits) * denominator;
            if ((magnitude << 1) >= overflowMidpointTimesDenominator)
            {
                return null;
            }

            rounded = lower;
        }
        else
        {
            BigInteger midpointTimesDenominator = (UnitsFromBits(lower) + UnitsFromBits(lower + 1)) * denominator;
            int midpointComparison = (magnitude << 1).CompareTo(midpointTimesDenominator);
            rounded = midpointComparison > 0 || (midpointComparison == 0 && (lower & 1) != 0)
                ? lower + 1
                : lower;
        }

        if (negative)
        {
            rounded |= SignMask;
        }

        return unchecked((long)rounded);
    }

    private static ulong FindFloor(BigInteger numerator, BigInteger denominator)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            BigInteger candidateUnits = UnitsFromBits(candidate) * denominator;
            if (candidateUnits <= numerator)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        return lower;
    }

    private static BigInteger UnitsFromBits(ulong bits)
    {
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & FractionMask;
        int shift = 0;
        if (exponent != 0)
        {
            significand |= HiddenBit;
            shift = exponent - 1;
        }

        return (BigInteger)significand << shift;
    }
}
