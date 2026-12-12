namespace TensorSpace.SignalProcessing.FourierTransforms;

public enum FourierNormalization
{
    Backward = 0,    // forward scale 1,     inverse scale 1/N
    Forward = 1,     // forward scale 1/N,   inverse scale 1
    Orthonormal = 2, // forward scale 1/√N,  inverse scale 1/√N
    None = 3,        // forward scale 1,     inverse scale 1
}
