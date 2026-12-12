using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierConcurrencyTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static FourierTransformResult Forward(ReadOnlySpan<Complex> input, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(input, normalization, CreateContext());
        Assert.True(result.IsSuccess);
        return result.Value;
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
    public void CallerOwnedInputIsNeverMutated()
    {
        Complex[] input = FourierReference.Deterministic(64, 64);
        long[] before = InputBits(input);
        FourierTransformResult result = Forward(input, FourierNormalization.None);
        Assert.Equal(before, InputBits(input));
        Assert.Equal(64, result.Length);
    }

    [Fact]
    public void ResultCoefficientsAreIndependentOfTheCallerOwnedArray()
    {
        Complex[] input = FourierReference.Deterministic(64, 64);
        FourierTransformResult result = Forward(input, FourierNormalization.None);
        long[] resultBits = CoefficientBits(result);
        for (int index = 0; index < input.Length; index++)
        {
            input[index] = new Complex(0d, 0d);
        }

        Assert.Equal(resultBits, CoefficientBits(result));
    }

    [Fact]
    public void ConcurrentTransformsOnOneServiceAreBitwiseDeterministic()
    {
        FourierTransform service = new();
        Complex[] input = FourierReference.Deterministic(256, 256);
        FourierTransformResult expected = service.Forward(input, FourierNormalization.Orthonormal, CreateContext()).Value;
        long[] expectedBits = CoefficientBits(expected);
        FourierTransformResult[] concurrent = new FourierTransformResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.Forward(input, FourierNormalization.Orthonormal, CreateContext()).Value);
        Assert.All(concurrent, result => Assert.Equal(expectedBits, CoefficientBits(result)));
    }

    [Fact]
    public void ForwardAndInverseTransformsRunConcurrentlyWithoutInterference()
    {
        FourierTransform service = new();
        Complex[] input = FourierReference.Deterministic(128, 128);
        FourierTransformResult expectedForward = service.Forward(input, FourierNormalization.None, CreateContext()).Value;
        FourierTransformResult expectedInverse = service.Inverse(input, FourierNormalization.None, CreateContext()).Value;
        FourierTransformResult[] concurrent = new FourierTransformResult[8];
        Parallel.For(
            0,
            concurrent.Length,
            index => concurrent[index] = index % 2 == 0
                ? service.Forward(input, FourierNormalization.None, CreateContext()).Value
                : service.Inverse(input, FourierNormalization.None, CreateContext()).Value);
        for (int index = 0; index < concurrent.Length; index++)
        {
            long[] expectedBits = CoefficientBits(index % 2 == 0 ? expectedForward : expectedInverse);
            Assert.Equal(expectedBits, CoefficientBits(concurrent[index]));
        }
    }

    [Fact]
    public void IndependentServiceInstancesProduceIdenticalResults()
    {
        Complex[] input = FourierReference.Deterministic(512, 512);
        FourierTransform first = new();
        FourierTransform second = new();
        FourierTransformResult firstResult = first.Forward(input, FourierNormalization.Orthonormal, CreateContext()).Value;
        FourierTransformResult secondResult = second.Forward(input, FourierNormalization.Orthonormal, CreateContext()).Value;
        Assert.Equal(CoefficientBits(firstResult), CoefficientBits(secondResult));
        Assert.Equal(firstResult.InternalTransformLength, secondResult.InternalTransformLength);
    }

    [Fact]
    public void BackendProvenanceRecordsThePrivateInstanceSource()
    {
        FourierTransformResult result = Forward(FourierReference.Deterministic(16, 16), FourierNormalization.None);
        Assert.Equal("private-instance", FourierBackendProvenance.ProviderSource);
        Assert.Equal("ManagedFourierTransformProvider", FourierBackendProvenance.ProviderName);
        Assert.Equal("MathNet.Numerics 5.0.0", FourierBackendProvenance.DependencyVersion);
        Assert.Equal("NoScaling", FourierBackendProvenance.ScalingRequested);
        Assert.Equal(result.BackendPath, result.Backend.BackendPath);
        Assert.Equal(result.InternalTransformLength, result.Backend.InternalTransformLength);
    }

    [Fact]
    public void ConcurrentTransformsDoNotMutateTheCallerInput()
    {
        Complex[] input = FourierReference.Deterministic(256, 256);
        long[] before = InputBits(input);
        FourierTransform service = new();
        FourierTransformResult[] concurrent = new FourierTransformResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.Forward(input, FourierNormalization.None, CreateContext()).Value);
        Assert.Equal(before, InputBits(input));
    }

    // F34: forward and inverse operations share one service instance across the radix-2 and Bluestein
    // paths, and every concurrent observation must equal the sequential one bit-for-bit, including
    // metadata and warnings. MathNet's shared parallel infrastructure is not claimed to be isolated.
    [Fact]
    public void SequentialAndConcurrentResultsAgreeAcrossLengthsAndDirections()
    {
        FourierTransform service = new();
        foreach (int length in new int[] { 256, 1024, 1023, 1025 })
        {
            Complex[] input = FourierReference.Deterministic(length, length + 13);
            long[] inputBefore = InputBits(input);
            NumericResult<FourierTransformResult> sequentialForward = service.Forward(input, FourierNormalization.Orthonormal, CreateContext());
            NumericResult<FourierTransformResult> sequentialInverse = service.Inverse(input, FourierNormalization.Backward, CreateContext());
            Assert.True(sequentialForward.IsSuccess);
            Assert.True(sequentialInverse.IsSuccess);

            NumericResult<FourierTransformResult>[] concurrent = new NumericResult<FourierTransformResult>[8];
            FourierDirection[] requested = new FourierDirection[8];
            Parallel.For(
                0,
                concurrent.Length,
                index =>
                {
                    requested[index] = index % 2 == 0 ? FourierDirection.Forward : FourierDirection.Inverse;
                    concurrent[index] = requested[index] == FourierDirection.Forward
                        ? service.Forward(input, FourierNormalization.Orthonormal, CreateContext())
                        : service.Inverse(input, FourierNormalization.Backward, CreateContext());
                });

            for (int index = 0; index < concurrent.Length; index++)
            {
                NumericResult<FourierTransformResult> result = concurrent[index];
                Assert.True(result.IsSuccess);

                // The expectation is chosen from the original invocation index and the direction that call
                // requested, not from the metadata of the result that happened to be produced.
                Assert.Equal(requested[index], result.Value.Direction);
                NumericResult<FourierTransformResult> expected = requested[index] == FourierDirection.Forward
                    ? sequentialForward
                    : sequentialInverse;
                AssertEquivalent(expected, result);
            }

            Assert.Equal(inputBefore, InputBits(input));
        }
    }

    private static void AssertEquivalent(NumericResult<FourierTransformResult> expected, NumericResult<FourierTransformResult> actual)
    {
        FourierTransformResult a = expected.Value;
        FourierTransformResult b = actual.Value;
        long[] aBits = CoefficientBits(a);
        long[] bBits = CoefficientBits(b);
        Assert.Equal(aBits, bBits);
        Assert.Equal(a.Length, b.Length);
        Assert.Equal(a.Direction, b.Direction);
        Assert.Equal(a.Normalization, b.Normalization);
        Assert.True(a.ScaleFactor == b.ScaleFactor);
        Assert.Equal(a.BackendPath, b.BackendPath);
        Assert.Equal(a.InternalTransformLength, b.InternalTransformLength);
        Assert.Equal(a.Algorithm.Id, b.Algorithm.Id);
        Assert.Equal(expected.Warnings.Length, actual.Warnings.Length);
        for (int index = 0; index < expected.Warnings.Length; index++)
        {
            Assert.Equal(expected.Warnings[index].Code, actual.Warnings[index].Code);
            Assert.Equal(expected.Warnings[index].Message, actual.Warnings[index].Message);
        }
    }

    private static long[] InputBits(Complex[] input)
    {
        long[] bits = new long[input.Length * 2];
        for (int index = 0; index < input.Length; index++)
        {
            bits[index * 2] = BitConverter.DoubleToInt64Bits(input[index].Real);
            bits[(index * 2) + 1] = BitConverter.DoubleToInt64Bits(input[index].Imaginary);
        }

        return bits;
    }
}
