using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

// Single source of truth for the algorithm descriptors reported by the Fourier transforms.
internal sealed class FourierAlgorithmDescriptors
{
    internal static readonly AlgorithmDescriptor Forward = new(
        "fourier.forward",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor Inverse = new(
        "fourier.inverse",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor RealForward = new(
        "fourier.real-forward",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor RealReconstruct = new(
        "fourier.real-reconstruct",
        new Version(1, 0, 0),
        AlgorithmCapability.Transform,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");
}
