using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierFailureTests
{
    private static NumericContext CreateContext(int maxIterations = 8_000_000, int maxMemoryMegabytes = 512)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, null));
    }

    private static NumericResult<FourierTransformResult> Forward(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        return new FourierTransform().Forward(input, normalization, CreateContext());
    }

    [Fact]
    public void EmptyInputIsRejectedWithoutReadingAnyElement()
    {
        AssertFailure(Forward([], FourierNormalization.None), FourierErrorCodes.EmptyInput);
        AssertFailure(Forward([], FourierNormalization.Orthonormal), FourierErrorCodes.EmptyInput);
    }

    [Fact]
    public void NonFiniteInputComponentsAreRejected()
    {
        Complex[] nanReal = FourierReference.FromReal([double.NaN, 1d]);
        AssertFailure(Forward(nanReal, FourierNormalization.None), FourierErrorCodes.NonFiniteInput);

        Complex[] positiveInfinity = FourierReference.FromReal([1d, double.PositiveInfinity]);
        AssertFailure(Forward(positiveInfinity, FourierNormalization.None), FourierErrorCodes.NonFiniteInput);

        Complex[] negativeInfinity = FourierReference.FromReal([1d, double.NegativeInfinity]);
        AssertFailure(Forward(negativeInfinity, FourierNormalization.None), FourierErrorCodes.NonFiniteInput);

        Complex[] withNonFiniteImaginary = [new Complex(1d, 0d), new Complex(0d, double.NaN)];
        AssertFailure(Forward(withNonFiniteImaginary, FourierNormalization.Backward), FourierErrorCodes.NonFiniteInput);
    }

    [Fact]
    public void NonFiniteBackendOutputSuppressesPublication()
    {
        Complex[] input = [new Complex(1.7e308d, 1.7e308d), new Complex(1.7e308d, 1.7e308d), new Complex(1.7e308d, 1.7e308d), new Complex(1.7e308d, 1.7e308d)];
        NumericResult<FourierTransformResult> result = Forward(input, FourierNormalization.None);
        AssertFailure(result, FourierErrorCodes.NonFiniteOutput);
        Assert.False(result.TryGetValue(out FourierTransformResult? published));
        Assert.Null(published);
    }

    [Fact]
    public void WorkBudgetBoundaryIsEnforcedExactlyForBluesteinLengths()
    {
        int expectedWork = 87_037;
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        NumericContext accepted = new(budget: new NumericBudget(expectedWork, 1, null));
        NumericContext rejected = new(budget: new NumericBudget(expectedWork - 1, 1, null));
        Assert.True(new FourierTransform().Forward(input, FourierNormalization.None, accepted).IsSuccess);
        AssertFailure(new FourierTransform().Forward(input, FourierNormalization.None, rejected), FourierErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void MemoryBudgetBoundaryIsEnforcedExactlyForRadixTwoLengths()
    {
        Complex[] input = FourierReference.Deterministic(65_536, 65_536);
        NumericContext rejected = new(budget: new NumericBudget(2_000_000, 2, null));
        NumericContext accepted = new(budget: new NumericBudget(2_000_000, 3, null));
        AssertFailure(new FourierTransform().Forward(input, FourierNormalization.None, rejected), FourierErrorCodes.ResourceBudgetExceeded);
        Assert.True(new FourierTransform().Forward(input, FourierNormalization.None, accepted).IsSuccess);
    }

    [Fact]
    public void ResourcePreflightTakesPrecedenceOverNonFiniteInputRejection()
    {
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        input[0] = new Complex(double.NaN, 0d);
        NumericContext tooSmall = new(budget: new NumericBudget(1, 1, null));
        AssertFailure(new FourierTransform().Forward(input, FourierNormalization.None, tooSmall), FourierErrorCodes.ResourceBudgetExceeded);
    }

    [Fact]
    public void CancellationBeforeDispatchIsReportedWithoutBackendWork()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);
        Complex[] input = FourierReference.Deterministic(8, 8);
        AssertFailure(new FourierTransform().Forward(input, FourierNormalization.None, context), FourierErrorCodes.CancellationRequested);
    }

    [Fact]
    public void ExtremeFiniteInputsAreAcceptedWhenTheBackendStaysFinite()
    {
        Complex[] input = FourierReference.Deterministic(16, 16);
        for (int index = 0; index < input.Length; index++)
        {
            input[index] = new Complex(input[index].Real * 1e150d, input[index].Imaginary * 1e150d);
        }

        NumericResult<FourierTransformResult> result = Forward(input, FourierNormalization.None);
        Assert.True(result.IsSuccess);
        foreach (Complex coefficient in result.Value.Coefficient)
        {
            Assert.True(double.IsFinite(coefficient.Real));
            Assert.True(double.IsFinite(coefficient.Imaginary));
        }
    }

    [Fact]
    public void NormalizationUnderflowIsReportedAsAWarningWithACount()
    {
        Complex[] input = [new Complex(double.Epsilon, 0d), new Complex(0d, 0d)];
        NumericResult<FourierTransformResult> result = Forward(input, FourierNormalization.Forward);
        Assert.True(result.IsSuccess);
        FourierTransformResult transformed = result.Value;
        Assert.Equal(2, transformed.Coefficient.Length);
        Assert.Equal(0.5d, transformed.ScaleFactor);
        foreach (Complex coefficient in transformed.Coefficient)
        {
            Assert.Equal(0d, coefficient.Real);
            Assert.Equal(0d, coefficient.Imaginary);
        }

        Assert.Single(result.Warnings);
        NumericWarning warning = result.Warnings[0];
        Assert.Equal(FourierWarningCodes.NormalizationUnderflow, warning.Code);
        Assert.Contains("2", warning.Message);
    }

    private static void AssertFailure(NumericResult<FourierTransformResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierTransformResult? value));
        Assert.Null(value);
    }
}
