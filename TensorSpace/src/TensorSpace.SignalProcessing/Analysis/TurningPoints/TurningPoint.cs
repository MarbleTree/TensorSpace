namespace TensorSpace.SignalProcessing.Analysis.TurningPoints;

public readonly record struct TurningPoint
{
    internal TurningPoint(
        TurningPointKind kind,
        int representativeIndex,
        double value,
        int plateauStartIndex,
        int plateauEndIndex,
        int confirmationIndex,
        int availabilityIndex)
    {
        Kind = kind;
        RepresentativeIndex = representativeIndex;
        Value = value;
        PlateauStartIndex = plateauStartIndex;
        PlateauEndIndex = plateauEndIndex;
        ConfirmationIndex = confirmationIndex;
        AvailabilityIndex = availabilityIndex;
    }

    public TurningPointKind Kind { get; }

    public int RepresentativeIndex { get; }

    public double Value { get; }

    public int PlateauStartIndex { get; }

    public int PlateauEndIndex { get; }

    public int ConfirmationIndex { get; }

    public int AvailabilityIndex { get; }
}
