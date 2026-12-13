namespace TensorSpace.SignalProcessing.FourierTransforms;

// T6.2 (F04 convention): one natural bin of a length-N transform described by its signed coordinate,
// its DC/Nyquist identity and its conjugate partner. Pure integer arithmetic; no floating-point
// comparison is used to decide DC, Nyquist or partnership.
public readonly record struct FourierBinCoordinate(
    int Index,
    int SignedIndex,
    double CyclesPerSample,
    bool IsDc,
    bool IsNyquist,
    int ConjugatePartnerIndex);
