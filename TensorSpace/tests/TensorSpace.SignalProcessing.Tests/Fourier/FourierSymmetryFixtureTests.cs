using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// T6.3.0 / T6.3.0-R1 predeclared conjugate-symmetry fixtures (T6.3.0-NUMERICAL-REFINEMENT.md section 5,
// raw literals in scripts/t6-3-0-conjugate-symmetry-reference-output.txt). The fixtures are asserted against
// the shared internal decision because several of them need a zero relative tolerance, which the public
// NumericContext contract rejects (relativeTolerance must be greater than zero); the public Reconstruct
// boundary fixtures below exercise the same decision through the public API where it is reachable.
public sealed class FourierSymmetryFixtureTests
{
    private const double LargestFinite = double.MaxValue;
    private const double SmallestPositive = double.Epsilon;

    // Exact 2^-52: one correctly rounded division of exact integers, so the value is exact.
    private const double UnitMantissaStep = 1d / 4503599627370496d;

    private static void AssertPair(
        Complex a,
        Complex b,
        double absoluteTolerance,
        double relativeTolerance,
        double expectedResidual,
        double expectedScale,
        double expectedTolerance,
        bool expectedAccepted)
    {
        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptPair(a, b, absoluteTolerance, relativeTolerance);
        Assert.False(outcome.NonrepresentableResidual);
        Assert.False(outcome.NonrepresentableTolerance);
        Assert.Equal(expectedResidual, outcome.ResidualNorm);
        Assert.Equal(expectedScale, outcome.Scale);
        Assert.Equal(expectedTolerance, outcome.Tolerance);
        Assert.Equal(expectedAccepted, outcome.Accepted);
    }

    private static void AssertSelfPaired(
        double real,
        double imaginary,
        double absoluteTolerance,
        double relativeTolerance,
        double expectedResidual,
        double expectedScale,
        double expectedTolerance,
        bool expectedAccepted)
    {
        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptSelfPaired(real, imaginary, absoluteTolerance, relativeTolerance);
        Assert.False(outcome.NonrepresentableResidual);
        Assert.False(outcome.NonrepresentableTolerance);
        Assert.Equal(expectedResidual, outcome.ResidualNorm);
        Assert.Equal(expectedScale, outcome.Scale);
        Assert.Equal(expectedTolerance, outcome.Tolerance);
        Assert.Equal(expectedAccepted, outcome.Accepted);
    }

    private static void AssertNonrepresentableResidual(Complex a, Complex b, double absoluteTolerance, double relativeTolerance)
    {
        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptPair(a, b, absoluteTolerance, relativeTolerance);
        Assert.True(outcome.NonrepresentableResidual);
        Assert.False(outcome.NonrepresentableTolerance);
        Assert.False(outcome.Accepted);
    }

    // A binary64 value read off an independently derived bit pattern, so the fixture operand cannot drift
    // through a decimal transcription.
    private static double FromBits(long bits)
    {
        return BitConverter.Int64BitsToDouble(bits);
    }

    [Fact]
    public void BoundaryFamilySeparatesValuesThatShareABinaryExponent()
    {
        Complex a = new Complex(1.5d, 0d);
        Complex b = new Complex(-1.5d, 0d);

        // B1: boundary equality accepts.
        AssertPair(a, b, 3d, 0d, 3d, 1.5d, 3d, true);

        // B2: the binary predecessor of 3.0 as the tolerance rejects a residual of 3.0.
        AssertPair(a, b, 2.9999999999999996d, 0d, 3d, 1.5d, 2.9999999999999996d, false);

        // B3: the same tolerance reached through the relative term rejects.
        AssertPair(a, b, 0d, 1.9999999999999998d, 3d, 1.5d, 2.9999999999999996d, false);

        // B4: a residual one ulp above 3.0 against a tolerance of 3.0 rejects.
        AssertPair(a, new Complex(-1.5000000000000004d, 0d), 3d, 0d, 3.0000000000000004d, 1.5000000000000004d, 3d, false);

        // B5: the binary successor of 3.0 as the tolerance accepts.
        AssertPair(a, b, 3.0000000000000004d, 0d, 3d, 1.5d, 3.0000000000000004d, true);

        // B6: a smaller pair with the same shape.
        AssertPair(new Complex(0.5d, 0d), new Complex(-0.5d, 0d), 1d, 0d, 1d, 0.5d, 1d, true);
    }

    [Fact]
    public void ZeroAndSignedZeroResidualsAreAcceptedAgainstZeroTolerances()
    {
        AssertPair(new Complex(3d, -4d), new Complex(3d, 4d), 0d, 0d, 0d, 4d, 0d, true);
        AssertPair(new Complex(-0d, 0d), new Complex(0d, -0d), 0d, 0d, 0d, 0d, 0d, true);
        AssertPair(new Complex(1d, 0d), new Complex(-1d, 0d), 0d, 0d, 2d, 1d, 0d, false);
    }

    [Fact]
    public void SubnormalResidualsAndTolerancesCompareAsOrdinaryValues()
    {
        // S1: a subnormal residual at boundary equality against a doubled subnormal tolerance accepts.
        AssertPair(new Complex(SmallestPositive, 0d), new Complex(-SmallestPositive, 0d), 0d, 2d, 2d * SmallestPositive, SmallestPositive, 2d * SmallestPositive, true);

        // S2: the relative term underflows to zero, so the tolerance is effectively absolute-only and rejects.
        AssertPair(new Complex(SmallestPositive, 0d), new Complex(-SmallestPositive, 0d), 0d, SmallestPositive, 2d * SmallestPositive, SmallestPositive, 0d, false);

        // S3: a subnormal tolerance equals a subnormal residual.
        AssertPair(new Complex(SmallestPositive, 0d), new Complex(0d, 0d), SmallestPositive, 0d, SmallestPositive, SmallestPositive, SmallestPositive, true);

        // S4: the same tolerance is one ulp short of the residual.
        AssertPair(new Complex(2d * SmallestPositive, 0d), new Complex(0d, 0d), SmallestPositive, 0d, 2d * SmallestPositive, 2d * SmallestPositive, SmallestPositive, false);
    }

    [Fact]
    public void MaximalFiniteComponentsStayRepresentableUntilTheyAreAdded()
    {
        // X1: identical maximal components give an exact zero residual.
        AssertPair(new Complex(LargestFinite, 0d), new Complex(LargestFinite, 0d), 0d, 0d, 0d, LargestFinite, 0d, true);

        // X6: a tolerance expression that saturates at DBL_MAX is a representable tolerance and is used.
        AssertPair(new Complex(1d, 0d), new Complex(-1d, 0d), LargestFinite, 2d, 2d, 1d, LargestFinite, true);
    }

    [Fact]
    public void NonFiniteResidualComponentsFailAsNonrepresentableResiduals()
    {
        // X2: the real component of the residual overflows.
        AssertNonrepresentableResidual(new Complex(LargestFinite, 0d), new Complex(-LargestFinite, 0d), LargestFinite, 0d);

        // X3: the imaginary component of the residual overflows.
        Complex halfMax = new Complex(1.4381545078898526e+308d, 1.4381545078898526e+308d);
        AssertNonrepresentableResidual(halfMax, halfMax, LargestFinite, 0d);

        // X4: the real residual component overflows (DBL_MAX - (-DBL_MAX) = +Inf) while the imaginary
        // residual is exactly zero (DBL_MAX + (-DBL_MAX) = 0).
        AssertNonrepresentableResidual(new Complex(LargestFinite, LargestFinite), new Complex(-LargestFinite, -LargestFinite), 0d, 0d);
    }

    [Fact]
    public void OverflowedToleranceExpressionFailsWithTheOperandsReported()
    {
        // X5: rho is an exact zero residual but the tolerance expression overflows, so the pair fails.
        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptPair(
            new Complex(LargestFinite, 0d),
            new Complex(LargestFinite, 0d),
            LargestFinite,
            2d);
        Assert.False(outcome.NonrepresentableResidual);
        Assert.True(outcome.NonrepresentableTolerance);
        Assert.False(outcome.Accepted);
        Assert.Equal(0d, outcome.ResidualNorm);
        Assert.Equal(LargestFinite, outcome.Scale);
        Assert.False(double.IsFinite(outcome.Tolerance));
    }

    [Fact]
    public void SelfPairedBinsUseTheImaginaryComponentOnly()
    {
        AssertSelfPaired(8d, 0d, 0d, 0d, 0d, 8d, 0d, true);
        AssertSelfPaired(8d, 1e-6d, 0d, 0d, 1e-6d, 8d, 0d, false);

        // P3: one ulp above the tolerance rejects, which the exponent-only rule accepted.
        AssertSelfPaired(1.5d, 3.0000000000000004d, 3d, 0d, 3.0000000000000004d, 3.0000000000000004d, 3d, false);

        AssertSelfPaired(1.5d, 3d, 3d, 0d, 3d, 3d, 3d, true);
        AssertSelfPaired(1.5d, 3d, 0d, 2d, 3d, 3d, 6d, true);

        // P6: relTol >= 1 makes the self-paired check vacuous; the contract states this rather than hiding it.
        AssertSelfPaired(1.5d, 3d, 0d, 1d, 3d, 3d, 3d, true);
    }

    [Fact]
    public void RoundedResidualComponentsDecideOnTheComputedValue()
    {
        // CR1: fl(3 + 2^-52) = 3.0, so the computed residual is boundary equality and accepts, while the
        // exact rational relation rejects. The contract decides on the computed value.
        AssertPair(new Complex(3d, 0d), new Complex(-UnitMantissaStep, 0d), 3d, 0d, 3d, 3d, 3d, true);

        // CR2: the same pair rejects one ulp below the boundary, so the residual value is what is doubted.
        AssertPair(new Complex(3d, 0d), new Complex(-UnitMantissaStep, 0d), 2.9999999999999996d, 0d, 3d, 3d, 2.9999999999999996d, false);
    }

    [Fact]
    public void TwoFiniteComponentsWhoseNormOverflowsFailAsNonrepresentable()
    {
        // NO1: both residual components are finite and the scaled norm overflows.
        AssertNonrepresentableResidual(new Complex(1.3e308d, 1.3e308d), new Complex(0d, 0d), LargestFinite, 0d);

        // NO2: the neighbouring case stays representable and accepts.
        AssertPair(
            new Complex(1.2e308d, 1.2e308d),
            new Complex(0d, 0d),
            LargestFinite,
            0d,
            1.697056274847714e+308d,
            1.2e+308d,
            LargestFinite,
            true);
    }

    [Fact]
    public void TwoComponentSubnormalResidualsRoundTheirNormBackToOneComponent()
    {
        // SN1: dr = di = s = 2^-1074 against absTol = s and relTol = 0. The scaled norm is s * sqrt(2),
        // which rounds back to the single subnormal s, so the computed residual is s and the tolerance is
        // s: boundary equality, accepted.
        AssertPair(
            new Complex(SmallestPositive, SmallestPositive),
            new Complex(0d, 0d),
            SmallestPositive,
            0d,
            SmallestPositive,
            SmallestPositive,
            SmallestPositive,
            true);

        // Exact side, established independently: rho^2 = 2 s^2 and tau^2 = s^2 in units of 2^-2148, so the
        // exact mathematical norm sqrt(2) * s exceeds tau = s and the exact relation rejects. The divergence
        // is the rounding band of rho at the subnormal end, where the scaled form cannot represent sqrt(2) * s.
        BigInteger residualSquareUnits = BigInteger.One << 1;
        BigInteger toleranceSquareUnits = BigInteger.One;
        Assert.True(residualSquareUnits > toleranceSquareUnits);
    }

    [Fact]
    public void FiniteComponentsBelowTheRoundingThresholdStillOverflowInTheScaledNorm()
    {
        // NO3: the operands are read off independently derived bit patterns, so they are exact binary64 values:
        //   0x7fe00385c67dfe33 = sign 0, biased exponent field 2046 (unbiased 1023), mantissa 0x00385c67dfe33
        //   0x7febb471f800f2c7 = sign 0, biased exponent field 2046 (unbiased 1023), mantissa 0xbb471f800f2c7
        // Both are finite and below DBL_MAX, and both are below the overflow-rounding threshold 2^1024 - 2^970.
        Complex a = new Complex(FromBits(0x7fe00385c67dfe33L), FromBits(0x7febb471f800f2c7L));
        Complex zero = new Complex(0d, 0d);
        Assert.True(double.IsFinite(a.Real) && double.IsFinite(a.Imaginary));
        Assert.True(a.Real < LargestFinite && a.Imaginary < LargestFinite);

        // Exact side: all three values share the scale 2^971, so the exact comparisons reduce to the 53-bit
        // significands. Below the threshold 2^1024 - 2^970 = (2^54 - 1) * 2^970 is the significand bound
        // M <= 2^53 - 1, and the exact squared norm not exceeding DBL_MAX^2 is the significand inequality
        // M_dr^2 + M_di^2 <= M_max^2.
        BigInteger realSignificand = 0x100385c67dfe33L;
        BigInteger imaginarySignificand = 0x1bb471f800f2c7L;
        BigInteger maximumSignificand = 0x1fffffffffffffL;
        BigInteger thresholdBound = (BigInteger.One << 53) - BigInteger.One;
        Assert.True(realSignificand <= thresholdBound);
        Assert.True(imaginarySignificand <= thresholdBound);
        Assert.True(
            (realSignificand * realSignificand) + (imaginarySignificand * imaginarySignificand)
            <= maximumSignificand * maximumSignificand);

        // The accepted scaled norm nevertheless overflows, so the pair is rejected with the
        // nonrepresentable-residual classification.
        AssertNonrepresentableResidual(a, zero, LargestFinite, 0d);

        // NO4: the same pair against the same zero partner with absTol = DBL_MAX and relTol = 2, so the
        // tolerance expression overflows at the same time as the residual norm does. The residual is
        // established first, so the reported failure stays the nonrepresentable residual.
        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptPair(a, zero, LargestFinite, 2d);
        Assert.True(outcome.NonrepresentableResidual);
        Assert.False(outcome.NonrepresentableTolerance);
        Assert.False(outcome.Accepted);
        Assert.False(double.IsFinite(outcome.ResidualNorm));
    }

    [Fact]
    public void OrdinaryPythagoreanResidualsAreExactBitwise()
    {
        AssertPair(new Complex(3d, 4d), new Complex(0d, 0d), 5d, 0d, 5d, 4d, 5d, true);
        AssertPair(new Complex(4d, 3d), new Complex(0d, 0d), 4.999999999999999d, 0d, 5d, 4d, 4.999999999999999d, false);

        // The sign of the imaginary component never changes the decision.
        AssertPair(new Complex(3d, -4d), new Complex(0d, 0d), 5d, 0d, 5d, 4d, 5d, true);
    }

    [Fact]
    public void TheExponentOnlyRuleWouldAcceptFixturesTheContractRejects()
    {
        // The discriminating case: rho and tau share the binary exponent 1 but differ in value. The accepted
        // contract rejects; the superseded exponent-only rule (ILogB(rho) <= ILogB(tau)) would accept.
        double residual = 3d;
        double tolerance = 2.9999999999999996d;
        Assert.True(Math.ILogB(residual) == Math.ILogB(tolerance));
        Assert.True(tolerance < residual);

        FourierSymmetryOutcome outcome = FourierConjugateSymmetry.AcceptPair(
            new Complex(1.5d, 0d),
            new Complex(-1.5d, 0d),
            tolerance,
            0d);
        Assert.False(outcome.Accepted);
    }
}
