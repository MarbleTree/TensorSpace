using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.3 real reconstruction: the full complex spectrum is validated for conjugate symmetry with the accepted
// F28 comparison, inverted through the accepted backend, and published as real values only.
public sealed class FourierRealReconstructionTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static NumericContext TolerantContext(double absoluteTolerance, double relativeTolerance)
    {
        return new NumericContext(
            absoluteTolerance: absoluteTolerance,
            relativeTolerance: relativeTolerance,
            budget: new NumericBudget(8_000_000, 512, null));
    }

    private static FourierNormalization[] EnumValues()
    {
        return [FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal, FourierNormalization.None];
    }

    // An exactly conjugate-symmetric spectrum: DC and Nyquist are real, and each ordinary pair is an exact
    // conjugate, so every symmetry residual is exactly zero.
    private static readonly Complex[] SymmetricSpectrum =
    [
        new Complex(8d, 0d),
        new Complex(1d, 1d),
        new Complex(2d, 2d),
        new Complex(3d, 3d),
        new Complex(0d, 0d),
        new Complex(3d, -3d),
        new Complex(2d, -2d),
        new Complex(1d, -1d),
    ];

    private static readonly double[] SmallSignal = [1d, 2d, 3d, 4d];

    private const double LargestFinite = double.MaxValue;

    private static readonly int[] Lengths = [1, 2, 3, 4, 5, 7, 8, 9, 16, 127, 128, 1023];

    private static double[] SignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static double MaximumPublishedImaginary(FourierTransformResult inverse)
    {
        double maximum = 0d;
        for (int index = 0; index < inverse.Length; index++)
        {
            maximum = double.Max(maximum, double.Abs(inverse.Coefficient[index].Imaginary));
        }

        return maximum;
    }

    private static Complex[] CopySpectrum(Complex[] source)
    {
        Complex[] copy = new Complex[source.Length];
        for (int index = 0; index < source.Length; index++)
        {
            copy[index] = source[index];
        }

        return copy;
    }

    private static long[] SpectrumBits(Complex[] spectrum)
    {
        long[] bits = new long[spectrum.Length * 2];
        for (int index = 0; index < spectrum.Length; index++)
        {
            bits[index * 2] = System.BitConverter.DoubleToInt64Bits(spectrum[index].Real);
            bits[(index * 2) + 1] = System.BitConverter.DoubleToInt64Bits(spectrum[index].Imaginary);
        }

        return bits;
    }

    [Fact]
    public void ReconstructRestoresTheRealSignalOfForwardReal()
    {
        foreach (int length in Lengths)
        {
            double[] signal = SignalOfLength(length);
            foreach (FourierNormalization forwardMode in EnumValues())
            {
                FourierTransformResult forward = new FourierTransform().ForwardReal(
                    signal,
                    forwardMode,
                    CreateContext()).Value;

                foreach (FourierNormalization inverseMode in EnumValues())
                {
                    NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
                        forward.Coefficient.AsSpan(),
                        inverseMode,
                        CreateContext());
                    Assert.True(result.IsSuccess);
                    FourierRealReconstructionResult reconstruction = result.Value;

                    Assert.Equal(length, reconstruction.Length);
                    Assert.Equal(length, reconstruction.Value.Length);
                    Assert.Equal(FourierDirection.Inverse, reconstruction.Direction);
                    Assert.Equal(inverseMode, reconstruction.Normalization);
                    Assert.Equal("fourier.real-reconstruct", reconstruction.Algorithm.Id);

                    double beta = FourierReference.IdealRoundTripFactor(
                        forwardMode,
                        FourierDirection.Forward,
                        inverseMode,
                        FourierDirection.Inverse,
                        length);
                    double differenceSquared = 0d;
                    double referenceSquared = 0d;
                    for (int index = 0; index < length; index++)
                    {
                        double expected = beta * signal[index];
                        double difference = reconstruction.Value[index] - expected;
                        differenceSquared += difference * difference;
                        referenceSquared += expected * expected;
                    }

                    double relativeError = referenceSquared == 0d
                        ? (differenceSquared == 0d ? 0d : double.PositiveInfinity)
                        : double.Sqrt(differenceSquared) / double.Sqrt(referenceSquared);
                    Assert.True(relativeError <= FourierReference.RelativeReconstructionErrorBound(length, forward.InternalTransformLength));
                }
            }
        }
    }

    [Fact]
    public void ExactlySymmetricSpectrumReportsAnExactlyZeroSymmetryResidual()
    {
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            SymmetricSpectrum,
            FourierNormalization.Backward,
            CreateContext());
        Assert.True(result.IsSuccess);
        Assert.Equal(0d, result.Value.MaxSymmetryResidual);
        Assert.True(result.Value.MaxOutputImaginaryResidual <= 2.2737367544323206e-13d);
    }

    [Fact]
    public void ReconstructEqualsInverseOnTheSameSpectrum()
    {
        foreach (int length in new int[] { 1, 2, 3, 4, 7, 8, 16, 127, 1023 })
        {
            double[] signal = SignalOfLength(length);
            Complex[] spectrum = new FourierTransform().ForwardReal(
                signal,
                FourierNormalization.Orthonormal,
                CreateContext()).Value.Coefficient.ToArray();

            foreach (FourierNormalization normalization in EnumValues())
            {
                NumericResult<FourierRealReconstructionResult> reconstruction = new FourierRealReconstructor().Reconstruct(
                    spectrum,
                    normalization,
                    CreateContext());
                FourierTransformResult inverse = new FourierTransform().Inverse(
                    spectrum,
                    normalization,
                    CreateContext()).Value;

                Assert.True(reconstruction.IsSuccess);
                Assert.Equal(inverse.ScaleFactor, reconstruction.Value.ScaleFactor);
                Assert.Equal(inverse.InternalTransformLength, reconstruction.Value.Backend.InternalTransformLength);
                Assert.Equal(inverse.BackendPath, reconstruction.Value.Backend.BackendPath);
                Assert.Equal(
                    MaximumPublishedImaginary(inverse),
                    reconstruction.Value.MaxOutputImaginaryResidual);
                for (int index = 0; index < length; index++)
                {
                    Assert.Equal(
                        inverse.Coefficient[index].Real,
                        reconstruction.Value.Value[index]);
                }
            }
        }
    }

    [Fact]
    public void SymmetryResidualIsReportedInOriginalInputUnits()
    {
        // Scaling the spectrum by a power of two scales the reported symmetry residual identically, while the
        // reported scale factor is a property of the normalization and length only.
        Complex[] scaled = CopySpectrum(SymmetricSpectrum);
        for (int index = 0; index < SymmetricSpectrum.Length; index++)
        {
            Complex element = SymmetricSpectrum[index];
            scaled[index] = new Complex(element.Real * 4d, element.Imaginary * 4d);
        }

        Complex[] perturbed = CopySpectrum(scaled);
        perturbed[7] = new Complex(perturbed[7].Real + 4e-13d, perturbed[7].Imaginary);
        Complex[] reference = CopySpectrum(SymmetricSpectrum);
        reference[7] = new Complex(reference[7].Real + 1e-13d, reference[7].Imaginary);

        NumericContext context = TolerantContext(1e-5d, 1e-8d);
        FourierRealReconstructionResult referenceResult = new FourierRealReconstructor().Reconstruct(
            reference,
            FourierNormalization.Backward,
            context).Value;
        FourierRealReconstructionResult scaledResult = new FourierRealReconstructor().Reconstruct(
            perturbed,
            FourierNormalization.Backward,
            context).Value;

        Assert.Equal(4d * referenceResult.MaxSymmetryResidual, scaledResult.MaxSymmetryResidual);
        Assert.Equal(referenceResult.ScaleFactor, scaledResult.ScaleFactor);
    }

    [Fact]
    public void OutputResidualIsReportedInNormalizedInverseOutputUnits()
    {
        // The same spectrum reconstructed with None (scale 1) and Backward (scale 1/N) reports residuals that
        // differ by exactly the reported scale factor, so the two diagnostics never share units.
        Complex[] spectrum = CopySpectrum(SymmetricSpectrum);
        spectrum[7] = new Complex(spectrum[7].Real + 1e-13d, spectrum[7].Imaginary);

        FourierRealReconstructionResult unscaled = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.None,
            TolerantContext(1e-5d, 1e-8d)).Value;
        FourierRealReconstructionResult backward = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            TolerantContext(1e-5d, 1e-8d)).Value;

        Assert.Equal(8d * backward.MaxOutputImaginaryResidual, unscaled.MaxOutputImaginaryResidual);
        Assert.Equal(0.125d, backward.ScaleFactor);
        Assert.Equal(1d, unscaled.ScaleFactor);
        Assert.Equal(unscaled.MaxSymmetryResidual, backward.MaxSymmetryResidual);
    }

    [Fact]
    public void ApproximateSymmetryPassesTheInputAndFailsTheOutput()
    {
        // The perturbed partner is inside the input tolerance, so the input is accepted; the imaginary content
        // it contributes to the inverse output is far above the output acceptance threshold, so the operation
        // fails without discarding it.
        Complex[] spectrum = CopySpectrum(SymmetricSpectrum);
        spectrum[7] = new Complex(spectrum[7].Real + 1e-6d, spectrum[7].Imaginary);
        long[] before = SpectrumBits(spectrum);

        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            TolerantContext(1e-5d, 1e-8d));
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.RealPartNotRepresentable, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierRealReconstructionResult? published));
        Assert.Equal(before, SpectrumBits(spectrum));

        FourierTransformResult inverse = new FourierTransform().Inverse(
            spectrum,
            FourierNormalization.Backward,
            CreateContext()).Value;
        double observed = MaximumPublishedImaginary(inverse);
        Assert.True(2.2737367544323206e-13d < observed);
    }

    [Fact]
    public void ConjugateSymmetryFailuresAreReportedBeforeTheBackendRuns()
    {
        int[] counter = [0];
        FourierRealReconstructor service = new(FourierRealReconstructionTests.CountingAdapter(counter));

        // A single perturbed partner outside the tolerance.
        Complex[] perturbedPartner = CopySpectrum(SymmetricSpectrum);
        perturbedPartner[7] = new Complex(perturbedPartner[7].Real + 1e-3d, perturbedPartner[7].Imaginary);
        AssertFailure(service.Reconstruct(perturbedPartner, FourierNormalization.Backward, TolerantContext(1e-5d, 1e-8d)));
        Assert.Equal(0, counter[0]);

        // A nonzero DC imaginary part.
        Complex[] nonzeroDc = CopySpectrum(SymmetricSpectrum);
        nonzeroDc[0] = new Complex(nonzeroDc[0].Real, 1e-3d);
        AssertFailure(service.Reconstruct(nonzeroDc, FourierNormalization.Backward, TolerantContext(1e-5d, 1e-8d)));
        Assert.Equal(0, counter[0]);

        // A nonzero Nyquist imaginary part at an even length.
        Complex[] nonzeroNyquist = CopySpectrum(SymmetricSpectrum);
        nonzeroNyquist[4] = new Complex(nonzeroNyquist[4].Real, 1e-3d);
        AssertFailure(service.Reconstruct(nonzeroNyquist, FourierNormalization.Backward, TolerantContext(1e-5d, 1e-8d)));
        Assert.Equal(0, counter[0]);

        // An odd length has no Nyquist bin, so only the DC bin is self-paired. The values are real and palindromic,
        // which is an exactly conjugate-symmetric input whose every symmetry residual is zero; because the counting
        // adapter returns its working array unchanged, this accepted input also passes the imaginary-residual
        // acceptance and is the only one of the four that reaches the backend.
        Complex[] odd = [new Complex(5d, 0d), new Complex(1d, 0d), new Complex(3d, 0d), new Complex(3d, 0d), new Complex(1d, 0d)];
        Assert.True(service.Reconstruct(odd, FourierNormalization.Backward, CreateContext()).IsSuccess);
        Assert.Equal(1, counter[0]);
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

    private static void AssertFailure(NumericResult<FourierRealReconstructionResult> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierRealReconstructionResult? published));
    }

    [Fact]
    public void InclusiveBoundaryIsAssertedThroughThePublicOperation()
    {
        // The pair (1, 7) has a residual of exactly 3.0 and a comparison scale of 1.5.
        Complex[] spectrum = new Complex[8];
        spectrum[1] = new Complex(1.5d, 0d);
        spectrum[7] = new Complex(-1.5d, 0d);

        // One ulp below the boundary rejects with the symmetry code.
        NumericResult<FourierRealReconstructionResult> below = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            TolerantContext(2.9999999999999996d, double.Epsilon));
        Assert.False(below.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, below.ErrorCode);

        // Boundary equality accepts the input; the large imaginary content then fails the output contract.
        NumericResult<FourierRealReconstructionResult> at = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            TolerantContext(3d, double.Epsilon));
        Assert.False(at.IsSuccess);
        Assert.Equal(FourierErrorCodes.RealPartNotRepresentable, at.ErrorCode);

        // One ulp above the boundary also accepts the input and fails only at the output contract.
        NumericResult<FourierRealReconstructionResult> above = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            TolerantContext(3.0000000000000004d, double.Epsilon));
        Assert.False(above.IsSuccess);
        Assert.Equal(FourierErrorCodes.RealPartNotRepresentable, above.ErrorCode);
    }

    [Fact]
    public void ReconstructNeverRepairsAnAsymmetricInput()
    {
        Complex[] spectrum = CopySpectrum(SymmetricSpectrum);
        spectrum[3] = new Complex(-7d, 9d);
        long[] before = SpectrumBits(spectrum);

        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            CreateContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, result.ErrorCode);
        Assert.Equal(before, SpectrumBits(spectrum));
        Assert.Contains("bins 3 and 5", result.ErrorMessage);
    }

    [Fact]
    public void LengthOneReconstructionHasOnlyTheDcBin()
    {
        Complex[] spectrum = [new Complex(2.5d, 0d)];
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.None,
            CreateContext());
        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Length);
        Assert.Equal(2.5d, result.Value.Value[0]);
        Assert.Equal(0d, result.Value.MaxSymmetryResidual);
        Assert.Equal(0d, result.Value.MaxOutputImaginaryResidual);

        Complex[] nonzeroImaginary = [new Complex(2.5d, 1e-3d)];
        NumericResult<FourierRealReconstructionResult> rejected = new FourierRealReconstructor().Reconstruct(
            nonzeroImaginary,
            FourierNormalization.None,
            TolerantContext(1e-5d, 1e-8d));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, rejected.ErrorCode);
        Assert.Contains("bin 0", rejected.ErrorMessage);
    }

    [Fact]
    public void ReconstructRejectsEmptyInputAndInvalidArguments()
    {
        Complex[] empty = [];
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            empty,
            FourierNormalization.Backward,
            CreateContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.EmptyInput, result.ErrorCode);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierRealReconstructor().Reconstruct(SymmetricSpectrum, (FourierNormalization)99, CreateContext()));
        Assert.Throws<ArgumentNullException>(
            () => new FourierRealReconstructor().Reconstruct(SymmetricSpectrum, FourierNormalization.None, null!));
    }

    [Fact]
    public void ReconstructRejectsNonFiniteInputBeforeSymmetryComparison()
    {
        Complex[] spectrum = CopySpectrum(SymmetricSpectrum);
        spectrum[2] = new Complex(double.PositiveInfinity, 0d);
        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            CreateContext());
        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.NonFiniteInput, result.ErrorCode);
        Assert.Contains("element 2", result.ErrorMessage);
    }

    [Fact]
    public void ReconstructIsConcurrencySafeOnOneServiceInstance()
    {
        FourierRealReconstructor service = new();
        Complex[] spectrum = new FourierTransform().ForwardReal(
            SignalOfLength(127),
            FourierNormalization.Orthonormal,
            CreateContext()).Value.Coefficient.ToArray();

        FourierRealReconstructionResult expected = service.Reconstruct(
            spectrum,
            FourierNormalization.Orthonormal,
            CreateContext()).Value;
        double[] expectedValues = expected.Value.ToArray();

        FourierRealReconstructionResult[] concurrent = new FourierRealReconstructionResult[8];
        Parallel.For(0, concurrent.Length, index => concurrent[index] = service.Reconstruct(spectrum, FourierNormalization.Orthonormal, CreateContext()).Value);
        Assert.All(concurrent, result => Assert.Equal(expectedValues, result.Value.ToArray()));
        Assert.All(concurrent, result => Assert.Equal(expected.MaxSymmetryResidual, result.MaxSymmetryResidual));
        Assert.All(concurrent, result => Assert.Equal(expected.MaxOutputImaginaryResidual, result.MaxOutputImaginaryResidual));
    }

    [Fact]
    public void SymmetryDiagnosticsNameTheFailingBinAndNothingElse()
    {
        // F99 moved the bin label out of the symmetry loop, so it is built only where a failure is returned.
        // The published diagnostic content is unchanged: an ordinary pair names both bins, a self-paired bin
        // names one, and each failure classification keeps its own sentence.
        Complex[] pairViolation = new Complex[8];
        pairViolation[1] = new Complex(1.5d, 0d);
        pairViolation[7] = new Complex(-1.5d, 0d);
        NumericResult<FourierRealReconstructionResult> pairRejected = new FourierRealReconstructor().Reconstruct(
            pairViolation,
            FourierNormalization.Backward,
            TolerantContext(2.9999999999999996d, double.Epsilon));
        Assert.False(pairRejected.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, pairRejected.ErrorCode);
        Assert.Contains("Conjugate symmetry is violated at bins 1 and 7:", pairRejected.ErrorMessage);

        Complex[] selfViolation = new Complex[8];
        selfViolation[0] = new Complex(8d, 1e-6d);
        NumericResult<FourierRealReconstructionResult> selfRejected = new FourierRealReconstructor().Reconstruct(
            selfViolation,
            FourierNormalization.Backward,
            TolerantContext(0d, double.Epsilon));
        Assert.False(selfRejected.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, selfRejected.ErrorCode);
        Assert.Contains("Conjugate symmetry is violated at bin 0:", selfRejected.ErrorMessage);

        // The tolerance expression overflows at the ordinary pair, so the operands of the tolerance are
        // reported rather than an infinite bound.
        Complex[] pairTolerance = new Complex[8];
        pairTolerance[1] = new Complex(LargestFinite / 2d, 0d);
        pairTolerance[7] = new Complex(-LargestFinite / 2d, 0d);
        NumericResult<FourierRealReconstructionResult> pairToleranceFailure = new FourierRealReconstructor().Reconstruct(
            pairTolerance,
            FourierNormalization.Backward,
            TolerantContext(LargestFinite, 2d));
        Assert.False(pairToleranceFailure.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, pairToleranceFailure.ErrorCode);
        Assert.Contains("The conjugate-symmetry tolerance for bins 1 and 7 overflowed", pairToleranceFailure.ErrorMessage);

        Complex[] selfTolerance = new Complex[8];
        selfTolerance[0] = new Complex(LargestFinite, 1e-6d);
        NumericResult<FourierRealReconstructionResult> selfToleranceFailure = new FourierRealReconstructor().Reconstruct(
            selfTolerance,
            FourierNormalization.Backward,
            TolerantContext(LargestFinite, 2d));
        Assert.False(selfToleranceFailure.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, selfToleranceFailure.ErrorCode);
        Assert.Contains("The conjugate-symmetry tolerance for bin 0 overflowed", selfToleranceFailure.ErrorMessage);

        // The nonrepresentable-residual sentence already named its bins inline and is unchanged; the pair
        // operands are reported, never a residual magnitude.
        Complex[] pairResidual = new Complex[8];
        pairResidual[1] = new Complex(LargestFinite, 0d);
        pairResidual[7] = new Complex(-LargestFinite, 0d);
        NumericResult<FourierRealReconstructionResult> pairResidualFailure = new FourierRealReconstructor().Reconstruct(
            pairResidual,
            FourierNormalization.Backward,
            TolerantContext(0d, double.Epsilon));
        Assert.False(pairResidualFailure.IsSuccess);
        Assert.Equal(FourierErrorCodes.ConjugateSymmetryViolation, pairResidualFailure.ErrorCode);
        Assert.Contains("Conjugate symmetry could not be evaluated at bins 1 and 7:", pairResidualFailure.ErrorMessage);
    }

    [Fact]
    public void ReconstructSupportsEveryNormalizationMode()
    {
        foreach (int length in new int[] { 1, 2, 3, 7, 8, 9, 16 })
        {
            Complex[] spectrum = new FourierTransform().ForwardReal(
                SignalOfLength(length),
                FourierNormalization.None,
                CreateContext()).Value.Coefficient.ToArray();
            foreach (FourierNormalization normalization in EnumValues())
            {
                NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
                    spectrum,
                    normalization,
                    CreateContext());
                Assert.True(result.IsSuccess);
                Assert.Equal(
                    FourierReference.IdealScaleFactor(normalization, FourierDirection.Inverse, length),
                    result.Value.ScaleFactor);
                Assert.Equal(length, result.Value.Value.Length);
                Assert.Equal(FourierDirection.Inverse, result.Value.Direction);
            }
        }
    }
}
