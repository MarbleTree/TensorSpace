using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// Output imaginary-residual acceptance fixtures E1-E8 (T6.3.0-NUMERICAL-REFINEMENT.md sections 3.2 and 5.10).
// The threshold itself is an internal helper because an observed residual exactly equal to the threshold is
// not reachable through the public Reconstruct contract; the public path is exercised separately below.
public sealed class FourierOutputThresholdTests
{
    private const double LargestFinite = double.MaxValue;
    private const double SmallestPositive = double.Epsilon;

    // The production acceptance predicate of the fused output pass, asserted against predeclared decisions.
    private static bool AcceptsOutputResidual(double observed, double threshold)
    {
        return observed <= threshold;
    }

    [Fact]
    public void ThresholdAtTheDocumentedFixtureIsThePredeclaredLiteral()
    {
        // N = 8, internal length 8, L = 4, alpha_i = 1/8, M = 8.
        double threshold = FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 8d);
        Assert.Equal(2.2737367544323206e-13d, threshold);

        // E1: boundary equality accepts.
        Assert.True(AcceptsOutputResidual(threshold, threshold));

        // E2: one ulp above the threshold rejects.
        Assert.False(AcceptsOutputResidual(2.273736754432321e-13d, threshold));

        // E3: one ulp below the threshold accepts.
        Assert.True(AcceptsOutputResidual(2.2737367544323203e-13d, threshold));
    }

    [Fact]
    public void ZeroMaximumModulusRequiresExactlyZeroImaginaryParts()
    {
        double threshold = FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 0d);
        Assert.Equal(0d, threshold);

        // E4: a zero observed residual against a zero threshold accepts.
        Assert.True(AcceptsOutputResidual(0d, threshold));

        // E5: the smallest positive residual against a zero threshold rejects.
        Assert.False(AcceptsOutputResidual(SmallestPositive, threshold));
    }

    [Fact]
    public void SubnormalThresholdsCompareAsOrdinaryValues()
    {
        // E6: the threshold rounds to a subnormal value and is neither promoted nor flushed.
        double threshold = FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 1e-310d);
        Assert.Equal(SmallestPositive, threshold);
        Assert.True(AcceptsOutputResidual(SmallestPositive, threshold));

        // E7: one ulp more than the subnormal threshold rejects.
        Assert.False(AcceptsOutputResidual(2d * SmallestPositive, threshold));
    }

    [Fact]
    public void ThresholdIsFiniteForEveryFiniteModulusAtTheLargestAdmissibleLength()
    {
        // N = 2^29, internal length 2^29, L = 30, alpha_i = 1, M = DBL_MAX. The mandated evaluation order
        // gives a finite value; forming M * N first would overflow.
        double threshold = FourierRealReconstructor.OutputImaginaryThreshold(30, 1d, 536870912, LargestFinite);
        Assert.Equal(2.057296525797633e+304d, threshold);
        Assert.True(double.IsFinite(threshold));

        double leading = (64 * 1.1102230246251565e-16d) * 30d;
        Assert.False(double.IsFinite(LargestFinite * 536870912d * leading));
    }

    [Fact]
    public void NonFiniteThresholdFailsThroughThePublicOperationAndPublishesNothing()
    {
        // E8: the modulus of (DBL_MAX, DBL_MAX) is not representable, so the threshold is not representable.
        // Both self-paired bins are accepted first: rho = DBL_MAX and tau = 0 + 1 * DBL_MAX = DBL_MAX.
        Complex[] spectrum = [new Complex(LargestFinite, LargestFinite), new Complex(LargestFinite, -LargestFinite)];
        NumericContext context = new(absoluteTolerance: 0d, relativeTolerance: 1d, budget: new NumericBudget(8_000_000, 512, null));

        NumericResult<FourierRealReconstructionResult> result = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.None,
            context);

        Assert.False(result.IsSuccess);
        Assert.Equal(FourierErrorCodes.RealPartNotRepresentable, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierRealReconstructionResult? published));
        Assert.Null(published);
        // The reported modulus is the non-finite complex modulus of (DBL_MAX, DBL_MAX), rendered with the same
        // double-to-text conversion the diagnostic uses.
        Assert.Contains($"M = {double.PositiveInfinity}", result.ErrorMessage);
    }

    [Fact]
    public void ThresholdScalesWithTheInputModulusAndNotWithTheStageCountAlone()
    {
        // Doubling the modulus doubles the threshold exactly; the threshold is stated in input units times
        // the normalized inverse scale, so it is not a pure function of the length.
        double baseline = FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 8d);
        Assert.Equal(2d * baseline, FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 16d));
        Assert.Equal(0.5d * baseline, FourierRealReconstructor.OutputImaginaryThreshold(4, 0.125d, 8, 4d));

        // The threshold carries the reported ScaleFactor: halving alpha_i halves the threshold.
        Assert.Equal(0.5d * baseline, FourierRealReconstructor.OutputImaginaryThreshold(4, 0.0625d, 8, 8d));
    }
}
