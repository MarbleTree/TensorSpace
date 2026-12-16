using System.Numerics;

namespace TensorSpace.SignalProcessing.FourierTransforms;

// F28 replacement conjugate-symmetry acceptance contract (T6.3.0-NUMERICAL-REFINEMENT.md sections 2-4,
// T6-FOURIER-CONTRACTS.md section 4). Production reconstruction and the T6.3 fixture tests share this
// decision so the arithmetic cannot drift between them. The superseded exponent-only rule is not used.
internal sealed class FourierConjugateSymmetry
{
    // Ordinary conjugate pair a = input[k], b = input[(N - k) mod N].
    internal static FourierSymmetryOutcome AcceptPair(Complex a, Complex b, double absoluteTolerance, double relativeTolerance)
    {
        // dr and di are ordinary rounded binary64 operations (one IEEE subtraction, one IEEE addition).
        double realResidual = a.Real - b.Real;
        double imaginaryResidual = a.Imaginary + b.Imaginary;

        // Failure precedence is fixed: a non-finite residual component is reported before rho is formed,
        // and rho is reported before the tolerance expression is ever formed.
        if (!double.IsFinite(realResidual) || !double.IsFinite(imaginaryResidual))
        {
            return new FourierSymmetryOutcome(false, true, false, 0d, 0d, 0d);
        }

        double residualNorm = ComplexNorm(realResidual, imaginaryResidual);
        if (!double.IsFinite(residualNorm))
        {
            return new FourierSymmetryOutcome(false, true, false, residualNorm, 0d, 0d);
        }

        double scale = ComponentScale(a, b);
        double tolerance = absoluteTolerance + (relativeTolerance * scale);
        if (!double.IsFinite(tolerance))
        {
            return new FourierSymmetryOutcome(false, false, true, residualNorm, scale, tolerance);
        }

        return new FourierSymmetryOutcome(residualNorm <= tolerance, false, false, residualNorm, scale, tolerance);
    }

    // Self-paired bin (DC, and Nyquist for even lengths at least two): the residual is the imaginary part.
    internal static FourierSymmetryOutcome AcceptSelfPaired(double real, double imaginary, double absoluteTolerance, double relativeTolerance)
    {
        double residualNorm = double.Abs(imaginary);
        double scale = double.Max(double.Abs(real), double.Abs(imaginary));
        double tolerance = absoluteTolerance + (relativeTolerance * scale);
        if (!double.IsFinite(tolerance))
        {
            return new FourierSymmetryOutcome(false, false, true, residualNorm, scale, tolerance);
        }

        return new FourierSymmetryOutcome(residualNorm <= tolerance, false, false, residualNorm, scale, tolerance);
    }

    // The accepted overflow-safe scaled 2-norm (T6-NUMERICAL-SPEC.md section 8): no intermediate squaring of
    // a large magnitude exists, so no intermediate can overflow; only the final multiplication can.
    internal static double ComplexNorm(double real, double imaginary)
    {
        double realMagnitude = double.Abs(real);
        double imaginaryMagnitude = double.Abs(imaginary);
        double larger = double.Max(realMagnitude, imaginaryMagnitude);
        if (larger == 0d)
        {
            return 0d;
        }

        double ratio = double.Min(realMagnitude, imaginaryMagnitude) / larger;
        return larger * double.Sqrt(1d + (ratio * ratio));
    }

    // Comparison scale: the maximum of the four component magnitudes, never a norm.
    private static double ComponentScale(Complex a, Complex b)
    {
        return double.Max(
            double.Max(double.Abs(a.Real), double.Abs(a.Imaginary)),
            double.Max(double.Abs(b.Real), double.Abs(b.Imaginary)));
    }
}

// The outcome of one comparison. Sigma and Tau are zero when the corresponding failure precedence rule
// stopped the comparison before that quantity was formed; they are never reported as a tolerance used.
internal struct FourierSymmetryOutcome
{
    private bool _accepted;
    private bool _nonrepresentableResidual;
    private bool _nonrepresentableTolerance;
    private double _residualNorm;
    private double _scale;
    private double _tolerance;

    internal bool Accepted { get => _accepted; }

    internal bool NonrepresentableResidual { get => _nonrepresentableResidual; }

    internal bool NonrepresentableTolerance { get => _nonrepresentableTolerance; }

    internal double ResidualNorm { get => _residualNorm; }

    internal double Scale { get => _scale; }

    internal double Tolerance { get => _tolerance; }

    internal FourierSymmetryOutcome(
        bool accepted,
        bool nonrepresentableResidual,
        bool nonrepresentableTolerance,
        double residualNorm,
        double scale,
        double tolerance)
    {
        _accepted = accepted;
        _nonrepresentableResidual = nonrepresentableResidual;
        _nonrepresentableTolerance = nonrepresentableTolerance;
        _residualNorm = residualNorm;
        _scale = scale;
        _tolerance = tolerance;
    }
}
