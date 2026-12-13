using TensorSpace.Core.Metadata;

namespace TensorSpace.SignalProcessing.FourierTransforms;

// Single source of truth for the algorithm descriptors reported by the T6.2 frequency utilities.
internal sealed class FourierUtilityDescriptors
{
    internal static readonly AlgorithmDescriptor BinCoordinate = new(
        "fourier.bin-coordinate",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor FrequencyAxis = new(
        "fourier.frequency-axis",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "uniform-sample-interval",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor Shift = new(
        "fourier.shift",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");

    internal static readonly AlgorithmDescriptor InverseShift = new(
        "fourier.inverse-shift",
        new Version(1, 0, 0),
        AlgorithmCapability.Utility,
        "none",
        optionsSchemaVersion: "1",
        outputSchemaVersion: "1");
}
