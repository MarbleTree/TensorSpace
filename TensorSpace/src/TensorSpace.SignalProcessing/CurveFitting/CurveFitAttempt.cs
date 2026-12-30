using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveFitAttempt
{
    internal CurveFitAttempt(
        bool success,
        CurveFitResult? result,
        CurveFitFailureStage stage,
        string? failureCode,
        string? failureMessage,
        ImmutableArray<NumericWarning> warnings,
        CurveFitFailureDiagnostics? failureDiagnostics,
        CurveSolverDiagnostics? solverDiagnostics)
    {
        if (!Enum.IsDefined(stage))
        {
            throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unsupported curve-fitting failure stage.");
        }

        if (warnings.IsDefault)
        {
            throw new ArgumentNullException(nameof(warnings), "A curve-fit attempt requires a materialized warning array.");
        }

        if (success)
        {
            if (result is null)
            {
                throw new ArgumentException("A successful attempt requires a curve-fit result.");
            }

            if (failureCode is not null || failureMessage is not null || failureDiagnostics is not null)
            {
                throw new ArgumentException("A successful attempt carries no failure code, message or diagnostics.");
            }

            // T7.2 F137: a successful attempt carries solver diagnostics only when the wrapped result
            // does, and it is the same immutable object rather than a second allocation or a copy.
            if (result.SolverDiagnostics is not null && result.SolverDiagnostics != solverDiagnostics)
            {
                throw new ArgumentException("A successful attempt must share the solver diagnostics of its wrapped result.");
            }

            if (result.SolverDiagnostics is null && solverDiagnostics is not null)
            {
                throw new ArgumentException("A successful attempt publishes no solver diagnostics its result does not carry.");
            }
        }
        else
        {
            if (result is not null)
            {
                throw new ArgumentException("A rejected attempt carries no curve-fit result.");
            }

            if (failureCode is null || failureCode.Length == 0)
            {
                throw new ArgumentException("A rejected attempt requires a failure code.");
            }

            if (IsExecutionControlFailure(failureCode) && failureDiagnostics is not null)
            {
                throw new ArgumentException("An execution-control failure never carries a diagnostics payload.");
            }

            // T7.2 P-8: an execution-control failure exposes no numerical payload of either kind.
            if (IsExecutionControlFailure(failureCode) && solverDiagnostics is not null)
            {
                throw new ArgumentException("An execution-control failure never carries solver diagnostics.");
            }
        }

        Success = success;
        Result = result;
        Stage = stage;
        FailureCode = failureCode;
        FailureMessage = failureMessage;
        Warnings = warnings;
        FailureDiagnostics = failureDiagnostics;
        SolverDiagnostics = solverDiagnostics;
    }

    public bool Success { get; }

    public CurveFitResult? Result { get; }

    public CurveFitFailureStage Stage { get; }

    public string? FailureCode { get; }

    public string? FailureMessage { get; }

    public ImmutableArray<NumericWarning> Warnings { get; }

    public CurveFitFailureDiagnostics? FailureDiagnostics { get; }

    public CurveSolverDiagnostics? SolverDiagnostics { get; }

    private static bool IsExecutionControlFailure(string errorCode)
    {
        return errorCode == CurveFitErrorCodes.CancellationRequested
            || errorCode == CurveFitErrorCodes.TimeBudgetExceeded
            || errorCode == CurveFitErrorCodes.ResourceBudgetExceeded;
    }
}
