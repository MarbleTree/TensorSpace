using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.3 real-input forward transform: the real signal is expanded directly into the operation-owned complex
// working buffer and the accepted complex forward pipeline runs unchanged, so ForwardReal is bitwise equal to
// Forward on the zero-imaginary expansion.
public sealed class FourierRealForwardTests
{
    private static NumericContext CreateContext(int maxIterations = 8_000_000, int maxMemoryMegabytes = 512)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, null));
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }

    private static readonly double[] SmallSignal = [1d, 2d, 3d, 4d];

    private static readonly int[] Lengths = [1, 2, 3, 4, 5, 7, 8, 9, 16, 17, 31, 32, 127, 128, 1023, 1024];

    private static double[] SignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static long[] SignalBits(double[] signal)
    {
        long[] bits = new long[signal.Length];
        for (int index = 0; index < signal.Length; index++)
        {
            bits[index] = System.BitConverter.DoubleToInt64Bits(signal[index]);
        }

        return bits;
    }

    private static long[] CoefficientBits(FourierTransformResult result)
    {
        long[] bits = new long[result.Length * 2];
        for (int index = 0; index < result.Length; index++)
        {
            bits[index * 2] = System.BitConverter.DoubleToInt64Bits(result.Coefficient[index].Real);
            bits[(index * 2) + 1] = System.BitConverter.DoubleToInt64Bits(result.Coefficient[index].Imaginary);
        }

        return bits;
    }

    private static FourierBackendAdapter CountingAdapter(int[] counter)
    {
        return new FourierBackendAdapter(
            work =>
            {
                counter[0]++;
                return work;
            },
            work =>
            {
                counter[0]++;
                return work;
            });
    }

    [Fact]
    public void ForwardRealEqualsForwardOnTheZeroImaginaryExpansion()
    {
        foreach (int length in Lengths)
        {
            double[] signal = SignalOfLength(length);
            Complex[] expanded = FourierReference.FromReal(signal);
            foreach (FourierNormalization normalization in EnumValues())
            {
                NumericResult<FourierTransformResult> realInput = new FourierTransform().ForwardReal(
                    signal,
                    normalization,
                    CreateContext());
                NumericResult<FourierTransformResult> complexInput = new FourierTransform().Forward(
                    expanded,
                    normalization,
                    CreateContext());

                Assert.True(realInput.IsSuccess);
                Assert.True(complexInput.IsSuccess);
                FourierTransformResult real = realInput.Value;
                FourierTransformResult complex = complexInput.Value;

                Assert.Equal(real.Length, complex.Length);
                Assert.Equal(real.Direction, complex.Direction);
                Assert.Equal(real.Normalization, complex.Normalization);
                Assert.Equal(real.ScaleFactor, complex.ScaleFactor);
                Assert.Equal(real.BackendPath, complex.BackendPath);
                Assert.Equal(real.InternalTransformLength, complex.InternalTransformLength);
                Assert.Equal("fourier.real-forward", real.Algorithm.Id);
                Assert.Equal("fourier.forward", complex.Algorithm.Id);
                Assert.Equal(CoefficientBits(real), CoefficientBits(complex));
            }
        }
    }

    [Fact]
    public void RealFixturesMatchTheIndependentReferenceWithinTheAcceptedBound()
    {
        // A real impulse and a constant real signal, compared against the independent O(N^2) reference DFT of
        // the zero-imaginary expansion using the accepted single-transform error model. The expansion's
        // imaginary parts are exactly zero, so no imaginary input error enters the bound.
        double[] impulse = new double[8];
        impulse[3] = 1d;
        FourierTransformResult impulseResult = new FourierTransform().ForwardReal(
            impulse,
            FourierNormalization.None,
            CreateContext()).Value;
        Complex[] impulseExpanded = FourierReference.FromReal(impulse);
        Complex[] impulseExpected = FourierReference.ForwardDft(impulseExpanded);
        double impulseBound = FourierReference.AbsoluteErrorBound(
            impulseResult.Length,
            impulseResult.InternalTransformLength,
            impulseResult.ScaleFactor,
            FourierReference.MaxComplexModulus(impulseExpanded));
        Assert.True(FourierReference.MaxCoefficientError(impulseResult.Coefficient, impulseExpected) <= impulseBound);
        for (int bin = 0; bin < impulseResult.Length; bin++)
        {
            Assert.True(double.Abs(Complex.Abs(impulseResult.Coefficient[bin]) - 1d) <= 1e-12d);
        }

        double[] constant = new double[16];
        for (int index = 0; index < constant.Length; index++)
        {
            constant[index] = 2.5d;
        }

        FourierTransformResult constantResult = new FourierTransform().ForwardReal(
            constant,
            FourierNormalization.None,
            CreateContext()).Value;
        Complex[] constantExpanded = FourierReference.FromReal(constant);
        Complex[] constantExpected = FourierReference.ForwardDft(constantExpanded);
        double constantBound = FourierReference.AbsoluteErrorBound(
            constantResult.Length,
            constantResult.InternalTransformLength,
            constantResult.ScaleFactor,
            FourierReference.MaxComplexModulus(constantExpanded));
        Assert.True(FourierReference.MaxCoefficientError(constantResult.Coefficient, constantExpected) <= constantBound);
        Assert.True(double.Abs(constantResult.Coefficient[0].Real - 40d) <= constantBound);
        for (int bin = 1; bin < constantResult.Length; bin++)
        {
            Assert.True(double.Abs(constantResult.Coefficient[bin].Real) <= constantBound);
            Assert.True(double.Abs(constantResult.Coefficient[bin].Imaginary) <= constantBound);
        }
    }

    [Fact]
    public void ForwardRealReportsTheRegisteredRealForwardDescriptor()
    {
        FourierTransformResult result = new FourierTransform().ForwardReal(
            SmallSignal,
            FourierNormalization.Orthonormal,
            CreateContext()).Value;

        Assert.Equal("fourier.real-forward", result.Algorithm.Id);
        Assert.Equal(new Version(1, 0, 0), result.Algorithm.Version);
        Assert.Equal(AlgorithmCapability.Transform, result.Algorithm.Capability);
        Assert.Equal("none", result.Algorithm.RequiredSamplingAssumption);
        Assert.Equal("1", result.Algorithm.OptionsSchemaVersion);
        Assert.Equal("1", result.Algorithm.OutputSchemaVersion);
        Assert.Equal(FourierDirection.Forward, result.Direction);
        Assert.Equal(FourierNormalization.Orthonormal, result.Normalization);
        Assert.Equal(1d / Math.Sqrt(4d), result.ScaleFactor);
    }

    [Fact]
    public void ForwardRealWorkRowIsThePlanRowPlusOneUnitPerElement()
    {
        int[] lengths = [1, 8, 1023, 65_536];
        long[] planWork = [6L, 72L, 87_037L, 1_441_792L];
        long[] realWork = [7L, 80L, 88_060L, 1_507_328L];
        for (int row = 0; row < lengths.Length; row++)
        {
            int length = lengths[row];
            FourierTransformPlan plan = FourierTransformPlan.Create(length);
            Assert.Equal(planWork[row], plan.WorkUnits);
            Assert.Equal(realWork[row], checked(plan.WorkUnits + (long)length));

            double[] signal = SignalOfLength(length);
            NumericResult<FourierTransformResult> admitted = new FourierTransform().ForwardReal(
                signal,
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget((int)realWork[row], 512, null)));
            Assert.True(admitted.IsSuccess);

            NumericResult<FourierTransformResult> rejected = new FourierTransform().ForwardReal(
                signal,
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget((int)(realWork[row] - 1L), 512, null)));
            Assert.False(rejected.IsSuccess);
            Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
            Assert.Contains(realWork[row].ToString(), rejected.ErrorMessage);
        }
    }

    [Fact]
    public void ForwardRealMemoryRowIsTheComplexPlanRow()
    {
        // A length-65,536 radix-2 real-input forward transform owns 2,098,176 bytes: 16N of working buffer
        // (the expansion target) plus 16N of published complex coefficients plus the 1024-byte allowance.
        double[] signal = SignalOfLength(65_536);
        NumericResult<FourierTransformResult> rejected = new FourierTransform().ForwardReal(
            signal,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 2, null)));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("2098176", rejected.ErrorMessage);

        NumericResult<FourierTransformResult> admitted = new FourierTransform().ForwardReal(
            signal,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 3, null)));
        Assert.True(admitted.IsSuccess);
        Assert.Equal(2_098_176L, FourierTransformPlan.Create(65_536).MemoryBytes);
    }

    [Fact]
    public void ForwardRealRejectsNonFiniteRealInputBeforeAnyBackendCall()
    {
        int[] counter = [0];
        FourierTransform service = new(CountingAdapter(counter));
        double[] signal = SignalOfLength(16);
        signal[5] = double.PositiveInfinity;
        NumericResult<FourierTransformResult> result = service.ForwardReal(
            signal,
            FourierNormalization.None,
            CreateContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteInput, result.ErrorCode);
        Assert.Contains("element 5", result.ErrorMessage);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void ForwardRealRejectsEmptyInputWithoutReadingTheSignal()
    {
        double[] empty = [];
        NumericResult<FourierTransformResult> result = new FourierTransform().ForwardReal(
            empty,
            FourierNormalization.None,
            CreateContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.EmptyInput, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierTransformResult? published));
    }

    [Fact]
    public void ForwardRealRejectsAnInvalidNormalizationBeforeAnyWork()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransform().ForwardReal(SmallSignal, (FourierNormalization)99, CreateContext()));
        Assert.Throws<ArgumentNullException>(
            () => new FourierTransform().ForwardReal(SmallSignal, FourierNormalization.None, null!));
    }

    [Fact]
    public void ForwardRealNeverWritesThroughTheCallerSignal()
    {
        double[] signal = SignalOfLength(1023);
        long[] before = SignalBits(signal);
        NumericResult<FourierTransformResult> result = new FourierTransform().ForwardReal(
            signal,
            FourierNormalization.Orthonormal,
            CreateContext());
        Assert.True(result.IsSuccess);
        Assert.Equal(before, SignalBits(signal));

        // Later mutation of the caller's buffer cannot change the published result.
        double publishedFirstCoefficient = result.Value.Coefficient[0].Real;
        signal[0] = 12345d;
        Assert.Equal(publishedFirstCoefficient, result.Value.Coefficient[0].Real);
    }

    [Fact]
    public void ForwardRealIsConcurrencySafeOnOneServiceInstance()
    {
        FourierTransform service = new();
        double[] signal = SignalOfLength(1023);
        FourierTransformResult expected = service.ForwardReal(
            signal,
            FourierNormalization.Orthonormal,
            CreateContext()).Value;
        long[] expectedBits = CoefficientBits(expected);

        FourierTransformResult[] concurrent = new FourierTransformResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.ForwardReal(signal, FourierNormalization.Orthonormal, CreateContext()).Value);
        Assert.All(concurrent, result => Assert.Equal(expectedBits, CoefficientBits(result)));
        Assert.Equal(expected.InternalTransformLength, concurrent[0].InternalTransformLength);
    }

    [Fact]
    public void ForwardRealSupportsEveryNormalizationModeAtOddAndEvenLengths()
    {
        foreach (int length in new int[] { 1, 2, 3, 7, 8, 9, 16 })
        {
            double[] signal = SignalOfLength(length);
            foreach (FourierNormalization normalization in EnumValues())
            {
                NumericResult<FourierTransformResult> result = new FourierTransform().ForwardReal(
                    signal,
                    normalization,
                    CreateContext());
                Assert.True(result.IsSuccess);
                Assert.Equal(
                    FourierReference.IdealScaleFactor(normalization, FourierDirection.Forward, length),
                    result.Value.ScaleFactor);
                Assert.Equal(length, result.Value.Coefficient.Length);
                Assert.Equal(FourierDirection.Forward, result.Value.Direction);
                Assert.Equal("fourier.real-forward", result.Value.Algorithm.Id);
            }
        }
    }
}
