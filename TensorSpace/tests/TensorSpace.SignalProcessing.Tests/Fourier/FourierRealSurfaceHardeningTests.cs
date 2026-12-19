using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.4 contract-preservation audit. The accepted concurrency, immutability and provider-isolation
// evidence (FourierConcurrencyTests, FourierProviderIsolationTests, FourierRealExecutionTests) covers
// the complex one-dimensional surface, but the real surface - ForwardReal together with FourierRealReconstructor
// - had no equivalent evidence of its own. These facts close exactly that gap and assert only the
// accepted contracts: bitwise equality of published coefficients, reconstruction values, MaxSymmetryResidual
// and MaxOutputImaginaryResidual, and internal transform lengths across an 8-way Parallel.For at N = 256,
// 1024, 1023 and 1025 (and an independent 8-way forward/reconstruct chain at N = 512); non-mutation of the
// caller-owned real signal; independence of published results from the caller-owned arrays after the call;
// bitwise identity across independently constructed services; reference agreement inside E_abs on both
// backend paths; and loop closure inside C4*u*L. No numerical contract, tolerance or public signature is
// changed, and every determinism comparison is bitwise on published results.
public sealed class FourierRealSurfaceHardeningTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static FourierTransformResult ForwardReal(double[] signal, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().ForwardReal(signal, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static FourierRealReconstructionResult Reconstruct(ReadOnlySpan<Complex> coefficient, FourierNormalization normalization)
    {
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(coefficient, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static long[] SignalBits(double[] signal)
    {
        long[] bits = new long[signal.Length];
        for (int index = 0; index < signal.Length; index++)
        {
            bits[index] = BitConverter.DoubleToInt64Bits(signal[index]);
        }

        return bits;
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

    private static long[] ReconstructionBits(FourierRealReconstructionResult result)
    {
        long[] bits = new long[result.Length];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index] = BitConverter.DoubleToInt64Bits(result.Value[index]);
        }

        return bits;
    }

    private static Complex[] CoefficientArray(FourierTransformResult result)
    {
        Complex[] coefficient = new Complex[result.Length];
        for (int index = 0; index < result.Length; index++)
        {
            coefficient[index] = result.Coefficient[index];
        }

        return coefficient;
    }

    // A deterministic real signal whose values are exact binary64 rationals, so no input rounding
    // enters the comparison against the independent reference.
    private static double[] RealSignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static FourierNormalization[] Normalizations()
    {
        return [FourierNormalization.None, FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal];
    }

    [Fact]
    public void RealForwardAndReconstructionRemainBitwiseStableUnderConcurrency()
    {
        FourierTransform service = new();
        FourierRealReconstructor reconstructor = new();
        foreach (int length in new int[] { 256, 1024, 1023, 1025 })
        {
            double[] signal = RealSignalOfLength(length);
            NumericResult<FourierTransformResult> sequentialForward = service.ForwardReal(signal, FourierNormalization.Orthonormal, CreateContext());
            Assert.True(sequentialForward.IsSuccess);
            NumericResult<FourierRealReconstructionResult> sequentialReconstruction = reconstructor.Reconstruct(
                sequentialForward.Value.Coefficient.AsSpan(),
                FourierNormalization.Orthonormal,
                CreateContext());
            Assert.True(sequentialReconstruction.IsSuccess);
            FourierTransformResult expectedForward = sequentialForward.Value;
            FourierRealReconstructionResult expectedReconstruction = sequentialReconstruction.Value;
            long[] expectedForwardBits = CoefficientBits(expectedForward);
            long[] expectedReconstructionBits = ReconstructionBits(expectedReconstruction);

            NumericResult<FourierTransformResult>[] forwardConcurrent = new NumericResult<FourierTransformResult>[8];
            NumericResult<FourierRealReconstructionResult>[] reconstructionConcurrent = new NumericResult<FourierRealReconstructionResult>[8];
            Parallel.For(
                0,
                forwardConcurrent.Length,
                index =>
                {
                    forwardConcurrent[index] = service.ForwardReal(signal, FourierNormalization.Orthonormal, CreateContext());
                    reconstructionConcurrent[index] = reconstructor.Reconstruct(
                        expectedForward.Coefficient.AsSpan(),
                        FourierNormalization.Orthonormal,
                        CreateContext());
                });

            for (int index = 0; index < forwardConcurrent.Length; index++)
            {
                Assert.True(forwardConcurrent[index].IsSuccess);
                Assert.True(reconstructionConcurrent[index].IsSuccess);
                Assert.Equal(expectedForwardBits, CoefficientBits(forwardConcurrent[index].Value));
                Assert.Equal(expectedReconstructionBits, ReconstructionBits(reconstructionConcurrent[index].Value));
                Assert.Equal(expectedReconstruction.MaxSymmetryResidual, reconstructionConcurrent[index].Value.MaxSymmetryResidual);
                Assert.Equal(expectedReconstruction.MaxOutputImaginaryResidual, reconstructionConcurrent[index].Value.MaxOutputImaginaryResidual);
                Assert.Equal(expectedForward.InternalTransformLength, forwardConcurrent[index].Value.InternalTransformLength);
                Assert.Equal(expectedReconstruction.Backend.InternalTransformLength, reconstructionConcurrent[index].Value.Backend.InternalTransformLength);
                Assert.Equal(sequentialForward.Warnings.Length, forwardConcurrent[index].Warnings.Length);
                Assert.Equal(sequentialReconstruction.Warnings.Length, reconstructionConcurrent[index].Warnings.Length);
            }

        }
    }

    [Fact]
    public void RealForwardAndReconstructionRunConcurrentlyWithoutInterference()
    {
        FourierTransform service = new();
        FourierRealReconstructor reconstructor = new();
        double[] signal = RealSignalOfLength(512);
        FourierTransformResult expectedForward = service.ForwardReal(signal, FourierNormalization.None, CreateContext()).Value;
        FourierRealReconstructionResult expectedReconstruction = reconstructor.Reconstruct(
            expectedForward.Coefficient.AsSpan(),
            FourierNormalization.None,
            CreateContext()).Value;
        long[] forwardBits = CoefficientBits(expectedForward);
        long[] reconstructionBits = ReconstructionBits(expectedReconstruction);

        FourierTransformResult[] mixed = new FourierTransformResult[8];
        FourierRealReconstructionResult[] reconstructions = new FourierRealReconstructionResult[8];
        Parallel.For(
            0,
            mixed.Length,
            index =>
            {
                mixed[index] = service.ForwardReal(signal, FourierNormalization.None, CreateContext()).Value;
                reconstructions[index] = reconstructor.Reconstruct(mixed[index].Coefficient.AsSpan(), FourierNormalization.None, CreateContext()).Value;
            });

        for (int index = 0; index < mixed.Length; index++)
        {
            Assert.Equal(forwardBits, CoefficientBits(mixed[index]));
            Assert.Equal(reconstructionBits, ReconstructionBits(reconstructions[index]));
        }
    }

    [Fact]
    public void TheCallerOwnedRealSignalIsNeverMutated()
    {
        double[] signal = RealSignalOfLength(256);
        long[] before = SignalBits(signal);
        FourierTransform service = new();
        FourierRealReconstructionResult[] concurrent = new FourierRealReconstructionResult[8];
        Parallel.For(
            0,
            concurrent.Length,
            index =>
            {
                FourierTransformResult forward = service.ForwardReal(signal, FourierNormalization.Backward, CreateContext()).Value;
                concurrent[index] = new FourierRealReconstructor().Reconstruct(forward.Coefficient.AsSpan(), FourierNormalization.Backward, CreateContext()).Value;
            });

        Assert.Equal(before, SignalBits(signal));
        Assert.Equal(256, concurrent[0].Length);
    }

    [Fact]
    public void PublishedRealResultsAreIndependentOfTheCallerOwnedArrays()
    {
        double[] signal = RealSignalOfLength(128);
        FourierTransformResult forward = ForwardReal(signal, FourierNormalization.None);
        long[] forwardBits = CoefficientBits(forward);
        Complex[] coefficient = CoefficientArray(forward);
        FourierRealReconstructionResult reconstruction = Reconstruct(coefficient, FourierNormalization.None);
        long[] reconstructionBits = ReconstructionBits(reconstruction);

        for (int index = 0; index < signal.Length; index++)
        {
            signal[index] = 0d;
        }

        for (int index = 0; index < coefficient.Length; index++)
        {
            coefficient[index] = new Complex(0d, 0d);
        }

        Assert.Equal(forwardBits, CoefficientBits(forward));
        Assert.Equal(reconstructionBits, ReconstructionBits(reconstruction));
    }

    [Fact]
    public void IndependentRealServiceInstancesProduceIdenticalResults()
    {
        double[] signal = RealSignalOfLength(1023);
        FourierTransform firstService = new();
        FourierTransform secondService = new();
        FourierRealReconstructor firstReconstructor = new();
        FourierRealReconstructor secondReconstructor = new();

        FourierTransformResult firstForward = firstService.ForwardReal(signal, FourierNormalization.Orthonormal, CreateContext()).Value;
        FourierTransformResult secondForward = secondService.ForwardReal(signal, FourierNormalization.Orthonormal, CreateContext()).Value;
        Assert.Equal(CoefficientBits(firstForward), CoefficientBits(secondForward));
        Assert.Equal(firstForward.InternalTransformLength, secondForward.InternalTransformLength);
        Assert.Equal(firstForward.BackendPath, secondForward.BackendPath);

        FourierRealReconstructionResult firstReconstruction = firstReconstructor.Reconstruct(
            firstForward.Coefficient.AsSpan(),
            FourierNormalization.Orthonormal,
            CreateContext()).Value;
        FourierRealReconstructionResult secondReconstruction = secondReconstructor.Reconstruct(
            secondForward.Coefficient.AsSpan(),
            FourierNormalization.Orthonormal,
            CreateContext()).Value;
        Assert.Equal(ReconstructionBits(firstReconstruction), ReconstructionBits(secondReconstruction));
        Assert.Equal(firstReconstruction.MaxSymmetryResidual, secondReconstruction.MaxSymmetryResidual);
        Assert.Equal(firstReconstruction.MaxOutputImaginaryResidual, secondReconstruction.MaxOutputImaginaryResidual);
    }

    [Fact]
    public void RealForwardAgreesWithTheIndependentReferenceOnBothBackendPaths()
    {
        foreach (int length in new int[] { 16, 32, 33, 64, 100, 127, 128 })
        {
            double[] signal = RealSignalOfLength(length);
            Complex[] expanded = FourierReference.FromReal(signal);
            Complex[] expected = FourierReference.ForwardDft(expanded);
            double magnitude = FourierReference.MaxComplexModulus(expanded);
            foreach (FourierNormalization normalization in Normalizations())
            {
                FourierTransformResult result = ForwardReal(signal, normalization);
                double bound = FourierReference.AbsoluteErrorBound(
                    length,
                    result.InternalTransformLength,
                    result.ScaleFactor,
                    magnitude);
                Assert.True(FourierReference.MaxCoefficientError(result.Coefficient, FourierReference.Scale(expected, result.ScaleFactor)) <= bound);
            }
        }
    }

    [Fact]
    public void RealReconstructionClosesTheLoopAgainstTheOriginalSignalOnBothBackendPaths()
    {
        foreach (int length in new int[] { 16, 32, 33, 64, 100, 127, 128 })
        {
            double[] signal = RealSignalOfLength(length);
            FourierTransformResult forward = ForwardReal(signal, FourierNormalization.None);
            FourierRealReconstructionResult reconstruction = Reconstruct(forward.Coefficient.AsSpan(), FourierNormalization.None);
            double beta = forward.ScaleFactor * reconstruction.ScaleFactor * (double)length;
            double bound = FourierReference.RelativeReconstructionErrorBound(length, reconstruction.Backend.InternalTransformLength);
            double differenceSquared = 0d;
            double referenceSquared = 0d;
            for (int index = 0; index < length; index++)
            {
                double difference = reconstruction.Value[index] - (signal[index] * beta);
                differenceSquared += difference * difference;
                referenceSquared += (signal[index] * beta) * (signal[index] * beta);
            }

            Assert.True(double.Sqrt(differenceSquared / referenceSquared) <= bound);
        }
    }
}

// The real surface must be isolated from the process-global MathNet Fourier selection exactly as the
// complex surface is (F34/F38), so this fact lives in the nonparallel FourierProviderSelection collection
// because it mutates the global selection.
[Collection("FourierProviderSelection")]
public sealed class FourierRealSurfaceProviderIsolationTests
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

    private static double[] RealSignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    [Fact]
    public void TheRealSurfaceNeverReachesTheDiscriminatingGlobalProvider()
    {
        double[] signal = RealSignalOfLength(64);

        MathNet.Numerics.Providers.FourierTransform.IFourierTransformProvider previous =
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider;
        DiscriminatingFourierTransformProvider discriminator = new();
        try
        {
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = discriminator;

            // Positive control: the global selection really is the discriminating instance while it is
            // installed, and the pre-state is the shared managed singleton, so the zero observations
            // below are not vacuous.
            Assert.True(MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider
                == discriminator);
            Assert.True(previous == MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider.Instance);

            // The services are constructed only after the discriminating provider is the process-global
            // selection, so any backend instance they capture privately cannot be that instance.
            FourierTransform service = new();
            FourierRealReconstructor reconstructor = new();

            NumericResult<FourierTransformResult> forward = service.ForwardReal(signal, FourierNormalization.None, CreateContext());
            Assert.True(forward.IsSuccess);
            NumericResult<FourierRealReconstructionResult> reconstruction = reconstructor.Reconstruct(
                forward.Value.Coefficient.AsSpan(),
                FourierNormalization.None,
                CreateContext());
            Assert.True(reconstruction.IsSuccess);

            // Neither the real forward nor the real reconstruction reached the globally selected
            // discriminator: its real and complex entry points all recorded nothing, so both operations
            // ran on privately owned instances.
            Assert.Equal(0, discriminator.OtherEntryPointCalls);
            Assert.Equal(0, discriminator.ComplexForwardCalls);
            Assert.Equal(0, discriminator.ComplexBackwardCalls);

            // Positive control: an explicit call through the process-global selection does reach the
            // discriminator, is recorded exactly once, and delegates to a managed instance that
            // reproduces the real forward's coefficients bit-for-bit at this radix-2 length.
            Complex[] work = FourierReference.FromReal(signal);
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider.Forward(
                work,
                MathNet.Numerics.Providers.FourierTransform.FourierTransformScaling.NoScaling);
            Assert.Equal(1, discriminator.ComplexForwardCalls);
            Assert.Equal(CoefficientBits(forward.Value), Bits(work));

            Complex[] expanded = FourierReference.FromReal(signal);
            Complex[] expected = FourierReference.ForwardDft(expanded);
            double bound = FourierReference.AbsoluteErrorBound(
                forward.Value.Length,
                forward.Value.InternalTransformLength,
                forward.Value.ScaleFactor,
                FourierReference.MaxComplexModulus(expanded));
            Assert.True(FourierReference.MaxCoefficientError(forward.Value.Coefficient, expected) <= bound);
        }
        finally
        {
            MathNet.Numerics.Providers.FourierTransform.FourierTransformControl.Provider = previous;
        }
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
}
