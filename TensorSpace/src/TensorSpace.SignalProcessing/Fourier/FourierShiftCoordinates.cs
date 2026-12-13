namespace TensorSpace.SignalProcessing.FourierTransforms;

// F47: one implementation of the unchecked shift-coordinate mappings, shared by FourierFrequencyUtility's
// public scalar helpers and FourierShift's permutation loop. Callers validate the index and length first;
// the arithmetic itself is branch-based so no intermediate index can overflow at the supported limit.
internal sealed class FourierShiftCoordinates
{
    // (j + ceil(N/2)) mod N, the source bin FourierShift.Shift reads for output position j.
    internal static int OriginalIndexAtShiftedPosition(int shiftedPosition, int length)
    {
        int lowerHalf = length / 2;

        return shiftedPosition >= lowerHalf
            ? shiftedPosition - lowerHalf
            : shiftedPosition + (length - lowerHalf);
    }

    // (k + floor(N/2)) mod N, the exact inverse of the mapping above and the source bin FourierShift.
    // InverseShift reads for output position k.
    internal static int ShiftedPositionOfOriginalIndex(int originalIndex, int length)
    {
        int shiftAmount = (length / 2) + (length % 2);

        return originalIndex >= shiftAmount
            ? originalIndex - shiftAmount
            : originalIndex + (length - shiftAmount);
    }
}
