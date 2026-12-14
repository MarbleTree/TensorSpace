using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;

namespace TensorSpace.SignalProcessing.Harmonic;

public sealed record HarmonicFitAttempt
{
    internal HarmonicFitAttempt(
        HarmonicFitOutcome outcome,
        NumericResult<HarmonicFitResult> fit,
        HarmonicFitFailureStage? failureStage,
        string? failureCode,
        string? failureMessage,
        ImmutableArray<NumericWarning> warnings,
        HarmonicFitFailureDiagnostics? diagnostics)
    {
        if (fit is null)
        {
            throw new ArgumentNullException(nameof(fit), "A fit attempt wraps a numeric result.");
        }

        if (warnings.IsDefault)
        {
            throw new ArgumentNullException(nameof(warnings), "Fit attempts require a materialized warning array.");
        }

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unsupported fit outcome.");
        }

        if (failureStage is HarmonicFitFailureStage declaredStage && !Enum.IsDefined(declaredStage))
        {
            throw new ArgumentOutOfRangeException(nameof(failureStage), failureStage, "Unsupported fit failure stage.");
        }

        if (warnings.Length != fit.Warnings.Length)
        {
            throw new ArgumentException("A fit attempt carries the warnings of its underlying numeric result.");
        }

        if (outcome == HarmonicFitOutcome.Succeeded)
        {
            if (!fit.IsSuccess
                || failureStage is not null
                || failureCode is not null
                || failureMessage is not null
                || diagnostics is not null)
            {
                throw new ArgumentException("A succeeded fit attempt carries a successful fit result and no failure stage, code, message or failure diagnostics.");
            }
        }
        else
        {
            if (fit.IsSuccess || failureStage is null || failureCode is null || failureMessage is null)
            {
                throw new ArgumentException("A rejected fit attempt carries the ordinary failure result and a populated failure stage, code and message.");
            }

            if (failureCode != fit.ErrorCode || failureMessage != fit.ErrorMessage)
            {
                throw new ArgumentException("A rejected fit attempt reports the failure code and message of its underlying numeric result.");
            }

            if (diagnostics is not null
                && (failureStage == HarmonicFitFailureStage.Cancellation
                    || failureStage == HarmonicFitFailureStage.TimeBudget
                    || failureStage == HarmonicFitFailureStage.ResourceBudget))
            {
                throw new ArgumentException("An execution-control rejection never carries diagnostic payload.");
            }
        }

        Outcome = outcome;
        Fit = fit;
        FailureStage = failureStage;
        FailureCode = failureCode;
        FailureMessage = failureMessage;
        Warnings = warnings;
        Diagnostics = diagnostics;
    }

    public HarmonicFitOutcome Outcome { get; }

    public NumericResult<HarmonicFitResult> Fit { get; }

    public HarmonicFitFailureStage? FailureStage { get; }

    public string? FailureCode { get; }

    public string? FailureMessage { get; }

    public ImmutableArray<NumericWarning> Warnings { get; }

    public HarmonicFitFailureDiagnostics? Diagnostics { get; }
}
