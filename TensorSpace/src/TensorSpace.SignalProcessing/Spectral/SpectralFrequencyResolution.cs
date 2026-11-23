namespace TensorSpace.SignalProcessing.Spectral;

internal static class SpectralFrequencyResolution
{
    public static double Calculate(int sampleCount, double sampleInterval)
    {
        int intervalExponent = Math.ILogB(sampleInterval);
        double intervalMantissa = Math.ScaleB(sampleInterval, -intervalExponent);
        double scaledReciprocal = (1d / sampleCount) / intervalMantissa;
        return Math.ScaleB(scaledReciprocal, -intervalExponent);
    }
}
