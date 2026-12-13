namespace TensorSpace.SignalProcessing.FourierTransforms;

// F42: the direction of a coefficient permutation is published with the result, so the reported
// ShiftAmount can be read as the offset the operation actually applied.
public enum FourierShiftDirection
{
    Shift = 0,
    InverseShift = 1,
}
