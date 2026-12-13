using System.Collections.Immutable;
using System.Numerics;

namespace TensorSpace.SignalProcessing.FourierTransforms;

// Immutable coefficient permutation produced by FourierShift.Shift and FourierShift.InverseShift. The
// constructor is internal (T6.1 precedent) and validates metadata consistency in constant time only. F42:
// ShiftAmount is the source-index offset the operation actually applied, so it is ceil(length/2) for Shift
// and floor(length/2) for InverseShift, and the direction is published alongside it.
public sealed class FourierShiftResult
{
    internal FourierShiftResult(
        int length,
        FourierShiftDirection direction,
        int shiftAmount,
        ImmutableArray<Complex> coefficient)
    {
        if (length < 1 || length > FourierTransform.MaxSupportedTransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Shift length must be a supported transform length.");
        }

        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Shift direction must be a defined FourierShiftDirection value.");
        }

        int appliedOffset = direction == FourierShiftDirection.Shift ? (length / 2) + (length % 2) : length / 2;
        if (shiftAmount != appliedOffset)
        {
            throw new ArgumentOutOfRangeException(
                nameof(shiftAmount),
                shiftAmount,
                "Shift amount must be the applied source-index offset: ceil(length/2) for Shift and floor(length/2) for InverseShift.");
        }

        if (coefficient.Length != length)
        {
            throw new ArgumentOutOfRangeException(nameof(coefficient), coefficient.Length, "Coefficient count must equal the shift length.");
        }

        Length = length;
        Direction = direction;
        ShiftAmount = shiftAmount;
        Coefficient = coefficient;
    }

    public int Length { get; }

    public FourierShiftDirection Direction { get; }

    public ImmutableArray<Complex> Coefficient { get; }

    public int ShiftAmount { get; }
}
