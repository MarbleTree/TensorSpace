namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.2 P-6: additive retention surface mirroring the accepted HarmonicSingularValueRetention.
// None is the default and the accepted T7.1 behaviour; nothing is allocated for it.
public enum CurveSingularValueRetention
{
    None = 0,
    Extrema = 1,
    FullArray = 2,
}
