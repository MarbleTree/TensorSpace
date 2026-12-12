using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;
using MathNet.Numerics.Providers.FourierTransform;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// F34/F38: behavioural provider-selection isolation. MathNet.Numerics is already available to this test
// assembly transitively through the TensorSpace.SignalProcessing project reference, so no new dependency
// is introduced. The tests never use a native (MKL) provider, because the netstandard2.0 flavour of
// MathNet.Numerics 5.0.0 has none on this host. Every fact in this file mutates the process-global
// provider selection, so they all live in this one test class, and that class is a member of the
// FourierProviderSelection collection declared below with DisableParallelization = true: the xUnit runner
// runs such a collection in isolation, one fact at a time, after the parallel collections have finished,
// so no other fact (for example a T1 spectral fact that dispatches through the global MathNet provider)
// can observe or be observed by the temporary selection. Each fact still restores the previous selection
// in a finally block, which is what keeps the process state correct when an observation fails.
[Collection("FourierProviderSelection")]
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

    private static long[] Bits(Complex[] values)
    {
        long[] bits = new long[values.Length * 2];
        for (int index = 0; index < values.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(values[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(values[index].Imaginary);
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

    // F38: the discriminating provider is not another equivalent managed instance. It records every
    // complex one-dimensional entry point and delegates those calls to its own private managed instance,
    // so a transform that reached it through the process-global selection would be observable both by the
    // recorded count and by the published coefficients. Zero recorded invocations, while the T6 forward
    // and inverse transforms still succeed with reference-agreeing coefficients, proves the operation ran
    // on its privately owned instance rather than on whatever is globally selected.
    [Fact]
    public void ThePrivateBackendInstanceNeverReachesTheDiscriminatingGlobalProvider()
    {
        Complex[] input = FourierReference.Deterministic(64, 64);
        FourierTransform service = new();
        IFourierTransformProvider previous = FourierTransformControl.Provider;
        DiscriminatingFourierTransformProvider discriminator = new();
        try
        {
            FourierTransformControl.Provider = discriminator;

            NumericResult<FourierTransformResult> forward = service.Forward(input, FourierNormalization.None, CreateContext());
            NumericResult<FourierTransformResult> inverse = service.Inverse(input, FourierNormalization.None, CreateContext());

            Assert.True(forward.IsSuccess);
            Assert.True(inverse.IsSuccess);

            // Neither T6 entry point reached the globally selected discriminator: none of its
            // fifteen entry points recorded a call, so the transform ran on the privately owned
            // instance the production adapter constructed.
            Assert.Equal(0, discriminator.ComplexForwardCalls);
            Assert.Equal(0, discriminator.ComplexBackwardCalls);
            Assert.Equal(0, discriminator.OtherEntryPointCalls);

            double magnitude = FourierReference.MaxComplexModulus(input);
            Complex[] expectedForward = FourierReference.ForwardDft(input);
            double forwardBound = FourierReference.AbsoluteErrorBound(64, forward.Value.InternalTransformLength, forward.Value.ScaleFactor, magnitude);
            Assert.True(FourierReference.MaxCoefficientError(forward.Value.Coefficient, expectedForward) <= forwardBound);

            Complex[] expectedInverse = FourierReference.InverseDft(input);
            double inverseBound = FourierReference.AbsoluteErrorBound(64, inverse.Value.InternalTransformLength, inverse.Value.ScaleFactor, magnitude);
            Assert.True(FourierReference.MaxCoefficientError(inverse.Value.Coefficient, expectedInverse) <= inverseBound);

            // An explicit call through the process-global control does reach the discriminating provider,
            // is recorded exactly once, and delegates to a managed instance that reproduces the reference
            // transform bit-for-bit at this radix-2 length.
            Complex[] work = input.ToArray();
            FourierTransformControl.Provider.Forward(work, FourierTransformScaling.NoScaling);
            Assert.Equal(1, discriminator.ComplexForwardCalls);
            Assert.Equal(CoefficientBits(forward.Value), Bits(work));
        }
        finally
        {
            FourierTransformControl.Provider = previous;
        }
    }

    // F38: the global selection really is the discriminating instance while installed, and the pre-state is
    // the shared managed singleton; both are asserted so the isolation evidence above is not vacuous.
    [Fact]
    public void DiscriminatingProviderSelectionIsInstalledAndRestored()
    {
        IFourierTransformProvider previous = FourierTransformControl.Provider;
        DiscriminatingFourierTransformProvider discriminator = new();
        try
        {
            FourierTransformControl.Provider = discriminator;
            Assert.True(FourierTransformControl.Provider == discriminator);
            Assert.True(previous == MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider.Instance);
        }
        finally
        {
            FourierTransformControl.Provider = previous;
        }

        Assert.True(FourierTransformControl.Provider == previous);
        Assert.True(FourierTransformControl.Provider == MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider.Instance);
    }
}

// F38: test-only provider that is observably different from the managed provider the production adapter
// owns. It implements the full MathNet Fourier interface; the complex one-dimensional entry points record
// the call and delegate to a private managed instance so a recorded call still yields correct numbers, and
// the remaining entry points only record that they were reached.
internal sealed class DiscriminatingFourierTransformProvider : MathNet.Numerics.Providers.FourierTransform.IFourierTransformProvider
{
    private readonly MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider _delegate = new();

    private int _complexForwardCalls;
    private int _complexBackwardCalls;
    private int _otherEntryPointCalls;

    public int ComplexForwardCalls { get => _complexForwardCalls; }

    public int ComplexBackwardCalls { get => _complexBackwardCalls; }

    public int OtherEntryPointCalls { get => _otherEntryPointCalls; }

    public bool IsAvailable()
    {
        return true;
    }

    public void InitializeVerify()
    {
    }

    public void FreeResources()
    {
    }

    public void Forward(MathNet.Numerics.Complex32[] samples, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void Forward(Complex[] samples, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _complexForwardCalls++;
        _delegate.Forward(samples, scaling);
    }

    public void Backward(MathNet.Numerics.Complex32[] spectrum, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void Backward(Complex[] spectrum, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _complexBackwardCalls++;
        _delegate.Backward(spectrum, scaling);
    }

    public void ForwardReal(float[] samples, int n, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void ForwardReal(double[] samples, int n, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void BackwardReal(float[] spectrum, int n, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void BackwardReal(double[] spectrum, int n, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void ForwardMultidim(MathNet.Numerics.Complex32[] samples, int[] dimensions, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void ForwardMultidim(Complex[] samples, int[] dimensions, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void BackwardMultidim(MathNet.Numerics.Complex32[] spectrum, int[] dimensions, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }

    public void BackwardMultidim(Complex[] spectrum, int[] dimensions, MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling scaling)
    {
        _otherEntryPointCalls++;
    }
}

// F38: the nonparallel collection that owns every fact mutating the process-global provider selection.
// DisableParallelization = true segregates this collection from the parallel ones, so its facts run one at
// a time with no other test in this assembly executing concurrently.
[CollectionDefinition("FourierProviderSelection", DisableParallelization = true)]
public sealed class FourierProviderSelectionCollection
{ }
