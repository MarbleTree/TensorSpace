namespace TensorSpace.Serialization.Json;

public sealed record HarmonicModelJsonOptions
{
    public const int DefaultMaximumPayloadBytes = 16 * 1024 * 1024;
    public const int DefaultMaximumDepth = 32;
    public const int DefaultMaximumHarmonicComponents = 1_024;

    public static HarmonicModelJsonOptions Default { get; } = new();

    public HarmonicModelJsonOptions(
        int maximumPayloadBytes = DefaultMaximumPayloadBytes,
        int maximumDepth = DefaultMaximumDepth,
        int maximumHarmonicComponents = DefaultMaximumHarmonicComponents)
    {
        if (maximumPayloadBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumPayloadBytes), maximumPayloadBytes, "Maximum payload size must be greater than zero.");
        }

        if (maximumDepth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumDepth), maximumDepth, "Maximum JSON depth must be greater than zero.");
        }

        if (maximumHarmonicComponents < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumHarmonicComponents), maximumHarmonicComponents, "Maximum harmonic component count must be zero or greater.");
        }

        MaximumPayloadBytes = maximumPayloadBytes;
        MaximumDepth = maximumDepth;
        MaximumHarmonicComponents = maximumHarmonicComponents;
    }

    public int MaximumPayloadBytes { get; }

    public int MaximumDepth { get; }

    public int MaximumHarmonicComponents { get; }
}
