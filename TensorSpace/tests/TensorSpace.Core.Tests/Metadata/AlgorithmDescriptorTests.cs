using TensorSpace.Core.Metadata;

namespace TensorSpace.Core.Tests.Metadata;

public class AlgorithmDescriptorTests
{
    [Fact]
    public void Constructor_StoresValues()
    {
        AlgorithmDescriptor descriptor = new(
            id: "TensorSpace.Core.Identity",
            version: new Version(1, 0, 0),
            capability: AlgorithmCapability.Transform,
            requiredSamplingAssumption: "Uniform",
            optionsSchemaVersion: "1.0",
            outputSchemaVersion: "1.0");

        Assert.Equal("TensorSpace.Core.Identity", descriptor.Id);
        Assert.Equal(new Version(1, 0, 0), descriptor.Version);
        Assert.Equal(AlgorithmCapability.Transform, descriptor.Capability);
    }

    [Fact]
    public void Constructor_RejectsMissingStrings()
    {
        Version version = new(1, 0, 0);

        Assert.Throws<ArgumentException>(() => new AlgorithmDescriptor(" ", version, AlgorithmCapability.Utility, "Uniform", "1.0", "1.0"));
        Assert.Throws<ArgumentException>(() => new AlgorithmDescriptor("id", version, AlgorithmCapability.Utility, " ", "1.0", "1.0"));
        Assert.Throws<ArgumentException>(() => new AlgorithmDescriptor("id", version, AlgorithmCapability.Utility, "Uniform", " ", "1.0"));
        Assert.Throws<ArgumentException>(() => new AlgorithmDescriptor("id", version, AlgorithmCapability.Utility, "Uniform", "1.0", " "));
    }

    [Fact]
    public void Constructor_RejectsInvalidEnumValues()
    {
        Version version = new(1, 0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => new AlgorithmDescriptor("id", version, (AlgorithmCapability)999, "Uniform", "1.0", "1.0"));
    }
}
