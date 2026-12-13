using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.FourierTransforms;

// Immutable frequency axis produced by FourierFrequencyUtility.ResolveFrequencyAxis. The constructor is
// internal (T6.1 precedent): operation-generated axes are not constructible by callers, and the
// constructor validates metadata consistency in constant time only - no full-length re-validation pass.
public sealed class FourierFrequencyAxis
{
    internal FourierFrequencyAxis(
        int length,
        double sampleInterval,
        string sampleIntervalUnit,
        double frequencyResolution,
        ImmutableArray<int> signedIndex,
        ImmutableArray<double> signedCyclesPerSample,
        ImmutableArray<double> frequency)
    {
        if (length < 1 || length > FourierTransform.MaxSupportedTransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Axis length must be a supported transform length.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sampling interval must be a finite positive value.");
        }

        if (string.IsNullOrWhiteSpace(sampleIntervalUnit))
        {
            throw new ArgumentOutOfRangeException(nameof(sampleIntervalUnit), sampleIntervalUnit, "Sampling interval unit must be a non-blank string.");
        }

        // F46: the resolution must be a finite positive value on its own, so an interval whose T1 result
        // overflows cannot pass the consistency comparison below.
        if (!double.IsFinite(frequencyResolution) || frequencyResolution <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(frequencyResolution), frequencyResolution, "Frequency resolution must be a finite positive value.");
        }

        // Consistency is numeric equality with the accepted T1 calculation, not bitwise identity: -0.0 and
        // 0.0 compare equal, while NaN never does.
        double expectedResolution = TensorSpace.SignalProcessing.Spectral.SpectralFrequencyResolution.Calculate(length, sampleInterval);
        if (frequencyResolution != expectedResolution)
        {
            throw new ArgumentOutOfRangeException(nameof(frequencyResolution), frequencyResolution, "Frequency resolution must equal the value the accepted T1 calculation derives for the length and sampling interval.");
        }

        if (signedIndex.Length != length || signedCyclesPerSample.Length != length || frequency.Length != length)
        {
            throw new ArgumentOutOfRangeException(nameof(signedIndex), signedIndex.Length, "Each coordinate array must carry one coordinate per bin.");
        }

        // Constant-time endpoint invariants: bin zero is DC, the final bin is the last negative
        // coordinate (-1 for every length >= 2), and the most negative coordinate sits at the
        // even-length Nyquist bin N/2 or the first negative bin (N+1)/2 of an odd length.
        if (signedIndex[0] != 0 || signedIndex[length - 1] != (length == 1 ? 0 : -1))
        {
            throw new ArgumentOutOfRangeException(nameof(signedIndex), signedIndex[0], "Signed index endpoints must follow the signed-coordinate convention.");
        }

        if (length >= 2)
        {
            int mostNegativeBin = (length % 2 == 0) ? length / 2 : (length + 1) / 2;
            int expectedMostNegative = (length % 2 == 0) ? -(length / 2) : -((length - 1) / 2);
            if (signedIndex[mostNegativeBin] != expectedMostNegative)
            {
                throw new ArgumentOutOfRangeException(nameof(signedIndex), signedIndex[mostNegativeBin], "The most negative signed coordinate must sit at the Nyquist bin for even lengths and the first negative bin for odd lengths.");
            }
        }

        if (frequency[0] != 0d || System.BitConverter.DoubleToInt64Bits(frequency[0]) < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frequency), frequency[0], "The DC physical coordinate must be positive zero.");
        }

        Length = length;
        SampleInterval = sampleInterval;
        SampleIntervalUnit = sampleIntervalUnit;
        FrequencyResolution = frequencyResolution;
        SignedIndex = signedIndex;
        SignedCyclesPerSample = signedCyclesPerSample;
        Frequency = frequency;
    }

    public int Length { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    // Computed so the reported unit cannot drift from the sampling unit (T1 SpectrumResult precedent).
    public string FrequencyUnit => $"cycles per {SampleIntervalUnit}";

    public double FrequencyResolution { get; }

    public ImmutableArray<int> SignedIndex { get; }

    public ImmutableArray<double> SignedCyclesPerSample { get; }

    public ImmutableArray<double> Frequency { get; }
}
