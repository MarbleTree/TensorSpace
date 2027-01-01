using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.3 (N-1…N-6r, F150–F154 and the two targeted witnesses from the binding clarifications).
// Every published figure is the frozen binary64 value from the reconciled reference generator; the
// generator proves each one with 150-bit arithmetic, so the tests assert the exact bits.
public class CurveDerivativeExtremeTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void SubnormalAbscissaScaleStillProducesTheExactDerivative()
    {
        // SC1: coefficients [2, 2 * epsilon], ScaleX = epsilon, evaluated at the center.
        CurveModelSnapshot snapshot = Snapshot(
            [2d, 2d * double.Epsilon],
            double.Epsilon,
            double.Epsilon,
            -1d,
            1d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, double.Epsilon, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(2d, value.Value);
        Assert.Empty(value.Warnings);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(
            snapshot,
            double.Epsilon,
            1,
            Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.True(firstOrder.Value == 2d, "1 / ScaleX is +infinity, so no reciprocal may be formed");
        Assert.Empty(firstOrder.Warnings);
    }

    [Fact]
    public void DerivativeScalingOverflowIsReportedAsNumericalFailure()
    {
        // OVF1: coefficients [0, 1], ScaleX = epsilon.
        CurveModelSnapshot snapshot = Snapshot([0d, 1d], 0d, double.Epsilon, 0d, double.Epsilon);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, double.Epsilon, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(1d, value.Value);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, double.Epsilon, 1, Context(), new CurveEvaluationOptions());
        Assert.False(firstOrder.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, firstOrder.ErrorCode);
        Assert.Contains("derivative scaling overflow", firstOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(firstOrder.Warnings);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, double.Epsilon, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.True(secondOrder.Value == 0d, "the second derivative is structurally zero and still succeeds");
        Assert.Empty(secondOrder.Warnings);

        NumericResult<double> extrapolated = _evaluator.EvaluateDerivative(
            snapshot,
            2d * double.Epsilon,
            1,
            Context(),
            new CurveEvaluationOptions(allowExtrapolation: true));
        Assert.False(extrapolated.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, extrapolated.ErrorCode);
        Assert.Contains("derivative scaling overflow", extrapolated.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(extrapolated.Warnings);
    }

    [Fact]
    public void DerivativeScalingUnderflowCarriesTheNonzeroUnderflowWarning()
    {
        // UNDERFLOW-QUOTIENT: coefficients [0, epsilon], ScaleX = 2.
        CurveModelSnapshot snapshot = Snapshot([0d, double.Epsilon], 0d, 2d, 0d, 2d);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 2d, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(double.Epsilon, value.Value);

        double[] foreachSet1 = [2d, 1d];
        foreach (double coordinate in foreachSet1)
        {
            NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 1, Context(), new CurveEvaluationOptions());
            Assert.False(firstOrder.IsSuccess);
            Assert.Equal(CurveModelErrorCodes.NumericalFailure, firstOrder.ErrorCode);
            Assert.Contains("derivative scaling underflow", firstOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(
                CurveModelErrorCodes.NonzeroUnderflow,
                Assert.Single(firstOrder.Warnings).Code);
        }
    }

    [Fact]
    public void DeepUnderflowQuotientIsStillReportedWithAWarning()
    {
        // UNDERFLOW-DEEP: coefficients [0, epsilon], ScaleX = 2^600; the exact quotient is 2^-1674.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, double.Epsilon],
            0d,
            Math.ScaleB(1d, 600),
            0d,
            Math.ScaleB(1d, 600));

        NumericResult<double> value = _evaluator.Evaluate(snapshot, Math.ScaleB(1d, 600), Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(double.Epsilon, value.Value);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(
            snapshot,
            Math.ScaleB(1d, 600),
            1,
            Context(), new CurveEvaluationOptions());
        Assert.False(firstOrder.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, firstOrder.ErrorCode);
        Assert.Contains("derivative scaling underflow", firstOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            CurveModelErrorCodes.NonzeroUnderflow,
            Assert.Single(firstOrder.Warnings).Code);
    }

    [Fact]
    public void CoefficientIndexProductOverflowFailsWithoutAWarning()
    {
        // DER-COEFF-OVERFLOW: coefficients [0, 0, DBL_MAX]; 2 * DBL_MAX is not representable.
        CurveModelSnapshot snapshot = Snapshot([0d, 0d, double.MaxValue], 0d, 1d, 0d, 1d);

        int[] foreachSet2 = [1, 2];
        foreach (int order in foreachSet2)
        {
            NumericResult<double> derivative = _evaluator.EvaluateDerivative(snapshot, 0d, order, Context(), new CurveEvaluationOptions());
            Assert.False(derivative.IsSuccess);
            Assert.Equal(CurveModelErrorCodes.NumericalFailure, derivative.ErrorCode);
            Assert.Contains("coefficient/index product not representable", derivative.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(derivative.Warnings);
        }
    }

    [Fact]
    public void ExponentAwareScalingPublishesAResultTheNaiveQuotientWouldReject()
    {
        // DER-SCALE-ROUNDING (F150): coefficients [0, 0, 0, epsilon], ScaleX = 19/8, x = 19/16.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, 0d, 0d, double.Epsilon],
            0d,
            19d / 8d,
            -1d,
            2d);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, 19d / 16d, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.True(secondOrder.Value == double.Epsilon, "the exact physical derivative is (192/361) * epsilon");
        Assert.Empty(secondOrder.Warnings);
    }

    [Fact]
    public void PrescalingRetainsAPhysicalDerivativeTheUnprescaledRecurrenceWouldLose()
    {
        // DER-HORNER-UNDERFLOW (F150): coefficients [0, 0, epsilon], ScaleX = 1/4, x = 1/16.
        CurveModelSnapshot snapshot = Snapshot([0d, 0d, double.Epsilon], 0d, 0.25d, -1d, 1d);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 1d / 16d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(2d * double.Epsilon, firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);
    }

    [Fact]
    public void PrescalingIsBoundedFromTheProductExponents()
    {
        // DER-PRESCALE-UNDERFLOW (F154): coefficients [0, 0, epsilon], ScaleX = 2^-600, x = 2^-900.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, 0d, double.Epsilon],
            0d,
            Math.ScaleB(1d, -600),
            -Math.ScaleB(1d, -600),
            Math.ScaleB(1d, -600));

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(
            snapshot,
            Math.ScaleB(1d, -900),
            1,
            Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.True(firstOrder.Value == Math.ScaleB(1d, -773), "the exact physical derivative is 2^-773");
        Assert.Empty(firstOrder.Warnings);
    }

    [Fact]
    public void PrescalingIsCappedSoTheAccumulatedSumStaysFinite()
    {
        // DER-PRESCALE-OVERFLOW (F154): coefficients [0, epsilon, 2^1019, 2^1019], x = 1.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, double.Epsilon, Math.ScaleB(1d, 1019), Math.ScaleB(1d, 1019)],
            0d,
            1d,
            -1d,
            1d);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(5d * Math.ScaleB(1d, 1019), firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);
    }

    [Fact]
    public void TheUnscaledPathIsUsedWhenNoSafePrescaleExists()
    {
        // DER-RETRY-UNSCALED: coefficients [0, epsilon, 2^1022], x = 1.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, double.Epsilon, Math.ScaleB(1d, 1022)],
            0d,
            1d,
            -1d,
            1d);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 1d, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(Math.ScaleB(1d, 1023), firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);
    }

    [Fact]
    public void UnrecoveredIntermediateUnderflowIsNotPublishedAsAnExactZero()
    {
        // Targeted witness 1: coefficients [0, 2^1023, epsilon], x = 1/8, order 1.
        CurveModelSnapshot snapshot = Snapshot([0d, Math.ScaleB(1d, 1023), double.Epsilon], 0d, 1d, 0d, 1d);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, 0.125d, 1, Context(), new CurveEvaluationOptions());
        Assert.False(firstOrder.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, firstOrder.ErrorCode);
        Assert.Contains("derivative intermediate underflow", firstOrder.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CurveModelErrorCodes.NonzeroUnderflow, Assert.Single(firstOrder.Warnings).Code);
    }

    [Fact]
    public void BoundedUnscaledRetryRecoversAnOverflowingPrescaledAttempt()
    {
        // Targeted witness 2: coefficients [0, epsilon, 0, 2^1019], x = 7/4, order 1, extrapolation on.
        CurveModelSnapshot snapshot = Snapshot(
            [0d, double.Epsilon, 0d, Math.ScaleB(1d, 1019)],
            0d,
            1d,
            -1d,
            1d);

        NumericResult<double> rejected = _evaluator.EvaluateDerivative(snapshot, 1.75d, 1, Context(), new CurveEvaluationOptions());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, rejected.ErrorCode);

        NumericResult<double> recovered = _evaluator.EvaluateDerivative(
            snapshot,
            1.75d,
            1,
            Context(),
            new CurveEvaluationOptions(allowExtrapolation: true));
        Assert.True(recovered.IsSuccess, recovered.IsSuccess ? string.Empty : recovered.ErrorMessage);
        Assert.Equal(147d * Math.ScaleB(1d, 1015), recovered.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(recovered.Warnings).Code);
    }

    [Fact]
    public void OverflowAwareNormalizationFallbackIsOnlyUsedForExtrapolation()
    {
        // NORM-OVF: coefficients [1, 1], CenterX = -DBL_MAX, ScaleX = 2.
        CurveModelSnapshot snapshot = Snapshot([1d, 1d], -double.MaxValue, 2d, 0d, 1d);

        NumericResult<double> rejected = _evaluator.Evaluate(snapshot, double.MaxValue, Context());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, rejected.ErrorCode);

        NumericResult<double> extrapolated = _evaluator.Evaluate(
            snapshot,
            double.MaxValue,
            Context(),
            new CurveEvaluationOptions(allowExtrapolation: true));
        Assert.True(extrapolated.IsSuccess, extrapolated.IsSuccess ? string.Empty : extrapolated.ErrorMessage);
        Assert.Equal(double.MaxValue, extrapolated.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(extrapolated.Warnings).Code);

        NumericResult<double> derivative = _evaluator.EvaluateDerivative(
            snapshot,
            double.MaxValue,
            1,
            Context(),
            new CurveEvaluationOptions(allowExtrapolation: true));
        Assert.True(derivative.IsSuccess, derivative.IsSuccess ? string.Empty : derivative.ErrorMessage);
        Assert.Equal(0.5d, derivative.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(derivative.Warnings).Code);
    }

    [Fact]
    public void ExtremeNormalizationStillProducesTheExactDerivative()
    {
        // NORM-EXTRAP-OVF: CenterX = -2^1023, ScaleX = 2^1022, interval [-3 * 2^1022, -2^1022].
        double power1022 = Math.ScaleB(1d, 1022);
        CurveModelSnapshot snapshot = Snapshot(
            [1d, 1d],
            -2d * power1022,
            power1022,
            -3d * power1022,
            -power1022);

        NumericResult<double> rejected = _evaluator.Evaluate(snapshot, Math.ScaleB(1d, 1023), Context());
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, rejected.ErrorCode);

        CurveEvaluationOptions allow = new(allowExtrapolation: true);
        NumericResult<double> value = _evaluator.Evaluate(
            snapshot,
            Math.ScaleB(1d, 1023),
            Context(),
            allow);
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(5d, value.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(value.Warnings).Code);

        NumericResult<double> derivative = _evaluator.EvaluateDerivative(
            snapshot,
            Math.ScaleB(1d, 1023),
            1,
            Context(),
            allow);
        Assert.True(derivative.IsSuccess, derivative.IsSuccess ? string.Empty : derivative.ErrorMessage);
        Assert.True(derivative.Value == Math.ScaleB(1d, -1022), "the slope is 1 / ScaleX");
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(derivative.Warnings).Code);

        NumericResult<double> inDomain = _evaluator.Evaluate(snapshot, -power1022, Context());
        Assert.True(inDomain.IsSuccess, inDomain.IsSuccess ? string.Empty : inDomain.ErrorMessage);
        Assert.Equal(2d, inDomain.Value);
        Assert.Empty(inDomain.Warnings);
    }

    [Fact]
    public void SevereCancellationPublishesTheComputedZeroWithoutAWarning()
    {
        // CANCEL-POW10: the expanded binomial (z - 1)^10 evaluated just right of z = 1.
        CurveModelSnapshot snapshot = Snapshot(
            [1d, -10d, 45d, -120d, 210d, -252d, 210d, -120d, 45d, -10d, 1d],
            0d,
            1d,
            0d,
            1.000_000_001d);

        double coordinate = 1d + Math.ScaleB(1d, -30);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, coordinate, Context());
        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.Equal(0d, value.Value);
        Assert.Empty(value.Warnings);

        NumericResult<double> firstOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 1, Context(), new CurveEvaluationOptions());
        Assert.True(firstOrder.IsSuccess, firstOrder.IsSuccess ? string.Empty : firstOrder.ErrorMessage);
        Assert.Equal(0d, firstOrder.Value);
        Assert.Empty(firstOrder.Warnings);

        NumericResult<double> secondOrder = _evaluator.EvaluateDerivative(snapshot, coordinate, 2, Context(), new CurveEvaluationOptions());
        Assert.True(secondOrder.IsSuccess, secondOrder.IsSuccess ? string.Empty : secondOrder.ErrorMessage);
        Assert.Equal(0d, secondOrder.Value);
        Assert.Empty(secondOrder.Warnings);
    }

    [Fact]
    public void InDomainNormalizationOverflowFailsConsistentlyForDerivatives()
    {
        // F157: the same in-domain coordinate whose accepted subtraction overflows must fail
        // identically on the derivative surface under both policies, with no extrapolation warning.
        CurveModelSnapshot snapshot = Snapshot(
            [1d, 1d],
            -double.MaxValue,
            2d,
            -double.MaxValue,
            double.MaxValue);
        CurveEvaluationOptions allow = new(allowExtrapolation: true);

        NumericResult<double> defaultedFirst = _evaluator.EvaluateDerivative(snapshot, double.MaxValue, 1, Context(), new CurveEvaluationOptions());
        Assert.False(defaultedFirst.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, defaultedFirst.ErrorCode);
        Assert.Contains("normalized coordinate", defaultedFirst.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(defaultedFirst.Warnings);

        NumericResult<double> allowedFirst = _evaluator.EvaluateDerivative(snapshot, double.MaxValue, 1, Context(), allow);
        Assert.False(allowedFirst.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, allowedFirst.ErrorCode);
        Assert.Contains("normalized coordinate", allowedFirst.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(allowedFirst.Warnings);

        NumericResult<double> allowedSecond = _evaluator.EvaluateDerivative(snapshot, double.MaxValue, 2, Context(), allow);
        Assert.False(allowedSecond.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.NumericalFailure, allowedSecond.ErrorCode);
        Assert.Contains("normalized coordinate", allowedSecond.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(allowedSecond.Warnings);
    }

    private static NumericContext Context()
    {
        return new NumericContext(budget: new NumericBudget(100_000, 16, TimeSpan.FromSeconds(30)));
    }

    private static CurveModelSnapshot Snapshot(
        ImmutableArray<double> coefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax)
    {
        return new CurveModelSnapshot(
            CurveModelDescriptor.Current,
            new CurveModelParameters(
                Math.Max(2, coefficients.Length),
                centerX,
                scaleX,
                trainingXMin,
                trainingXMax,
                coefficients,
                "sample",
                "unit"));
    }
}
