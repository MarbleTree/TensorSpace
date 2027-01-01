using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.1 (P-1, P-2, P-3, P-6 and the directive's binding options contract): the evaluation
// policy record, its default, derived-record immutability, and the entry-point argument
// validation order. The directive supersedes P-6c: a sealed record is a reference type, so an
// explicit options argument may be null and is rejected with ArgumentNullException.
public class CurveEvaluationOptionsTests
{
    private readonly CurveModelEvaluator _evaluator = new();

    [Fact]
    public void RecordDefaultIsTheAcceptedPolicy()
    {
        CurveEvaluationOptions defaults = new CurveEvaluationOptions();
        Assert.False(defaults.AllowExtrapolation, "AllowExtrapolation defaults to false (P-1)");

        CurveEvaluationOptions enabled = new(allowExtrapolation: true);
        Assert.True(enabled.AllowExtrapolation, "an explicit record opts into extrapolation");
    }

    [Fact]
    public void DerivedOptionsDoNotMutateTheOriginal()
    {
        CurveEvaluationOptions defaults = new CurveEvaluationOptions();
        CurveEvaluationOptions derived = defaults with { AllowExtrapolation = true };

        Assert.True(derived.AllowExtrapolation, "the derived record carries the opt-in policy");
        Assert.False(
            defaults.AllowExtrapolation,
            "the init-only accessor means a with-expression cannot mutate the original record");
        Assert.True(
            derived != defaults,
            "a sealed record is a reference type, so the derivation produces a distinct object");
    }

    [Fact]
    public void OptionsAreNotRetainedByThePublishedResult()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions options = new(allowExtrapolation: true);

        NumericResult<double> evaluated = _evaluator.Evaluate(snapshot, 10d, Context(), options);

        Assert.True(evaluated.IsSuccess, evaluated.IsSuccess ? string.Empty : evaluated.ErrorMessage);
        Assert.Equal(23d, evaluated.Value);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(evaluated.Warnings).Code);
        Assert.True(
            options.AllowExtrapolation,
            "the caller's record is unchanged by the evaluation, which retains no options object");
    }

    [Fact]
    public void NullOptionsAreRejectedAtEveryEntry()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);

        Assert.Throws<ArgumentNullException>(() => _evaluator.Evaluate(snapshot, 2d, Context(), null!));
        Assert.Throws<ArgumentNullException>(
            () => _evaluator.EvaluateMany(snapshot, [2d], Context(), null!));
        Assert.Throws<ArgumentNullException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 1, Context(), null!));
    }

    [Fact]
    public void OptionsAreValidatedBeforeTheDerivativeOrderAndThePreflight()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);

        // The null-options probe precedes the eager derivative-order check, so a null record is a
        // programming error even when the order is also invalid.
        Assert.Throws<ArgumentNullException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 0, context, null!));

        // With a real record the order check precedes the execution preflight, so the cancelled
        // context never produces curve.cancellation_requested.
        ArgumentOutOfRangeException order = Assert.Throws<ArgumentOutOfRangeException>(
            () => _evaluator.EvaluateDerivative(snapshot, 2d, 0, context, new CurveEvaluationOptions()));
        Assert.Contains("order", order.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cancellation", order.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OptionsFreeOverloadsMatchTheRecordDefault()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);

        NumericResult<double> withoutOptions = _evaluator.Evaluate(snapshot, 10d, Context());
        NumericResult<double> withDefaults = _evaluator.Evaluate(snapshot, 10d, Context(), new CurveEvaluationOptions());
        Assert.False(withoutOptions.IsSuccess);
        Assert.False(withDefaults.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, withoutOptions.ErrorCode);
        Assert.Equal(withoutOptions.ErrorCode, withDefaults.ErrorCode);

        NumericResult<CurveEvaluationResult> batchWithoutOptions = _evaluator.EvaluateMany(
            snapshot,
            [0d, 10d],
            Context());
        NumericResult<CurveEvaluationResult> batchWithDefaults = _evaluator.EvaluateMany(
            snapshot,
            [0d, 10d],
            Context(),
            new CurveEvaluationOptions());
        Assert.False(batchWithoutOptions.IsSuccess);
        Assert.False(batchWithDefaults.IsSuccess);
        Assert.Equal(batchWithoutOptions.ErrorCode, batchWithDefaults.ErrorCode);

        NumericResult<double> derivativeWithoutOptions = _evaluator.EvaluateDerivative(
            snapshot,
            10d,
            1,
            Context(),
            new CurveEvaluationOptions());
        Assert.False(derivativeWithoutOptions.IsSuccess);
        Assert.Equal(CurveModelErrorCodes.ExtrapolationNotAllowed, derivativeWithoutOptions.ErrorCode);
    }

    [Fact]
    public void OneOptionsRecordIsReusableAcrossEveryEntry()
    {
        CurveModelSnapshot snapshot = Snapshot([7d, 4d], 2d, 2d, 0d, 4d);
        CurveEvaluationOptions options = new(allowExtrapolation: true);

        NumericResult<double> value = _evaluator.Evaluate(snapshot, 10d, Context(), options);
        NumericResult<double> derivative = _evaluator.EvaluateDerivative(snapshot, 10d, 1, Context(), options);
        NumericResult<CurveEvaluationResult> batch = _evaluator.EvaluateMany(
            snapshot,
            [10d, 10d],
            Context(),
            options);

        Assert.True(value.IsSuccess, value.IsSuccess ? string.Empty : value.ErrorMessage);
        Assert.True(derivative.IsSuccess, derivative.IsSuccess ? string.Empty : derivative.ErrorMessage);
        Assert.True(batch.IsSuccess, batch.IsSuccess ? string.Empty : batch.ErrorMessage);
        Assert.Equal(23d, value.Value);
        Assert.Equal(2d, derivative.Value);
        Assert.Equal(2, batch.Value.ExtrapolatedCoordinateCount);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(value.Warnings).Code);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(derivative.Warnings).Code);
        Assert.Equal(
            CurveModelErrorCodes.ExtrapolationEvaluated,
            Assert.Single(batch.Warnings).Code);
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
        int sampleCount = Math.Max(2, coefficients.Length);
        return new CurveModelSnapshot(
            CurveModelDescriptor.Current,
            new CurveModelParameters(
                sampleCount,
                centerX,
                scaleX,
                trainingXMin,
                trainingXMax,
                coefficients,
                "sample",
                "unit"));
    }
}
