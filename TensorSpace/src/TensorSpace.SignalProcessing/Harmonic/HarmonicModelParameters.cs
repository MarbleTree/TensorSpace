using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed class HarmonicModelParameters
{
    public HarmonicModelParameters(
        int trainingSampleCount,
        double centerSampleIndex,
        double sampleInterval,
        string sampleIntervalUnit,
        string valueUnit,
        double interceptAtCenter,
        double? linearTrendSlopePerSample,
        IEnumerable<HarmonicModelComponent> harmonics)
    {
        if (trainingSampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(trainingSampleCount), trainingSampleCount, "Training sample count must be greater than zero.");
        }

        double expectedCenter = (trainingSampleCount - 1) / 2d;
        if (!double.IsFinite(centerSampleIndex) || centerSampleIndex != expectedCenter)
        {
            throw new ArgumentOutOfRangeException(
                nameof(centerSampleIndex),
                centerSampleIndex,
                $"Center sample index must equal (N-1)/2, which is {expectedCenter} for this training sample count.");
        }

        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleInterval), sampleInterval, "Sample interval must be finite and greater than zero.");
        }

        SampleIntervalUnit = NormalizeRequiredUnit(sampleIntervalUnit, nameof(sampleIntervalUnit));
        ValueUnit = NormalizeRequiredUnit(valueUnit, nameof(valueUnit));

        if (!double.IsFinite(interceptAtCenter))
        {
            throw new ArgumentOutOfRangeException(nameof(interceptAtCenter), interceptAtCenter, "Center intercept must be finite.");
        }

        if (linearTrendSlopePerSample is double slope && !double.IsFinite(slope))
        {
            throw new ArgumentOutOfRangeException(nameof(linearTrendSlopePerSample), slope, "Linear trend slope must be finite when supplied.");
        }

        ArgumentNullException.ThrowIfNull(harmonics);

        ImmutableArray<HarmonicModelComponent>.Builder copied = ImmutableArray.CreateBuilder<HarmonicModelComponent>();
        HashSet<double> frequencies = [];
        foreach (HarmonicModelComponent harmonic in harmonics)
        {
            ValidateHarmonic(harmonic);
            if (!frequencies.Add(harmonic.FrequencyCyclesPerSample))
            {
                throw new ArgumentException("Harmonic frequencies must be unique.", nameof(harmonics));
            }

            copied.Add(harmonic);
        }

        TrainingSampleCount = trainingSampleCount;
        CenterSampleIndex = centerSampleIndex;
        SampleInterval = sampleInterval;
        InterceptAtCenter = interceptAtCenter;
        LinearTrendSlopePerSample = linearTrendSlopePerSample;
        Harmonics = copied.ToImmutable();
    }

    public int TrainingSampleCount { get; }

    public double CenterSampleIndex { get; }

    public double SampleInterval { get; }

    public string SampleIntervalUnit { get; }

    public string ValueUnit { get; }

    public double InterceptAtCenter { get; }

    public double? LinearTrendSlopePerSample { get; }

    public ImmutableArray<HarmonicModelComponent> Harmonics { get; }

    private static string NormalizeRequiredUnit(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Unit is required.", parameterName);
        }

        return value.Trim();
    }

    private static void ValidateHarmonic(HarmonicModelComponent harmonic)
    {
        if (!double.IsFinite(harmonic.FrequencyCyclesPerSample)
            || harmonic.FrequencyCyclesPerSample <= 0
            || harmonic.FrequencyCyclesPerSample >= 0.5)
        {
            throw new ArgumentException("Every harmonic frequency must be finite and strictly between zero and Nyquist.", nameof(harmonic));
        }

        if (!double.IsFinite(harmonic.CosineCoefficient) || !double.IsFinite(harmonic.SineCoefficient))
        {
            throw new ArgumentException("Every harmonic coefficient must be finite.", nameof(harmonic));
        }
    }
}
