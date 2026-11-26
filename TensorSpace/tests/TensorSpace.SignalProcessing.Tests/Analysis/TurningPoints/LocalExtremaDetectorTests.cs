using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.TurningPoints;
using TensorSpace.SignalProcessing.Smoothing;

namespace TensorSpace.SignalProcessing.Tests.Analysis.TurningPoints;

public sealed class LocalExtremaDetectorTests
{
    private const string RunPhase = "turning-point maximal-run scan";
    private const string PlateauPhase = "turning-point plateau scan";
    private const string ValidationPhase = "turning-point finite-input validation";
    private const string EventPhase = "turning-point event construction";
    private const string FinalPublicationPhase = "turning-point final result publication";

    [Fact]
    public void DescriptorAndSingleStrictExtremaExposeObservedConfirmationCoordinates()
    {
        Assert.Equal("tensorspace.signal.analysis.turning-points.local-extrema", LocalExtremaDetector.AlgorithmDescriptor.Id);
        Assert.Equal(new Version(1, 0, 0), LocalExtremaDetector.AlgorithmDescriptor.Version);
        Assert.Equal(AlgorithmCapability.Decompose, LocalExtremaDetector.AlgorithmDescriptor.Capability);

        TurningPoint maximum = Detect([1d, 3d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(maximum, TurningPointKind.Maximum, 1, 1, 1, 3d, 2, 2);

        TurningPoint minimum = Detect([3d, 1d, 3d]).Value.TurningPoints.Single();
        AssertTurningPoint(minimum, TurningPointKind.Minimum, 1, 1, 1, 1d, 2, 2);
    }

    [Fact]
    public void LongPlateauUsesRunStartCheckpointAndRetainsPeriodicInteriorChecks()
    {
        List<string> observedPhases = [];
        LocalExtremaDetector detector = new(phase => observedPhases.Add(phase));
        NumericResult<TurningPointResult> result = detector.Detect(
            CreateSeries(Enumerable.Repeat(3d, 1_025).ToArray()),
            new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode);
        Assert.Empty(result.Value.TurningPoints);
        Assert.Equal(2, observedPhases.Count(phase => phase == RunPhase));
        Assert.Equal(3, observedPhases.Count(phase => phase == PlateauPhase));
    }

    [Fact]
    public void MonotoneRunsUseRunStartChecksWithoutDuplicatePlateauChecks()
    {
        const int observationCount = 1_025;
        List<string> observedPhases = [];
        LocalExtremaDetector detector = new(phase => observedPhases.Add(phase));
        double[] values = Enumerable.Range(0, observationCount).Select(index => (double)index).ToArray();
        NumericResult<TurningPointResult> result = detector.Detect(CreateSeries(values), new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode);
        Assert.Empty(result.Value.TurningPoints);
        Assert.Equal(observationCount + 1, observedPhases.Count(phase => phase == RunPhase));
        Assert.DoesNotContain(PlateauPhase, observedPhases);
    }

    [Fact]
    public void CancellationIsObservedAtPeriodicCheckpointInsideLongPlateau()
    {
        using CancellationTokenSource cancellationSource = new();
        int plateauCheckpointCount = 0;
        LocalExtremaDetector detector = new(phase =>
        {
            if (phase == PlateauPhase && ++plateauCheckpointCount == 2)
            {
                cancellationSource.Cancel();
            }
        });
        NumericContext context = new(cancellationToken: cancellationSource.Token);

        NumericResult<TurningPointResult> result = detector.Detect(
            CreateSeries(Enumerable.Repeat(3d, 1_025).ToArray()),
            context);

        Assert.False(result.IsSuccess);
        Assert.Equal(AnalysisErrorCodes.CancellationRequested, result.ErrorCode);
        Assert.Equal(2, plateauCheckpointCount);
        Assert.False(result.TryGetValue(out _));
    }

    [Fact]
    public void AlternatingSequenceReturnsEveryStrictExtremumInChronologicalOrder()
    {
        TurningPoint[] events = Detect([0d, 1d, 0d, 1d, 0d, 1d, 0d]).Value.TurningPoints.ToArray();

        Assert.Equal(5, events.Length);
        AssertTurningPoint(events[0], TurningPointKind.Maximum, 1, 1, 1, 1d, 2, 2);
        AssertTurningPoint(events[1], TurningPointKind.Minimum, 2, 2, 2, 0d, 3, 3);
        AssertTurningPoint(events[2], TurningPointKind.Maximum, 3, 3, 3, 1d, 4, 4);
        AssertTurningPoint(events[3], TurningPointKind.Minimum, 4, 4, 4, 0d, 5, 5);
        AssertTurningPoint(events[4], TurningPointKind.Maximum, 5, 5, 5, 1d, 6, 6);
    }

    [Fact]
    public void ExactPlateausUseLowerMiddleAndRetainAllCoordinates()
    {
        TurningPoint evenMaximum = Detect([1d, 4d, 4d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(evenMaximum, TurningPointKind.Maximum, 1, 1, 2, 4d, 3, 3);

        TurningPoint oddMaximum = Detect([1d, 4d, 4d, 4d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(oddMaximum, TurningPointKind.Maximum, 2, 1, 3, 4d, 4, 4);

        TurningPoint evenMinimum = Detect([4d, 1d, 1d, 4d]).Value.TurningPoints.Single();
        AssertTurningPoint(evenMinimum, TurningPointKind.Minimum, 1, 1, 2, 1d, 3, 3);

        TurningPoint[] multiple = Detect([0d, 3d, 3d, 1d, 1d, 4d, 4d, 4d, 0d]).Value.TurningPoints.ToArray();
        Assert.Equal(3, multiple.Length);
        AssertTurningPoint(multiple[0], TurningPointKind.Maximum, 1, 1, 2, 3d, 3, 3);
        AssertTurningPoint(multiple[1], TurningPointKind.Minimum, 3, 3, 4, 1d, 5, 5);
        AssertTurningPoint(multiple[2], TurningPointKind.Maximum, 6, 5, 7, 4d, 8, 8);

        Assert.Empty(Detect([0d, 2d, 2d, 4d]).Value.TurningPoints);
        Assert.Empty(Detect([4d, 2d, 2d, 0d]).Value.TurningPoints);
    }

    [Fact]
    public void EndpointRunsAndMonotoneOrConstantRecordsHaveSuccessfulEmptyResults()
    {
        double[][] fixtures =
        [
            [1d, 2d, 3d, 4d],
            [4d, 3d, 2d, 1d],
            [2d, 2d, 2d, 2d],
            [-2d, -2d, -2d],
            [0d, 0d, 0d, 0d],
            [3d, 3d, 1d],
            [1d, 3d, 3d],
            [1d, 1d, 3d],
            [3d, 1d, 1d],
            [5d, 5d, 5d]
        ];

        foreach (double[] fixture in fixtures)
        {
            NumericResult<TurningPointResult> result = Detect(fixture);
            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode);
            Assert.Empty(result.Value.TurningPoints);
            Assert.Equal(0, result.Value.Diagnostics.EventCount);
            Assert.Equal(0, result.Value.Diagnostics.MaximumCount);
            Assert.Equal(0, result.Value.Diagnostics.MinimumCount);
            Assert.Equal(0, result.Value.Diagnostics.StrictExtremumCount);
            Assert.Equal(0, result.Value.Diagnostics.PlateauExtremumCount);
            Assert.True(result.Value.TurningPoints.IsEmpty);
            Assert.Equal(2L * fixture.Length, result.Value.Diagnostics.RealizedEstimatedWorkUnits);
        }

        TurningPoint[] endpointAndInterior = Detect([7d, 7d, 1d, 4d, 1d, 9d, 9d]).Value.TurningPoints.ToArray();
        Assert.Equal(3, endpointAndInterior.Length);
        AssertTurningPoint(endpointAndInterior[0], TurningPointKind.Minimum, 2, 2, 2, 1d, 3, 3);
        AssertTurningPoint(endpointAndInterior[1], TurningPointKind.Maximum, 3, 3, 3, 4d, 4, 4);
        AssertTurningPoint(endpointAndInterior[2], TurningPointKind.Minimum, 4, 4, 4, 1d, 5, 5);
    }

    [Fact]
    public void MixedSignedZeroPlateausPreserveRepresentativeValueBits()
    {
        TurningPoint maximum = Detect([-1d, -0d, +0d, -1d]).Value.TurningPoints.Single();
        AssertTurningPoint(maximum, TurningPointKind.Maximum, 1, 1, 2, -0d, 3, 3);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(maximum.Value));

        TurningPoint minimum = Detect([1d, +0d, -0d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(minimum, TurningPointKind.Minimum, 1, 1, 2, +0d, 3, 3);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(minimum.Value));

        TurningPoint representativeIsNotFirst = Detect([-1d, +0d, -0d, +0d, -1d]).Value.TurningPoints.Single();
        AssertTurningPoint(representativeIsNotFirst, TurningPointKind.Maximum, 2, 1, 3, -0d, 4, 4);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(representativeIsNotFirst.Value));
    }

    [Fact]
    public void ExtremeFiniteAndAdjacentRepresentableValuesUseComparisonsOnly()
    {
        TurningPoint maximum = Detect([-double.MaxValue, double.MaxValue, -double.MaxValue]).Value.TurningPoints.Single();
        AssertTurningPoint(maximum, TurningPointKind.Maximum, 1, 1, 1, double.MaxValue, 2, 2);

        TurningPoint minimum = Detect([double.MaxValue, -double.MaxValue, double.MaxValue]).Value.TurningPoints.Single();
        AssertTurningPoint(minimum, TurningPointKind.Minimum, 1, 1, 1, -double.MaxValue, 2, 2);

        double aboveOne = Math.BitIncrement(1d);
        Assert.Single(Detect([1d, aboveOne, 1d]).Value.TurningPoints);
        Assert.Single(Detect([double.Epsilon, 0d, double.Epsilon]).Value.TurningPoints);
        Assert.Single(Detect([-double.Epsilon, 0d, -double.Epsilon]).Value.TurningPoints);
        Assert.Single(Detect([Math.BitDecrement(double.MaxValue), double.MaxValue, Math.BitDecrement(double.MaxValue)]).Value.TurningPoints);

        double[] mixedScale = [-double.MaxValue, Math.ScaleB(1d, 900), -double.Epsilon];
        Assert.Single(Detect(mixedScale).Value.TurningPoints);
    }

    [Fact]
    public void ImpulseStepAndSampledSinusoidHaveLiteralObservedExtrema()
    {
        TurningPoint impulse = Detect([0d, 0d, 4d, 0d, 0d]).Value.TurningPoints.Single();
        AssertTurningPoint(impulse, TurningPointKind.Maximum, 2, 2, 2, 4d, 3, 3);

        TurningPoint stepMaximum = Detect([0d, 0d, 1d, 1d, 1d, 0d, 0d]).Value.TurningPoints.Single();
        AssertTurningPoint(stepMaximum, TurningPointKind.Maximum, 3, 2, 4, 1d, 5, 5);

        double[] sampledSinusoid = [0d, 1d, 0d, -1d, 0d, 1d, 0d, -1d, 0d];
        TurningPoint[] sinusoidEvents = Detect(sampledSinusoid).Value.TurningPoints.ToArray();
        Assert.Equal(4, sinusoidEvents.Length);
        AssertTurningPoint(sinusoidEvents[0], TurningPointKind.Maximum, 1, 1, 1, 1d, 2, 2);
        AssertTurningPoint(sinusoidEvents[1], TurningPointKind.Minimum, 3, 3, 3, -1d, 4, 4);
        AssertTurningPoint(sinusoidEvents[2], TurningPointKind.Maximum, 5, 5, 5, 1d, 6, 6);
        AssertTurningPoint(sinusoidEvents[3], TurningPointKind.Minimum, 7, 7, 7, -1d, 8, 8);
    }

    [Fact]
    public void InputValidationUsesStableFailuresAndRequiresUniformFiniteThreeSampleRecords()
    {
        LocalExtremaDetector detector = new();
        NumericContext context = new();
        Assert.Throws<ArgumentNullException>(() => detector.Detect(null!, context));
        Assert.Throws<ArgumentNullException>(() => detector.Detect(CreateSeries([1d, 2d, 1d]), null!));

        NumericResult<TurningPointResult> tooShort = detector.Detect(CreateSeries([1d, 2d]), context);
        AssertFailure(tooShort, AnalysisErrorCodes.InsufficientSamples);

        SampledSeries timestamped = new(
            [1d, 2d, 1d],
            TimeAxis.FromTimestamps([DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1), DateTimeOffset.UnixEpoch.AddSeconds(2)]),
            "unit");
        AssertFailure(detector.Detect(timestamped, context), AnalysisErrorCodes.InvalidAxisKind);

        foreach (double nonFinite in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            SampledSeries permissive = CreateSeries([0d, nonFinite, 0d]);
            AssertFailure(detector.Detect(permissive, context), AnalysisErrorCodes.NonFiniteInput);
        }
    }

    [Fact]
    public void DiagnosticsDescribeUnitsPoliciesWorkAndMemoryEstimates()
    {
        SampledSeries input = CreateSeries([0d, 3d, 0d, 1d], interval: 0.25, intervalUnit: "seconds", valueUnit: "volts");
        TurningPointResult result = new LocalExtremaDetector().Detect(input, new NumericContext()).Value;
        TurningPointDiagnostics diagnostics = result.Diagnostics;

        Assert.Equal(4, diagnostics.InputObservationCount);
        Assert.Equal(2, diagnostics.EventCount);
        Assert.Equal(1, diagnostics.MaximumCount);
        Assert.Equal(1, diagnostics.MinimumCount);
        Assert.Equal(2, diagnostics.StrictExtremumCount);
        Assert.Equal(0, diagnostics.PlateauExtremumCount);
        Assert.Equal("volts", diagnostics.InputValueUnit);
        Assert.Equal(0.25, diagnostics.SampleInterval);
        Assert.Equal("seconds", diagnostics.SampleIntervalUnit);
        Assert.Equal(MissingValuePolicy.AllowMissing, diagnostics.MissingValuePolicy);
        Assert.Equal(InfiniteValuePolicy.AllowInfinity, diagnostics.InfiniteValuePolicy);
        Assert.Contains("input-local", diagnostics.CoordinateConvention, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("right outer-neighbor", diagnostics.ConfirmationAvailabilityConvention, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not incremental", diagnostics.ConfirmationAvailabilityConvention, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(4 * input.Count - 4, diagnostics.PreflightEstimatedWorkUnits);
        Assert.Equal(2 * input.Count + 2 * result.TurningPoints.Length, diagnostics.RealizedEstimatedWorkUnits);
        Assert.Equal(diagnostics.RealizedEstimatedWorkUnits, diagnostics.EstimatedWorkUnits);
        Assert.Equal(1, diagnostics.WorkEstimateVersion);
        Assert.Equal(1, diagnostics.MemoryEstimateVersion);
        Assert.True(diagnostics.EstimatedAdditionalMemoryBytes > 0);
        Assert.Equal(diagnostics.TurningPointSizeBytes, System.Runtime.CompilerServices.Unsafe.SizeOf<TurningPoint>());
    }

    [Fact]
    public void PrefixResultsContainExactlyThePreviouslyConfirmedCompleteEvents()
    {
        double[][] prefixes =
        [
            [0d, 3d, 3d],
            [0d, 3d, 3d, 1d],
            [0d, 3d, 3d, 4d],
            [0d, 3d, 3d, 1d, 1d, 4d, 4d, 4d, 0d],
            [-1d, +0d, -0d, +0d, -1d, -2d]
        ];

        foreach (double[] values in prefixes)
        {
            TurningPoint[] full = Detect(values).Value.TurningPoints.ToArray();
            for (int end = 2; end < values.Length; end++)
            {
                TurningPoint[] prefix = Detect(values[..(end + 1)]).Value.TurningPoints.ToArray();
                TurningPoint[] available = full.Where(turningPoint => turningPoint.ConfirmationIndex <= end).ToArray();
                AssertCompleteEventsEqual(available, prefix);
            }
        }

        Assert.Empty(Detect([0d, 3d, 3d]).Value.TurningPoints);
        TurningPoint confirmed = Detect([0d, 3d, 3d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(confirmed, TurningPointKind.Maximum, 1, 1, 2, 3d, 3, 3);
        Assert.Empty(Detect([0d, 3d, 3d, 4d]).Value.TurningPoints);
    }

    [Fact]
    public void ConfirmedEventsAreInvariantToLaterObservationsAndPlateausWaitForFirstUnequalNeighbor()
    {
        TurningPoint first = Detect([0d, 5d, 0d, -100d, 100d, -200d]).Value.TurningPoints.First();
        TurningPoint changedFuture = Detect([0d, 5d, 0d, 100d, -100d, 200d]).Value.TurningPoints.First();
        AssertTurningPoint(first, TurningPointKind.Maximum, 1, 1, 1, 5d, 2, 2);
        AssertTurningPoint(changedFuture, TurningPointKind.Maximum, 1, 1, 1, 5d, 2, 2);

        Assert.Empty(Detect([0d, 4d, 4d]).Value.TurningPoints);
        TurningPoint extended = Detect([0d, 4d, 4d, 4d, 1d]).Value.TurningPoints.Single();
        AssertTurningPoint(extended, TurningPointKind.Maximum, 2, 1, 3, 4d, 4, 4);
    }

    [Fact]
    public void LongInteriorPlateauExtensionUsesLowerMiddleAndFirstRightNeighborConfirmation()
    {
        double[] shorter = new double[602];
        shorter[0] = 0d;
        Array.Fill(shorter, 4d, 1, 600);
        shorter[^1] = 0d;
        TurningPoint shortEvent = Detect(shorter).Value.TurningPoints.Single();
        AssertTurningPoint(shortEvent, TurningPointKind.Maximum, 300, 1, 600, 4d, 601, 601);

        double[] longer = new double[802];
        longer[0] = 0d;
        Array.Fill(longer, 4d, 1, 800);
        longer[^1] = 0d;
        TurningPoint longEvent = Detect(longer).Value.TurningPoints.Single();
        AssertTurningPoint(longEvent, TurningPointKind.Maximum, 400, 1, 800, 4d, 801, 801);
    }

    [Fact]
    public void LiteralSmaMappedCoordinatesRemainDistinctForWidthsTwoThreeAndFive()
    {
        double[] values = [0d, 0d, 0d, 0d, 0d, 10d, 0d, 0d, 0d, 0d, 0d];
        SampledSeries input = CreateSeries(values);
        (int Width, ISignalSmoother Smoother, int Representative, int Start, int End, int Confirmation, double Value)[] cases =
        [
            (1, new IdentitySmoother(), 5, 5, 5, 6, 10d),
            (2, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2)), 5, 5, 6, 7, 5d),
            (3, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3)), 6, 5, 7, 8, 10d / 3d),
            (5, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(5)), 7, 5, 9, 10, 2d)
        ];

        foreach ((int width, ISignalSmoother smoother, int expectedRepresentative, int expectedStart, int expectedEnd, int expectedConfirmation, double expectedValue) in cases)
        {
            SampledSeries transformed = smoother.Smooth(input, new NumericContext()).Value.SmoothedSeries;
            TurningPoint turningPoint = new LocalExtremaDetector().Detect(transformed, new NumericContext()).Value.TurningPoints.Single();
            int upstreamOffset = width - 1;

            AssertTurningPoint(
                turningPoint,
                TurningPointKind.Maximum,
                expectedRepresentative - upstreamOffset,
                expectedStart - upstreamOffset,
                expectedEnd - upstreamOffset,
                expectedValue,
                expectedConfirmation - upstreamOffset,
                expectedConfirmation - upstreamOffset);
            Assert.Equal(expectedRepresentative, turningPoint.RepresentativeIndex + upstreamOffset);
            Assert.Equal(expectedStart, turningPoint.PlateauStartIndex + upstreamOffset);
            Assert.Equal(expectedEnd, turningPoint.PlateauEndIndex + upstreamOffset);
            Assert.Equal(expectedConfirmation, turningPoint.ConfirmationIndex + upstreamOffset);
            Assert.Equal(expectedConfirmation, turningPoint.AvailabilityIndex + upstreamOffset);
        }
    }

    [Fact]
    public void DeterministicRandomCasesMatchIndependentRepresentativeEnumerationReference()
    {
        double[] alphabet =
        [
            -double.MaxValue,
            -1d,
            -double.Epsilon,
            -0d,
            +0d,
            double.Epsilon,
            Math.BitIncrement(1d),
            1d,
            double.MaxValue
        ];
        Random random = new(0x54_7a);

        for (int caseIndex = 0; caseIndex < 600; caseIndex++)
        {
            int count = random.Next(3, 32);
            double[] values = new double[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = random.Next(5) == 0
                    ? Math.ScaleB(random.Next(2) == 0 ? -1d : 1d, random.Next(-1_074, 1_024))
                    : alphabet[random.Next(alphabet.Length)];
            }

            TurningPoint[] expected = EnumerateReference(values);
            TurningPoint[] actual = Detect(values).Value.TurningPoints.ToArray();
            AssertCompleteEventsEqual(expected, actual);
        }
    }

    [Fact]
    public void ResourcePreflightUsesWorstCaseEventCountAndWholeMiBMemoryBudget()
    {
        double[] monotone = Enumerable.Range(0, 17).Select(index => (double)index).ToArray();
        long work = LocalExtremaDetector.EstimatePreflightWorkUnits(monotone.Length);
        Assert.Equal(4L * monotone.Length - 4, work);
        Assert.Equal(2L * monotone.Length, LocalExtremaDetector.EstimateRealizedWorkUnits(monotone.Length, 0));
        Assert.Equal(4L * monotone.Length - 4, LocalExtremaDetector.EstimateRealizedWorkUnits(monotone.Length, monotone.Length - 2));
        Assert.True(Detect(monotone, new NumericContext(budget: new NumericBudget((int)work, 1, null))).IsSuccess);
        AssertFailure(
            Detect(monotone, new NumericContext(budget: new NumericBudget((int)work - 1, 1, null))),
            AnalysisErrorCodes.ResourceBudgetExceeded);

        long memory = LocalExtremaDetector.EstimateAdditionalMemoryBytes(monotone.Length);
        Assert.True(memory > 0);
        Assert.Equal(4_096L + (2L * (monotone.Length - 2) * System.Runtime.CompilerServices.Unsafe.SizeOf<TurningPoint>()), memory);
        int minimumMiB = checked((int)((memory + 1_048_575L) / 1_048_576L));
        Assert.True(Detect(monotone, new NumericContext(budget: new NumericBudget((int)work, minimumMiB, null))).IsSuccess);

        double[] memoryBoundarySignal = Enumerable.Range(0, 30_000).Select(index => (double)index).ToArray();
        long boundaryMemory = LocalExtremaDetector.EstimateAdditionalMemoryBytes(memoryBoundarySignal.Length);
        Assert.True(boundaryMemory > 1_048_576L);
        AssertFailure(
            Detect(memoryBoundarySignal, new NumericContext(budget: new NumericBudget(int.MaxValue, 1, null))),
            AnalysisErrorCodes.ResourceBudgetExceeded);
        Assert.True(Detect(memoryBoundarySignal, new NumericContext(budget: new NumericBudget(int.MaxValue, 2, null))).IsSuccess);

        SampledSeries nonFinite = CreateSeries([0d, double.NaN, 0d]);
        NumericResult<TurningPointResult> budgetBeforeFiniteCheck = new LocalExtremaDetector().Detect(
            nonFinite,
            new NumericContext(budget: new NumericBudget(1, minimumMiB, null)));
        AssertFailure(budgetBeforeFiniteCheck, AnalysisErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void MaximumSupportedEstimatorInputsUseSafeWidenedArithmetic()
    {
        int size = System.Runtime.CompilerServices.Unsafe.SizeOf<TurningPoint>();
        long maximumWork = LocalExtremaDetector.EstimatePreflightWorkUnits(int.MaxValue);
        long maximumMemory = LocalExtremaDetector.EstimateAdditionalMemoryBytes(int.MaxValue);
        Assert.Equal(4L * int.MaxValue - 4, maximumWork);
        Assert.Equal(4_096L + (2L * (int.MaxValue - 2L) * size), maximumMemory);
        Assert.True(maximumWork < long.MaxValue);
        Assert.True(maximumMemory < long.MaxValue);
        Assert.Equal(long.MaxValue, LocalExtremaDetector.EstimatePreflightWorkUnits(2));
        Assert.Equal(long.MaxValue, LocalExtremaDetector.EstimateAdditionalMemoryBytes(2));
        long maximumElementMemory = LocalExtremaDetector.EstimateAdditionalMemoryBytes(int.MaxValue, int.MaxValue);
        Assert.Equal(4_096L + (2L * (int.MaxValue - 2L) * int.MaxValue), maximumElementMemory);
        Assert.True(maximumElementMemory < long.MaxValue);
    }

    [Fact]
    public void CancellationAndElapsedTimeFailAtomicallyAtDeterministicCheckpoints()
    {
        using CancellationTokenSource preCancelledSource = new();
        preCancelledSource.Cancel();
        AssertFailure(
            Detect([0d, 1d, 0d], new NumericContext(cancellationToken: preCancelledSource.Token)),
            AnalysisErrorCodes.CancellationRequested);

        using CancellationTokenSource validationSource = new();
        int validationCheckCount = 0;
        LocalExtremaDetector duringValidation = new(phase =>
        {
            if (phase == ValidationPhase && ++validationCheckCount == 2)
            {
                validationSource.Cancel();
            }
        });
        AssertFailure(
            duringValidation.Detect(CreateSeries(Enumerable.Repeat(1d, 600).ToArray()), new NumericContext(cancellationToken: validationSource.Token)),
            AnalysisErrorCodes.CancellationRequested);

        using CancellationTokenSource plateauSource = new();
        int plateauCheckCount = 0;
        LocalExtremaDetector insidePlateau = new(phase =>
        {
            if (phase == PlateauPhase && ++plateauCheckCount == 2)
            {
                plateauSource.Cancel();
            }
        });
        AssertFailure(
            insidePlateau.Detect(CreateSeries(Enumerable.Repeat(3d, 1_000).ToArray()), new NumericContext(cancellationToken: plateauSource.Token)),
            AnalysisErrorCodes.CancellationRequested);

        using CancellationTokenSource eventSource = new();
        int eventCheckCount = 0;
        LocalExtremaDetector afterFirstEvent = new(phase =>
        {
            if (phase == EventPhase && ++eventCheckCount == 2)
            {
                eventSource.Cancel();
            }
        });
        AssertFailure(
            afterFirstEvent.Detect(CreateSeries([0d, 2d, 0d, 2d, 0d]), new NumericContext(cancellationToken: eventSource.Token)),
            AnalysisErrorCodes.CancellationRequested);

        using CancellationTokenSource finalSource = new();
        bool reachedFinalPublication = false;
        LocalExtremaDetector finalCancellation = new(phase =>
        {
            if (phase == FinalPublicationPhase)
            {
                reachedFinalPublication = true;
                finalSource.Cancel();
            }
        });
        AssertFailure(
            finalCancellation.Detect(CreateSeries([0d, 2d, 0d]), new NumericContext(cancellationToken: finalSource.Token)),
            AnalysisErrorCodes.CancellationRequested);
        Assert.True(reachedFinalPublication);

        LocalExtremaDetector expiredAtEntry = new(null, _ => TimeSpan.FromSeconds(1));
        AssertFailure(
            expiredAtEntry.Detect(CreateSeries([0d, 2d, 0d]), new NumericContext(budget: new NumericBudget(100, 1, TimeSpan.FromMilliseconds(1)))),
            AnalysisErrorCodes.TimeBudgetExceeded);

        LocalExtremaDetector expiresDuringScan = new(null, phase => phase == RunPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        AssertFailure(
            expiresDuringScan.Detect(CreateSeries([0d, 2d, 0d]), new NumericContext(budget: new NumericBudget(100, 1, TimeSpan.FromMilliseconds(1)))),
            AnalysisErrorCodes.TimeBudgetExceeded);

        LocalExtremaDetector expiresInsidePlateau = new(null, phase => phase == PlateauPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        AssertFailure(
            expiresInsidePlateau.Detect(CreateSeries(Enumerable.Repeat(3d, 1_000).ToArray()), new NumericContext(budget: new NumericBudget(10_000, 1, TimeSpan.FromMilliseconds(1)))),
            AnalysisErrorCodes.TimeBudgetExceeded);

        LocalExtremaDetector expiresAtPublication = new(null, phase => phase == FinalPublicationPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        AssertFailure(
            expiresAtPublication.Detect(CreateSeries([0d, 2d, 0d]), new NumericContext(budget: new NumericBudget(100, 1, TimeSpan.FromMilliseconds(1)))),
            AnalysisErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void SuccessfulImmutableResultIsBuiltBeforeFinalCheckpoint()
    {
        bool resultWasAlreadyConstructedAtFinalCheckpoint = false;
        LocalExtremaDetector detector = new(phase =>
        {
            if (phase == FinalPublicationPhase)
            {
                resultWasAlreadyConstructedAtFinalCheckpoint = true;
            }
        });

        NumericResult<TurningPointResult> result = detector.Detect(CreateSeries([0d, 2d, 0d]), new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.True(resultWasAlreadyConstructedAtFinalCheckpoint);
        ImmutableArray<TurningPoint> published = result.Value.TurningPoints;
        Assert.Throws<NotSupportedException>(() => ((IList<TurningPoint>)published).Add(default));
        Assert.Equal(2d, result.Value.TurningPoints[0].Value);
    }

    [Fact]
    public void ConcurrentCallsMatchCompleteSequentialEvents()
    {
        LocalExtremaDetector detector = new();
        SampledSeries input = CreateSeries([0d, 3d, 3d, 1d, 1d, 4d, 4d, 4d, 0d]);
        long[] inputBits = input.Values.Select(BitConverter.DoubleToInt64Bits).ToArray();
        NumericResult<TurningPointResult> expectedResult = detector.Detect(input, new NumericContext());
        Assert.True(expectedResult.IsSuccess, expectedResult.IsSuccess ? string.Empty : expectedResult.ErrorCode);
        Assert.Empty(expectedResult.Warnings);
        TurningPointResult expected = expectedResult.Value;
        TurningPointResult[] concurrent = new TurningPointResult[12];

        Parallel.For(0, concurrent.Length, index =>
        {
            NumericResult<TurningPointResult> result = detector.Detect(input, new NumericContext());
            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorCode);
            Assert.Empty(result.Warnings);
            concurrent[index] = result.Value;
        });

        foreach (TurningPointResult result in concurrent)
        {
            AssertCompleteEventsEqual(expected.TurningPoints, result.TurningPoints);
            AssertTurningPointDiagnosticsEqual(expected.Diagnostics, result.Diagnostics);
        }

        Assert.Equal(inputBits, input.Values.Select(BitConverter.DoubleToInt64Bits));
    }

    private static void AssertTurningPointDiagnosticsEqual(TurningPointDiagnostics expected, TurningPointDiagnostics actual)
    {
        Assert.Equal(expected.AlgorithmDescriptor.Id, actual.AlgorithmDescriptor.Id);
        Assert.Equal(expected.InputObservationCount, actual.InputObservationCount);
        Assert.Equal(expected.EventCount, actual.EventCount);
        Assert.Equal(expected.MaximumCount, actual.MaximumCount);
        Assert.Equal(expected.MinimumCount, actual.MinimumCount);
        Assert.Equal(expected.StrictExtremumCount, actual.StrictExtremumCount);
        Assert.Equal(expected.PlateauExtremumCount, actual.PlateauExtremumCount);
        Assert.Equal(expected.InputValueUnit, actual.InputValueUnit);
        Assert.Equal(expected.SampleInterval, actual.SampleInterval);
        Assert.Equal(expected.SampleIntervalUnit, actual.SampleIntervalUnit);
        Assert.Equal(expected.MissingValuePolicy, actual.MissingValuePolicy);
        Assert.Equal(expected.InfiniteValuePolicy, actual.InfiniteValuePolicy);
        Assert.Equal(expected.CoordinateConvention, actual.CoordinateConvention);
        Assert.Equal(expected.ConfirmationAvailabilityConvention, actual.ConfirmationAvailabilityConvention);
        Assert.Equal(expected.TurningPointSizeBytes, actual.TurningPointSizeBytes);
        Assert.Equal(expected.PreflightEstimatedWorkUnits, actual.PreflightEstimatedWorkUnits);
        Assert.Equal(expected.RealizedEstimatedWorkUnits, actual.RealizedEstimatedWorkUnits);
        Assert.Equal(expected.EstimatedWorkUnits, actual.EstimatedWorkUnits);
        Assert.Equal(expected.EstimatedAdditionalMemoryBytes, actual.EstimatedAdditionalMemoryBytes);
    }

    [Fact]
    public void IdentityAndTrailingSmaPreserveLocalDetectionAndExplicitInputCoordinateMapping()
    {
        double[] values = [0d, 1d, 2d, 3d, 4d, 3d, 2d, 1d, 0d];
        SampledSeries input = CreateSeries(values);
        double[][] additionalSignals =
        [
            [0d, 0d, 0d, 5d, 0d, 0d, 0d, 0d, 0d],
            [0d, 0d, 1d, 1d, 1d, 0d, 0d, 0d, 0d],
            [0d, 1d, 0d, -1d, 0d, 1d, 0d, -1d, 0d]
        ];
        NumericContext context = new();
        (int Width, ISignalSmoother Smoother)[] smoothers =
        [
            (1, new IdentitySmoother()),
            (2, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(2))),
            (3, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3))),
            (5, new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(5)))
        ];

        foreach ((int width, ISignalSmoother smoother) in smoothers)
        {
            SmoothingResult smoothed = smoother.Smooth(input, context).Value;
            TurningPointResult localResult = new LocalExtremaDetector().Detect(smoothed.SmoothedSeries, context).Value;
            int offset = width - 1;
            TurningPoint[] mappedFull = MapEvents(localResult.TurningPoints, offset);
            Assert.NotEmpty(mappedFull);

            foreach (double[] signal in additionalSignals)
            {
                SampledSeries analyticalInput = CreateSeries(signal);
                SampledSeries transformed = smoother.Smooth(analyticalInput, context).Value.SmoothedSeries;
                TurningPoint[] expected = EnumerateReference(transformed.Values.ToArray());
                TurningPoint[] actual = new LocalExtremaDetector().Detect(transformed, context).Value.TurningPoints.ToArray();
                AssertCompleteEventsEqual(expected, actual);
            }
            foreach (int coordinate in mappedFull.SelectMany(turningPoint => new[]
                {
                    turningPoint.RepresentativeIndex,
                    turningPoint.PlateauStartIndex,
                    turningPoint.PlateauEndIndex,
                    turningPoint.ConfirmationIndex,
                    turningPoint.AvailabilityIndex
                }))
            {
                Assert.InRange(coordinate, 0, input.Count - 1);
            }

            for (int prefixCount = width + 2; prefixCount <= input.Count; prefixCount++)
            {
                SampledSeries inputPrefix = CreateSeries(values[..prefixCount]);
                SmoothingResult smoothedPrefix = smoother.Smooth(inputPrefix, context).Value;
                TurningPoint[] mappedPrefix = MapEvents(
                    new LocalExtremaDetector().Detect(smoothedPrefix.SmoothedSeries, context).Value.TurningPoints,
                    offset);
                TurningPoint[] previouslyConfirmed = mappedFull
                    .Where(turningPoint => turningPoint.ConfirmationIndex < prefixCount)
                    .ToArray();
                AssertCompleteEventsEqual(previouslyConfirmed, mappedPrefix);
            }

            SampledSeries ramp = CreateSeries(Enumerable.Range(0, values.Length).Select(index => (double)index).ToArray());
            SmoothingResult smoothRamp = smoother.Smooth(ramp, context).Value;
            Assert.Empty(new LocalExtremaDetector().Detect(smoothRamp.SmoothedSeries, context).Value.TurningPoints);

            SampledSeries constant = CreateSeries(Enumerable.Repeat(2d, values.Length).ToArray());
            SmoothingResult smoothConstant = smoother.Smooth(constant, context).Value;
            Assert.Empty(new LocalExtremaDetector().Detect(smoothConstant.SmoothedSeries, context).Value.TurningPoints);
        }
    }

    private static NumericResult<TurningPointResult> Detect(double[] values, NumericContext? context = null)
    {
        return new LocalExtremaDetector().Detect(CreateSeries(values), context ?? new NumericContext());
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

    private static TurningPoint[] EnumerateReference(double[] values)
    {
        List<TurningPoint> reference = [];
        for (int candidate = 1; candidate < values.Length - 1; candidate++)
        {
            double candidateValue = values[candidate];
            int start = candidate;
            int end = candidate;
            while (start > 0 && values[start - 1] == candidateValue)
            {
                start--;
            }

            while (end < values.Length - 1 && values[end + 1] == candidateValue)
            {
                end++;
            }

            int representative = start + ((end - start) / 2);
            if (candidate != representative || start == 0 || end == values.Length - 1)
            {
                continue;
            }

            TurningPointKind? kind = values[start - 1] < candidateValue && candidateValue > values[end + 1]
                ? TurningPointKind.Maximum
                : values[start - 1] > candidateValue && candidateValue < values[end + 1]
                    ? TurningPointKind.Minimum
                    : null;
            if (kind.HasValue)
            {
                reference.Add(new TurningPoint(
                    kind.Value,
                    representative,
                    values[representative],
                    start,
                    end,
                    end + 1,
                    end + 1));
            }
        }

        return reference.ToArray();
    }

    private static TurningPoint[] MapEvents(ImmutableArray<TurningPoint> events, int offset)
    {
        return events.Select(turningPoint => new TurningPoint(
            turningPoint.Kind,
            turningPoint.RepresentativeIndex + offset,
            turningPoint.Value,
            turningPoint.PlateauStartIndex + offset,
            turningPoint.PlateauEndIndex + offset,
            turningPoint.ConfirmationIndex + offset,
            turningPoint.AvailabilityIndex + offset)).ToArray();
    }

    private static void AssertTurningPoint(
        TurningPoint actual,
        TurningPointKind kind,
        int representative,
        int plateauStart,
        int plateauEnd,
        double value,
        int confirmation,
        int availability)
    {
        Assert.Equal(kind, actual.Kind);
        Assert.Equal(representative, actual.RepresentativeIndex);
        Assert.Equal(plateauStart, actual.PlateauStartIndex);
        Assert.Equal(plateauEnd, actual.PlateauEndIndex);
        Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(actual.Value));
        Assert.Equal(confirmation, actual.ConfirmationIndex);
        Assert.Equal(availability, actual.AvailabilityIndex);
    }

    private static void AssertCompleteEventsEqual(IReadOnlyList<TurningPoint> expected, IReadOnlyList<TurningPoint> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            AssertTurningPoint(
                actual[i],
                expected[i].Kind,
                expected[i].RepresentativeIndex,
                expected[i].PlateauStartIndex,
                expected[i].PlateauEndIndex,
                expected[i].Value,
                expected[i].ConfirmationIndex,
                expected[i].AvailabilityIndex);
        }
    }

    private static void AssertFailure(NumericResult<TurningPointResult> result, string code)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.ErrorCode);
        Assert.False(result.TryGetValue(out _));
    }

}
