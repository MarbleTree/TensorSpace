using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Numerics;

namespace TensorSpace.SignalProcessing.Analysis.Trends;

internal static class TrendR2Calculator
{
    internal static bool TryEvaluate(
        int observationCount,
        ReadOnlySpan<ulong> sourceSumMagnitude,
        int sourceSumSign,
        ReadOnlySpan<ulong> sourceSquares,
        ReadOnlySpan<ulong> residualSquares,
        Span<ulong> centralProduct,
        Span<ulong> centralMoment,
        Span<ulong> scaledResidualSquares,
        Span<ulong> numeratorMagnitude,
        Span<ulong> conversionWorkspace,
        out AnalysisMetric coefficientOfDetermination,
        out int exactNumeratorSign,
        out bool nonzeroUnderflow)
    {
        coefficientOfDetermination = default;
        exactNumeratorSign = 0;
        nonzeroUnderflow = false;
        if (observationCount < 2
            || sourceSumMagnitude.Length != FixedBinary64Math.SumLimbCount
            || sourceSumSign is < -1 or > 1
            || (sourceSumSign == 0) != FixedBinary64Math.IsZero(sourceSumMagnitude)
            || sourceSquares.Length != FixedBinary64Math.MomentLimbCount
            || residualSquares.Length != FixedBinary64Math.MomentLimbCount
            || centralProduct.Length != FixedBinary64Math.MomentLimbCount
            || centralMoment.Length != FixedBinary64Math.MomentLimbCount
            || scaledResidualSquares.Length != FixedBinary64Math.MomentLimbCount
            || numeratorMagnitude.Length != FixedBinary64Math.MomentLimbCount
            || conversionWorkspace.Length < FixedBinary64Math.RationalConversionWorkspaceLimbCount
            || sourceSumMagnitude.Overlaps(centralProduct)
            || sourceSumMagnitude.Overlaps(centralMoment)
            || sourceSumMagnitude.Overlaps(scaledResidualSquares)
            || sourceSumMagnitude.Overlaps(numeratorMagnitude)
            || sourceSquares.Overlaps(centralProduct)
            || sourceSquares.Overlaps(centralMoment)
            || sourceSquares.Overlaps(scaledResidualSquares)
            || sourceSquares.Overlaps(numeratorMagnitude)
            || residualSquares.Overlaps(centralProduct)
            || residualSquares.Overlaps(centralMoment)
            || residualSquares.Overlaps(scaledResidualSquares)
            || residualSquares.Overlaps(numeratorMagnitude)
            || centralProduct.Overlaps(centralMoment)
            || centralProduct.Overlaps(scaledResidualSquares)
            || centralProduct.Overlaps(numeratorMagnitude)
            || centralMoment.Overlaps(scaledResidualSquares)
            || centralMoment.Overlaps(numeratorMagnitude)
            || scaledResidualSquares.Overlaps(numeratorMagnitude)
            || sourceSumMagnitude.Overlaps(conversionWorkspace)
            || sourceSquares.Overlaps(conversionWorkspace)
            || residualSquares.Overlaps(conversionWorkspace)
            || centralProduct.Overlaps(conversionWorkspace)
            || centralMoment.Overlaps(conversionWorkspace)
            || scaledResidualSquares.Overlaps(conversionWorkspace)
            || numeratorMagnitude.Overlaps(conversionWorkspace))
        {
            return false;
        }

        if (!FixedBinary64Math.TryMultiplyByUInt64(sourceSquares, (ulong)observationCount, centralProduct)
            || !FixedBinary64Math.TryMultiply(sourceSumMagnitude, sourceSumMagnitude, centralMoment)
            || !FixedBinary64Math.TrySubtract(centralProduct, centralMoment, centralMoment))
        {
            return false;
        }

        if (FixedBinary64Math.IsZero(centralMoment))
        {
            coefficientOfDetermination = AnalysisMetric.Undefined(AnalysisMetricReasonCodes.ConstantObservations);
            return true;
        }

        if (!FixedBinary64Math.TryMultiplyByUInt64(residualSquares, (ulong)observationCount, scaledResidualSquares))
        {
            return false;
        }

        int comparison = FixedBinary64Math.CompareMagnitude(centralMoment, scaledResidualSquares);
        if (comparison >= 0)
        {
            if (!FixedBinary64Math.TrySubtract(centralMoment, scaledResidualSquares, numeratorMagnitude))
            {
                return false;
            }

            exactNumeratorSign = comparison == 0 ? 0 : 1;
        }
        else
        {
            if (!FixedBinary64Math.TrySubtract(scaledResidualSquares, centralMoment, numeratorMagnitude))
            {
                return false;
            }

            exactNumeratorSign = -1;
        }

        if (exactNumeratorSign == 0)
        {
            coefficientOfDetermination = AnalysisMetric.Available(0);
            return FixedBinary64Math.IsZero(numeratorMagnitude);
        }

        if (exactNumeratorSign > 0
            && FixedBinary64Math.CompareMagnitude(numeratorMagnitude, centralMoment) > 0)
        {
            return false;
        }

        if (!FixedBinary64Math.TryRoundSignedRationalToDouble(
                numeratorMagnitude,
                exactNumeratorSign,
                centralMoment,
                conversionWorkspace,
                out double value,
                out nonzeroUnderflow))
        {
            return false;
        }

        coefficientOfDetermination = AnalysisMetric.Available(value);
        return true;
    }
}
