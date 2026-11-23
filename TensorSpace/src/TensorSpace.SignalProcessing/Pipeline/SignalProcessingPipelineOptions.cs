using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Pipeline;

public sealed record SignalProcessingPipelineOptions
{
    public SignalProcessingPipelineOptions(
        SignalPreprocessingMethod preprocessingMethod = SignalPreprocessingMethod.RemoveMean,
        WindowType windowType = WindowType.Rectangular,
        WindowConvention windowConvention = WindowConvention.Symmetric,
        PeakDetectionOptions? peakDetectionOptions = null)
    {
        ValidateEnum(preprocessingMethod, nameof(preprocessingMethod));
        ValidateEnum(windowType, nameof(windowType));
        ValidateEnum(windowConvention, nameof(windowConvention));

        PreprocessingMethod = preprocessingMethod;
        WindowType = windowType;
        WindowConvention = windowConvention;
        PeakDetectionOptions = peakDetectionOptions ?? TensorSpace.SignalProcessing.Spectral.PeakDetectionOptions.Default;
    }

    public static SignalProcessingPipelineOptions Default { get; } = new();

    public SignalPreprocessingMethod PreprocessingMethod { get; }

    public WindowType WindowType { get; }

    public WindowConvention WindowConvention { get; }

    public PeakDetectionOptions PeakDetectionOptions { get; }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
