using System.Collections;
using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Tests.Harmonic;

public class HarmonicModelEvaluatorTests
{
    private readonly HarmonicModelEvaluator _evaluator = new();

    [Fact]
    public void Evaluate_InterceptOnlyAtTrainingBoundariesAndCenter()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 5, intercept: 2.75);

        AssertSuccess(2.75, _evaluator.Evaluate(model, 0, new NumericContext()));
        AssertSuccess(2.75, _evaluator.Evaluate(model, 2, new NumericContext()));
        AssertSuccess(2.75, _evaluator.Evaluate(model, 4, new NumericContext()));
    }

    [Fact]
    public void Evaluate_TrendAtFractionalCoordinateUsesCenteredSampleIndex()
    {
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 4,
            interval: 0.125,
            intervalUnit: "seconds",
            valueUnit: "mV",
            intercept: 3,
            trend: 0.5);

        NumericResult<double> result = _evaluator.Evaluate(model, 1.25, new NumericContext());

        AssertSuccess(2.875, result);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void EvaluateMany_MultipleHarmonicsPreservesOrderDuplicatesAndUnits()
    {
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 6,
            interval: 2.5,
            intervalUnit: "milliseconds",
            valueUnit: "volts",
            intercept: -0.75,
            trend: 0.125,
            harmonics:
            [
                new HarmonicModelComponent(0.1875, 1.25, -0.5),
                new HarmonicModelComponent(0.0625, -2, 0.75),
            ]);
        double[] coordinates = [5, 0, 2.5, 0];

        NumericResult<HarmonicEvaluationResult> result = _evaluator.EvaluateMany(model, coordinates, new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.True(coordinates.SequenceEqual(result.Value.SampleIndices));
        Assert.Equal("volts", result.Value.ValueUnit);
        Assert.Equal(model.Descriptor.ModelTypeId, result.Value.ModelTypeId);
        Assert.Equal(model.Descriptor.SchemaVersion, result.Value.ModelSchemaVersion);
        Assert.Equal(0, result.Value.ExtrapolatedCoordinateCount);
        Assert.Empty(result.Warnings);

        for (int i = 0; i < coordinates.Length; i++)
        {
            Assert.Equal(IndependentValue(model.Parameters, coordinates[i]), result.Value.Values[i], precision: 12);
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Evaluate_FractionalCoordinatesMatchIndependentHarmonicEquation(int sampleCount)
    {
        HarmonicModelSnapshot model = CreateModel(
            sampleCount,
            intercept: 1.25,
            trend: -0.0625,
            harmonics: [new HarmonicModelComponent(0.09375, 2.5, -1.125)]);
        double coordinate = (sampleCount - 1) / 2d + 0.375;

        NumericResult<double> result = _evaluator.Evaluate(model, coordinate, new NumericContext());

        AssertSuccess(IndependentValue(model.Parameters, coordinate), result);
    }

    [Fact]
    public void EvaluateMany_RejectsOutOfRangeByDefaultAndAllowsExplicitMathematicalExtrapolation()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 4, intercept: 2, trend: 0.5);
        double[] coordinates = [-0.5, 4.5];

        NumericResult<HarmonicEvaluationResult> rejected = _evaluator.EvaluateMany(model, coordinates, new NumericContext());
        AssertFailure(rejected, HarmonicModelErrorCodes.ExtrapolationNotAllowed);

        NumericResult<HarmonicEvaluationResult> allowed = _evaluator.EvaluateMany(
            model,
            coordinates,
            new NumericContext(),
            new HarmonicEvaluationOptions(allowExtrapolation: true));

        Assert.True(allowed.IsSuccess, allowed.IsSuccess ? string.Empty : allowed.ErrorMessage);
        Assert.Equal(2, allowed.Value.ExtrapolatedCoordinateCount);
        Assert.True(new[] { 1d, 3.5d }.SequenceEqual(allowed.Value.Values));
        Assert.Contains(allowed.Warnings, warning => warning.Code == HarmonicModelErrorCodes.ExtrapolationEvaluated);
        Assert.Contains(allowed.Warnings, warning => warning.Message.Contains("no predictive accuracy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EvaluateMany_EnforcesClosedTrainingIntervalAtAdjacentRepresentableCoordinates()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 4, intercept: 2);

        AssertSuccess(2, _evaluator.Evaluate(model, Math.BitIncrement(0d), new NumericContext()));
        AssertSuccess(2, _evaluator.Evaluate(model, 3, new NumericContext()));
        AssertFailure(
            _evaluator.Evaluate(model, Math.BitDecrement(0d), new NumericContext()),
            HarmonicModelErrorCodes.ExtrapolationNotAllowed);
        AssertFailure(
            _evaluator.Evaluate(model, Math.BitIncrement(3d), new NumericContext()),
            HarmonicModelErrorCodes.ExtrapolationNotAllowed);
    }

    [Fact]
    public void Evaluate_ScalarExtrapolationReturnsTheSameWarning()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 2, intercept: 4);

        NumericResult<double> result = _evaluator.Evaluate(
            model,
            2,
            new NumericContext(),
            new HarmonicEvaluationOptions(allowExtrapolation: true));

        AssertSuccess(4, result);
        Assert.Contains(result.Warnings, warning => warning.Code == HarmonicModelErrorCodes.ExtrapolationEvaluated);
    }

    [Fact]
    public void EvaluateMany_RejectsNonfiniteCoordinatesAndReturnsNoPartialResult()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 3, intercept: 1);

        AssertFailure(_evaluator.Evaluate(model, double.NaN, new NumericContext()), HarmonicModelErrorCodes.InvalidCoordinate);
        AssertFailure(_evaluator.EvaluateMany(model, [0, double.PositiveInfinity], new NumericContext()), HarmonicModelErrorCodes.InvalidCoordinate);
        AssertFailure(_evaluator.EvaluateMany(model, [0, double.NegativeInfinity], new NumericContext()), HarmonicModelErrorCodes.InvalidCoordinate);
    }

    [Fact]
    public void EvaluateMany_EmptyBatchReturnsImmutableEmptyArrays()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 3, intercept: 1);

        NumericResult<HarmonicEvaluationResult> result = _evaluator.EvaluateMany(model, Array.Empty<double>(), new NumericContext());

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.Empty(result.Value.SampleIndices);
        Assert.Empty(result.Value.Values);
        Assert.Equal(0, result.Value.ExtrapolatedCoordinateCount);
        Assert.False(result.Value.SampleIndices.IsDefault);
        Assert.False(result.Value.Values.IsDefault);
    }

    [Fact]
    public void EvaluateMany_ReturnsImmutableCopiedCoordinatesAndValues()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 5, intercept: 1.5);
        double[] coordinates = [3, 1];

        NumericResult<HarmonicEvaluationResult> result = _evaluator.EvaluateMany(model, coordinates, new NumericContext());
        coordinates[0] = 99;

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.True(new[] { 3d, 1d }.SequenceEqual(result.Value.SampleIndices));
        Assert.True(new[] { 1.5d, 1.5d }.SequenceEqual(result.Value.Values));
        Assert.Throws<NotSupportedException>(() => ((IList<double>)result.Value.SampleIndices)[0] = 99);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)result.Value.Values)[0] = 99);
    }

    [Fact]
    public void Evaluate_ReducesCyclesAndRejectsAtAndAboveTheTwoToThe52Boundary()
    {
        const double maximumCycles = 4_503_599_627_370_496d;
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 1,
            harmonics: [new HarmonicModelComponent(0.25, 1, 0)]);
        HarmonicEvaluationOptions extrapolate = new(allowExtrapolation: true);
        double immediatelyBelow = Math.BitDecrement(maximumCycles);
        double belowCoordinate = immediatelyBelow / 0.25;

        NumericResult<double> below = _evaluator.Evaluate(model, belowCoordinate, new NumericContext(), extrapolate);
        double expected = Math.Cos(2 * Math.PI * ExactFractionalProduct(0.25, belowCoordinate));
        AssertSuccess(expected, below);
        AssertSuccess(
            expected,
            _evaluator.Evaluate(model, -belowCoordinate, new NumericContext(), extrapolate));
        AssertFailure(
            _evaluator.Evaluate(model, maximumCycles / 0.25, new NumericContext(), extrapolate),
            HarmonicModelErrorCodes.NumericalFailure);
        AssertFailure(
            _evaluator.Evaluate(model, Math.BitIncrement(maximumCycles) / 0.25, new NumericContext(), extrapolate),
            HarmonicModelErrorCodes.NumericalFailure);
    }

    [Fact]
    public void Evaluate_LargeCoordinatesAndNonBinaryFrequencyMatchExactProductPhaseReference()
    {
        const double frequency = 0.1;
        double coordinate = Math.ScaleB(1d, 40);
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 1,
            harmonics: [new HarmonicModelComponent(frequency, 1, 0)]);
        double[] coordinates = [coordinate, -coordinate];
        HarmonicEvaluationOptions extrapolate = new(allowExtrapolation: true);

        NumericResult<HarmonicEvaluationResult> batch = _evaluator.EvaluateMany(
            model,
            coordinates,
            new NumericContext(),
            extrapolate);

        Assert.True(batch.IsSuccess, batch.IsSuccess ? string.Empty : batch.ErrorMessage);
        for (int i = 0; i < coordinates.Length; i++)
        {
            double exactFractionalCycles = ExactFractionalProduct(frequency, coordinates[i]);
            double expected = Math.Cos(2 * Math.PI * exactFractionalCycles);
            Assert.True(Math.Abs(batch.Value.Values[i] - expected) <= 1e-4);

            NumericResult<double> scalar = _evaluator.Evaluate(
                model,
                coordinates[i],
                new NumericContext(),
                extrapolate);
            Assert.True(scalar.IsSuccess, scalar.IsSuccess ? string.Empty : scalar.ErrorMessage);
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(batch.Value.Values[i]),
                BitConverter.DoubleToInt64Bits(scalar.Value));
        }
    }

    [Fact]
    public void Evaluate_CompensatedAccumulationRetainsLargeCancellationAndMixedScaleTerms()
    {
        HarmonicModelSnapshot cancellationModel = CreateModel(
            sampleCount: 1,
            intercept: double.MaxValue,
            harmonics:
            [
                new HarmonicModelComponent(0.125, -double.MaxValue, 0),
                new HarmonicModelComponent(0.25, 1e100, 0),
            ]);
        HarmonicModelSnapshot mixedScaleModel = CreateModel(
            sampleCount: 1,
            intercept: double.MaxValue / 2,
            trend: -double.MaxValue / 4,
            harmonics: [new HarmonicModelComponent(0.25, -1e100, 0)]);
        HarmonicEvaluationOptions extrapolate = new(allowExtrapolation: true);

        NumericResult<double> cancellation = _evaluator.Evaluate(cancellationModel, 0, new NumericContext());
        NumericResult<double> mixedScaleScalar = _evaluator.Evaluate(
            mixedScaleModel,
            2,
            new NumericContext(),
            extrapolate);
        NumericResult<HarmonicEvaluationResult> mixedScaleBatch = _evaluator.EvaluateMany(
            mixedScaleModel,
            [2],
            new NumericContext(),
            extrapolate);

        AssertFiniteBitsEqual(1e100, cancellation);
        AssertFiniteBitsEqual(1e100, mixedScaleScalar);
        Assert.True(mixedScaleBatch.IsSuccess, mixedScaleBatch.IsSuccess ? string.Empty : mixedScaleBatch.ErrorMessage);
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(1e100),
            BitConverter.DoubleToInt64Bits(mixedScaleBatch.Value.Values[0]));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(mixedScaleScalar.Value),
            BitConverter.DoubleToInt64Bits(mixedScaleBatch.Value.Values[0]));
    }

    [Fact]
    public void Evaluate_PreservesSubnormalHarmonicContribution()
    {
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 1,
            harmonics: [new HarmonicModelComponent(0.25, double.Epsilon, 0)]);

        AssertSuccess(double.Epsilon, _evaluator.Evaluate(model, 0, new NumericContext()));
    }

    [Fact]
    public void Evaluate_RejectsUnrepresentableTrendAndHarmonicSums()
    {
        HarmonicModelSnapshot trendModel = CreateModel(sampleCount: 1, trend: double.MaxValue);
        HarmonicEvaluationOptions extrapolate = new(allowExtrapolation: true);
        AssertFailure(_evaluator.Evaluate(trendModel, 2, new NumericContext(), extrapolate), HarmonicModelErrorCodes.NumericalFailure);

        HarmonicModelSnapshot sumModel = CreateModel(
            sampleCount: 1,
            intercept: double.MaxValue,
            harmonics: [new HarmonicModelComponent(0.25, double.MaxValue, 0)]);
        AssertFailure(_evaluator.Evaluate(sumModel, 0, new NumericContext()), HarmonicModelErrorCodes.NumericalFailure);
    }

    [Fact]
    public void Evaluate_PreservesRepresentableSubnormalOutput()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 1, intercept: double.Epsilon);

        NumericResult<double> result = _evaluator.Evaluate(model, 0, new NumericContext());

        AssertSuccess(double.Epsilon, result);
    }

    [Fact]
    public void Evaluate_ProducesFiniteZeroAndMaximumRepresentableOutputs()
    {
        HarmonicModelSnapshot zeroModel = CreateModel(sampleCount: 1);
        HarmonicModelSnapshot maximumModel = CreateModel(sampleCount: 1, intercept: double.MaxValue);

        AssertSuccess(0, _evaluator.Evaluate(zeroModel, 0, new NumericContext()));
        AssertSuccess(double.MaxValue, _evaluator.Evaluate(maximumModel, 0, new NumericContext()));
    }

    [Fact]
    public void EvaluateAndEvaluateMany_AgreeExactlyAndAreDeterministic()
    {
        HarmonicModelSnapshot model = CreateModel(
            sampleCount: 7,
            intercept: 0.75,
            trend: -0.125,
            harmonics:
            [
                new HarmonicModelComponent(0.125, 1.5, -0.25),
                new HarmonicModelComponent(0.21875, -0.5, 0.625),
            ]);
        double[] coordinates = [0, 1.125, 3, 5.875, 6];
        NumericResult<HarmonicEvaluationResult> firstBatch = _evaluator.EvaluateMany(model, coordinates, new NumericContext());
        NumericResult<HarmonicEvaluationResult> repeatedBatch = _evaluator.EvaluateMany(model, coordinates, new NumericContext());

        Assert.True(firstBatch.IsSuccess, firstBatch.IsSuccess ? string.Empty : firstBatch.ErrorMessage);
        Assert.True(repeatedBatch.IsSuccess, repeatedBatch.IsSuccess ? string.Empty : repeatedBatch.ErrorMessage);
        Assert.True(firstBatch.Value.Values.SequenceEqual(repeatedBatch.Value.Values));

        for (int i = 0; i < coordinates.Length; i++)
        {
            NumericResult<double> scalar = _evaluator.Evaluate(model, coordinates[i], new NumericContext());
            Assert.True(scalar.IsSuccess, scalar.IsSuccess ? string.Empty : scalar.ErrorMessage);
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(firstBatch.Value.Values[i]),
                BitConverter.DoubleToInt64Bits(scalar.Value));
        }
    }

    [Fact]
    public void Evaluate_UsesExactWorkBudgetBoundary()
    {
        HarmonicModelSnapshot interceptOnly = CreateModel(sampleCount: 1, intercept: 2);
        NumericContext exactBudget = Context(maxIterations: 2);
        NumericContext belowBudget = Context(maxIterations: 1);

        AssertSuccess(2, _evaluator.Evaluate(interceptOnly, 0, exactBudget));
        AssertFailure(_evaluator.Evaluate(interceptOnly, 0, belowBudget), HarmonicModelErrorCodes.ResourceBudgetExceeded);

        HarmonicModelSnapshot oneTone = CreateModel(
            sampleCount: 1,
            harmonics: [new HarmonicModelComponent(0.125, 1, 0)]);
        AssertSuccess(1, _evaluator.Evaluate(oneTone, 0, Context(maxIterations: 10)));
        AssertFailure(_evaluator.Evaluate(oneTone, 0, Context(maxIterations: 9)), HarmonicModelErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void EvaluateMany_UsesExactMemoryBudgetBoundary()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 1, intercept: 1);
        double[] exactBoundaryCoordinates = Enumerable.Repeat(0d, 65_504).ToArray();
        double[] overBoundaryCoordinates = Enumerable.Repeat(0d, 65_505).ToArray();
        NumericBudget budget = new(maxIterations: 200_000, maxMemoryMegabytes: 1, maxWallClockTime: null);
        NumericContext context = new(budget: budget);

        NumericResult<HarmonicEvaluationResult> exact = _evaluator.EvaluateMany(model, exactBoundaryCoordinates, context);
        NumericResult<HarmonicEvaluationResult> over = _evaluator.EvaluateMany(model, overBoundaryCoordinates, context);

        Assert.True(exact.IsSuccess, exact.IsSuccess ? string.Empty : exact.ErrorMessage);
        Assert.Equal(65_504, exact.Value.Values.Length);
        AssertFailure(over, HarmonicModelErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void EvaluateMany_ObservesPreCancellationAndCancellationDuringInputValidation()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 3, intercept: 1);
        using CancellationTokenSource alreadyCancelled = new();
        alreadyCancelled.Cancel();
        NumericContext preCancelledContext = new(cancellationToken: alreadyCancelled.Token);
        AssertFailure(_evaluator.EvaluateMany(model, [0], preCancelledContext), HarmonicModelErrorCodes.CancellationRequested);

        using CancellationTokenSource cancelledDuringRead = new();
        IReadOnlyList<double> coordinates = new CancellingCoordinateList(cancelledDuringRead, [0, 1]);
        NumericContext cancelDuringValidationContext = new(cancellationToken: cancelledDuringRead.Token);
        AssertFailure(_evaluator.EvaluateMany(model, coordinates, cancelDuringValidationContext), HarmonicModelErrorCodes.CancellationRequested);
    }

    [Theory]
    [InlineData("evaluation preflight")]
    [InlineData("coordinate evaluation completion")]
    [InlineData("evaluation result completion")]
    public void EvaluateMany_ObservesElapsedTimeAtExecutionBoundaries(string elapsedPhase)
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 3, intercept: 1);
        HarmonicModelEvaluator evaluator = new(phase => phase == elapsedPhase ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext context = new(budget: new NumericBudget(100, 1, TimeSpan.FromSeconds(1)));

        AssertFailure(evaluator.EvaluateMany(model, [1], context), HarmonicModelErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void Evaluate_ObservesElapsedTimeAfterSharedBatchKernel()
    {
        HarmonicModelSnapshot model = CreateModel(sampleCount: 3, intercept: 1);
        HarmonicModelEvaluator evaluator = new(phase => phase == "scalar result completion" ? TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        NumericContext context = new(budget: new NumericBudget(100, 1, TimeSpan.FromSeconds(1)));

        AssertFailure(evaluator.Evaluate(model, 1, context), HarmonicModelErrorCodes.TimeBudgetExceeded);
    }

    private static HarmonicModelSnapshot CreateModel(
        int sampleCount,
        double interval = 0.5,
        string intervalUnit = "seconds",
        string valueUnit = "unitless",
        double intercept = 0,
        double? trend = null,
        IEnumerable<HarmonicModelComponent>? harmonics = null)
    {
        HarmonicModelParameters parameters = new(
            sampleCount,
            (sampleCount - 1) / 2d,
            interval,
            intervalUnit,
            valueUnit,
            intercept,
            trend,
            harmonics ?? []);
        return new HarmonicModelSnapshot(HarmonicModelDescriptor.Current, parameters);
    }

    private static double IndependentValue(HarmonicModelParameters parameters, double sampleIndex)
    {
        double centeredIndex = sampleIndex - parameters.CenterSampleIndex;
        double value = parameters.InterceptAtCenter + ((parameters.LinearTrendSlopePerSample ?? 0) * centeredIndex);
        foreach (HarmonicModelComponent component in parameters.Harmonics)
        {
            double angle = 2 * Math.PI * component.FrequencyCyclesPerSample * centeredIndex;
            value += (component.CosineCoefficient * Math.Cos(angle)) + (component.SineCoefficient * Math.Sin(angle));
        }

        return value;
    }

    private static double ExactFractionalProduct(double first, double second)
    {
        (BigInteger firstSignificand, int firstExponent) = DecomposeFiniteDouble(first);
        (BigInteger secondSignificand, int secondExponent) = DecomposeFiniteDouble(second);
        int exponent = firstExponent + secondExponent;
        BigInteger productSignificand = firstSignificand * secondSignificand;
        if (exponent >= 0)
        {
            return 0;
        }

        BigInteger denominator = BigInteger.One << -exponent;
        BigInteger remainder = productSignificand % denominator;
        return (double)remainder / (double)denominator;
    }

    private static (BigInteger Significand, int Exponent) DecomposeFiniteDouble(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponentBits = (int)((bits >> 52) & 0x7FF);
        ulong fraction = bits & 0x000F_FFFF_FFFF_FFFF;
        BigInteger significand;
        int exponent;
        if (exponentBits == 0)
        {
            significand = fraction;
            exponent = -1074;
        }
        else
        {
            significand = (1UL << 52) | fraction;
            exponent = exponentBits - 1023 - 52;
        }

        if ((bits & (1UL << 63)) != 0)
        {
            significand = -significand;
        }

        return (significand, exponent);
    }

    private static void AssertFiniteBitsEqual(double expected, NumericResult<double> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.ErrorMessage);
        Assert.True(double.IsFinite(result.Value));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(result.Value));
    }

    private static NumericContext Context(int maxIterations)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, 1, maxWallClockTime: null));
    }

    private static void AssertSuccess(double expected, NumericResult<double> result)
    {
        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"{result.ErrorCode}: {result.ErrorMessage}");
        Assert.Equal(expected, result.Value, precision: 12);
        Assert.True(double.IsFinite(result.Value));
    }

    private static void AssertFailure<T>(NumericResult<T> result, string expectedCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    private sealed class CancellingCoordinateList(CancellationTokenSource cancellation, double[] coordinates) : IReadOnlyList<double>
    {
        public int Count => coordinates.Length;

        public double this[int index]
        {
            get
            {
                if (index == 0)
                {
                    cancellation.Cancel();
                }

                return coordinates[index];
            }
        }

        public IEnumerator<double> GetEnumerator() => ((IEnumerable<double>)coordinates).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => coordinates.GetEnumerator();
    }
}
