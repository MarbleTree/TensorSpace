namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

// T2.6.2 (T2.6-PUBLIC-CONTRACTS.md section 5): the goodness-of-fit selection and the
// required source-verification mode. Both are mandatory: there is no default
// verification mode, so a required reference-identity check can never be silently
// downgraded to the weaker residual-consistency predicate.
public sealed record FitQualityOptions
{
    public FitQualityOptions(
        FitQualitySelection selection,
        SourceVerificationMode verificationMode)
    {
        if ((selection & ~FitQualitySelection.All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(selection), selection, "Unknown goodness-of-fit selection bits are not supported.");
        }

        if (!Enum.IsDefined(verificationMode))
        {
            throw new ArgumentOutOfRangeException(nameof(verificationMode), verificationMode, "Unsupported source-verification mode.");
        }

        Selection = selection;
        VerificationMode = verificationMode;
    }

    public FitQualitySelection Selection { get; }

    public SourceVerificationMode VerificationMode { get; }
}
