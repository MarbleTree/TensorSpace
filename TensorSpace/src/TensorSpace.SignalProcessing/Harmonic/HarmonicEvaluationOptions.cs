namespace TensorSpace.SignalProcessing.Harmonic;

public sealed record HarmonicEvaluationOptions
{
    public static HarmonicEvaluationOptions Default { get; } = new();

    public HarmonicEvaluationOptions(bool allowExtrapolation = false)
    {
        AllowExtrapolation = allowExtrapolation;
    }

    public bool AllowExtrapolation { get; }
}
