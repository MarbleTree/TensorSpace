using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// F33: the result and provenance constructors are internal, so the public API surface cannot be used
// to build an inconsistent transform result. These facts exercise the internal constructors directly
// (the test assembly is compiled with access to the production project's internal members) and prove
// that every documented invariant rejects an inconsistent record.
public sealed class FourierResultInvariantTests
{
    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(8_000_000, 512, null));
    }

    private static FourierTransformResult Forward(int length, FourierNormalization normalization)
    {
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(
            FourierReference.Deterministic(length, length + 23),
            normalization,
            CreateContext()
        );
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    // This SDK exposes no Exception.ParameterName accessor, so the parameter name that
    // ArgumentOutOfRangeException embeds in its message ("... (Parameter 'name')") is the assertion target.
    private static void AssertRejectedArgument(ArgumentOutOfRangeException error, string argument)
    {
        Assert.Contains("(Parameter '" + argument + "')", error.Message);
    }

    [Fact]
    public void ConsistentRecordsAreConstructedFromTheInternalConstructor()
    {
        FourierTransformResult production = Forward(8, FourierNormalization.Orthonormal);
        FourierBackendProvenance provenance = new FourierBackendProvenance(production.BackendPath, production.InternalTransformLength);
        FourierTransformResult rebuilt = new FourierTransformResult(
            production.Length,
            production.Direction,
            production.Normalization,
            production.ScaleFactor,
            production.Coefficient,
            production.BackendPath,
            production.InternalTransformLength,
            provenance,
            production.Algorithm
        );

        Assert.Equal(production.Length, rebuilt.Length);
        Assert.Equal(production.Direction, rebuilt.Direction);
        Assert.Equal(production.Normalization, rebuilt.Normalization);
        Assert.Equal(production.ScaleFactor, rebuilt.ScaleFactor);
        Assert.Equal(production.Coefficient, rebuilt.Coefficient);
        Assert.Equal(production.BackendPath, rebuilt.BackendPath);
        Assert.Equal(production.InternalTransformLength, rebuilt.InternalTransformLength);
        Assert.Equal(production.Backend.BackendPath, rebuilt.Backend.BackendPath);
        Assert.Equal(production.Backend.InternalTransformLength, rebuilt.Backend.InternalTransformLength);
        Assert.Equal(production.Algorithm.Id, rebuilt.Algorithm.Id);
        Assert.Equal(production.Coefficient.Length, rebuilt.Coefficient.Length);
        for (int index = 0; index < production.Coefficient.Length; index++)
        {
            Assert.Equal(production.Coefficient[index].Real, rebuilt.Coefficient[index].Real);
            Assert.Equal(production.Coefficient[index].Imaginary, rebuilt.Coefficient[index].Imaginary);
        }

        FourierTransformResult bluestein = Forward(1023, FourierNormalization.Backward);
        FourierBackendProvenance bluesteinProvenance = new FourierBackendProvenance(bluestein.BackendPath, bluestein.InternalTransformLength);
        FourierTransformResult rebuiltBluestein = new FourierTransformResult(
            bluestein.Length,
            bluestein.Direction,
            bluestein.Normalization,
            bluestein.ScaleFactor,
            bluestein.Coefficient,
            bluestein.BackendPath,
            bluestein.InternalTransformLength,
            bluesteinProvenance,
            bluestein.Algorithm
        );
        Assert.Equal(bluestein.InternalTransformLength, rebuiltBluestein.InternalTransformLength);
    }

    [Fact]
    public void UnsupportedTransformLengthsAreRejected()
    {
        FourierTransformResult production = Forward(8, FourierNormalization.None);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(0, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 0, new FourierBackendProvenance(FourierBackendPath.Radix2, 0), production.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(-1, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 1, new FourierBackendProvenance(FourierBackendPath.Radix2, 1), production.Algorithm));
    }

    [Fact]
    public void UndefinedEnumDiscriminantsAreRejected()
    {
        FourierTransformResult production = Forward(8, FourierNormalization.None);
        FourierBackendProvenance provenance = new FourierBackendProvenance(FourierBackendPath.Radix2, 8);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, (FourierDirection)99, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 8, provenance, production.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, (FourierNormalization)99, 1d, production.Coefficient, FourierBackendPath.Radix2, 8, provenance, production.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, (FourierBackendPath)99, 8, provenance, production.Algorithm));
    }

    [Fact]
    public void CoefficientCountMustMatchTheDeclaredLength()
    {
        FourierTransformResult production = Forward(8, FourierNormalization.None);
        FourierBackendProvenance provenance = new FourierBackendProvenance(FourierBackendPath.Radix2, 8);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(4, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 4, provenance, production.Algorithm));
        FourierTransformResult eightWide = Forward(8, FourierNormalization.None);
        FourierTransformResult fourWide = Forward(4, FourierNormalization.None);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, fourWide.Coefficient, FourierBackendPath.Radix2, 8, provenance, eightWide.Algorithm));
    }

    [Fact]
    public void BackendPathAndInternalLengthMustBeConsistent()
    {
        FourierTransformResult eight = Forward(8, FourierNormalization.None);
        FourierTransformResult six = Forward(6, FourierNormalization.None);
        FourierBackendProvenance radix2 = new FourierBackendProvenance(FourierBackendPath.Radix2, 8);
        FourierBackendProvenance bluestein = new FourierBackendProvenance(FourierBackendPath.Bluestein, 16);

        // radix-2 transforms in place, so a padded internal length is inconsistent.
        ArgumentOutOfRangeException paddedRadix2 = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, eight.Coefficient, FourierBackendPath.Radix2, 16, radix2, eight.Algorithm));
        AssertRejectedArgument(paddedRadix2, "internalTransformLength");

        // the Bluestein path pads to a power of two.
        ArgumentOutOfRangeException unpaddedBluestein = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(6, FourierDirection.Forward, FourierNormalization.None, 1d, six.Coefficient, FourierBackendPath.Bluestein, 13, bluestein, six.Algorithm));
        AssertRejectedArgument(unpaddedBluestein, "internalTransformLength");

        // eight is a power of two, so the Bluestein path is not the planned path for that length.
        ArgumentOutOfRangeException wrongPath = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, eight.Coefficient, FourierBackendPath.Bluestein, 7, bluestein, eight.Algorithm));
        AssertRejectedArgument(wrongPath, "backendPath");
    }

    // F39: literal counterexamples against the planning helper. Each rejection names the argument that
    // carries the inconsistency, so the fact exercises the intended invariant.
    [Fact]
    public void PlanInconsistenciesAreRejectedWithTheOffendingArgumentNamed()
    {
        FourierTransformResult three = Forward(3, FourierNormalization.None);
        FourierTransformResult five = Forward(5, FourierNormalization.None);
        FourierTransformResult eight = Forward(8, FourierNormalization.None);

        // N = 3 plans Bluestein at internal length 8, so radix-2 at internal length 3 is not the planned path.
        ArgumentOutOfRangeException wrongPath = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(3, FourierDirection.Forward, FourierNormalization.None, 1d, three.Coefficient, FourierBackendPath.Radix2, 3, new FourierBackendProvenance(FourierBackendPath.Radix2, 3), three.Algorithm));
        AssertRejectedArgument(wrongPath, "backendPath");

        // N = 5 plans Bluestein at internal length 16, so internal length 8 is inconsistent.
        ArgumentOutOfRangeException shortInternal = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(5, FourierDirection.Forward, FourierNormalization.None, 1d, five.Coefficient, FourierBackendPath.Bluestein, 8, new FourierBackendProvenance(FourierBackendPath.Bluestein, 8), five.Algorithm));
        AssertRejectedArgument(shortInternal, "internalTransformLength");

        // N = 8 plans radix-2 at internal length 8, so the Bluestein path at internal length 16 is inconsistent.
        ArgumentOutOfRangeException paddedBluestein = Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, eight.Coefficient, FourierBackendPath.Bluestein, 16, new FourierBackendProvenance(FourierBackendPath.Bluestein, 16), eight.Algorithm));
        AssertRejectedArgument(paddedBluestein, "backendPath");
    }

    [Fact]
    public void ScaleFactorMustMatchTheNormalizationDirectionAndLength()
    {
        FourierTransformResult orthonormal = Forward(8, FourierNormalization.Orthonormal);
        FourierBackendProvenance provenance = new FourierBackendProvenance(FourierBackendPath.Radix2, 8);
        double orthonormalFactor = orthonormal.ScaleFactor;

        // Backward normalization scales the forward pass by 1 and the inverse pass by 1/N.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.Backward, 0.125d, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Inverse, FourierNormalization.Backward, 1d, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));

        // Forward normalization scales the forward pass by 1/N.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.Forward, 1d, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));

        // None scales both passes by one, so the orthonormal factor is inconsistent.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, orthonormalFactor, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 0d, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, double.PositiveInfinity, orthonormal.Coefficient, FourierBackendPath.Radix2, 8, provenance, orthonormal.Algorithm));
    }

    [Fact]
    public void BackendProvenanceMustAgreeWithTheResultMetadata()
    {
        FourierTransformResult production = Forward(8, FourierNormalization.None);
        FourierBackendProvenance mismatched = new FourierBackendProvenance(FourierBackendPath.Bluestein, 16);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 8, mismatched, production.Algorithm));
        Assert.Throws<ArgumentNullException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, production.Coefficient, FourierBackendPath.Radix2, 8, null!, production.Algorithm));
    }

    [Fact]
    public void AlgorithmDescriptorMustBelongToTheTransformDirection()
    {
        FourierTransformResult forward = Forward(8, FourierNormalization.None);
        FourierBackendProvenance provenance = new FourierBackendProvenance(FourierBackendPath.Radix2, 8);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FourierTransformResult(8, FourierDirection.Inverse, FourierNormalization.None, 1d, forward.Coefficient, FourierBackendPath.Radix2, 8, provenance, forward.Algorithm));
        Assert.Throws<ArgumentNullException>(
            () => new FourierTransformResult(8, FourierDirection.Forward, FourierNormalization.None, 1d, forward.Coefficient, FourierBackendPath.Radix2, 8, provenance, null!));
    }

    [Fact]
    public void BackendProvenanceRejectsInconsistentRecords()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FourierBackendProvenance((FourierBackendPath)99, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FourierBackendProvenance(FourierBackendPath.Radix2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FourierBackendProvenance(FourierBackendPath.Bluestein, -1));

        FourierBackendProvenance provenance = new FourierBackendProvenance(FourierBackendPath.Bluestein, 2048);
        Assert.Equal(FourierBackendPath.Bluestein, provenance.BackendPath);
        Assert.Equal(2048, provenance.InternalTransformLength);
        Assert.Equal("private-instance", FourierBackendProvenance.ProviderSource);
    }
}
