using System.Numerics;

namespace TensorSpace.SignalProcessing.FourierTransforms;

internal sealed class FourierNormalizationScale
{
    internal static double ScaleFactor(FourierNormalization normalization, FourierDirection direction, int length)
    {
        double reciprocalLength = 1d / (double)length;

        return normalization switch
        {
            FourierNormalization.None => 1d,
            FourierNormalization.Backward => direction == FourierDirection.Inverse ? reciprocalLength : 1d,
            FourierNormalization.Forward => direction == FourierDirection.Forward ? reciprocalLength : 1d,
            FourierNormalization.Orthonormal => 1d / Math.Sqrt((double)length),
            _ => throw new ArgumentOutOfRangeException(nameof(normalization), normalization, "Unsupported normalization."),
        };
    }
}
