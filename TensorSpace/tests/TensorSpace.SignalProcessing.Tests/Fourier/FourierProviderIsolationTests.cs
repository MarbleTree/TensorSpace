using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// F34: behavioral provider-selection isolation. MathNet.Numerics is already available to this test
// assembly transitively through the TensorSpace.SignalProcessing project reference, so no new
// dependency is introduced. The test never uses a native (MKL) provider, because the netstandard2.0
// flavor of MathNet.Numerics 5.0.0 has no native Fourier provider on this host.
public sealed class FourierProviderIsolationTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static long[] CoefficientBits(FourierTransformResult result)
    {
        long[] bits = new long[result.Length * 2];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(result.Coefficient[index].Imaginary);
        }

        return bits;
    }

    [Fact]
    public void ChangingTheGlobalMathNetProviderDoesNotAffectThePrivateBackendInstance()
    {
        Complex[] input = FourierReference.Deterministic(64, 64);
        FourierTransform service = new();
        NumericResult<FourierTransformResult> before = service.Forward(input, FourierNormalization.None, CreateContext());
        Assert.True(before.IsSuccess);

        MathNet.Numerics.Providers.FourierTransform.IFourierTransformProvider previous = MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider;
        try
        {
            // A distinct managed provider instance becomes the process-global selection. This is a
            // different object than the one the service holds privately.
            MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider selected = new MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider();
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = selected;

            NumericResult<FourierTransformResult> after = service.Forward(input, FourierNormalization.None, CreateContext());
            Assert.True(after.IsSuccess);
            long[] beforeBits = CoefficientBits(before.Value);
            long[] afterBits = CoefficientBits(after.Value);
            Assert.Equal(beforeBits, afterBits);
            Assert.Equal(before.Value.InternalTransformLength, after.Value.InternalTransformLength);
            Assert.Equal(before.Value.BackendPath, after.Value.BackendPath);
            Assert.Equal(before.Warnings.Length, after.Warnings.Length);

            // The global selection is the distinct instance, yet the independent reference still matches.
            Complex[] expected = FourierReference.ForwardDft(input);
            double bound = FourierReference.AbsoluteErrorBound(64, after.Value.InternalTransformLength, after.Value.ScaleFactor, FourierReference.MaxComplexModulus(input));
            Assert.True(FourierReference.MaxCoefficientError(after.Value.Coefficient, expected) <= bound);
        }
        finally
        {
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = previous;
        }
    }

    [Fact]
    public void GlobalProviderSelectionIsRestoredEvenWhenTheObservationFails()
    {
        MathNet.Numerics.Providers.FourierTransform.IFourierTransformProvider previous = MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider;
        try
        {
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = new MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider();
            throw new InvalidOperationException("Simulated failure of a provider-dependent observation.");
        }
        catch (InvalidOperationException)
        {
            // The observation failure is deliberately swallowed; only the restoration is asserted.
        }
        finally
        {
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = previous;
        }

        Assert.True(previous == MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider);
    }
}
