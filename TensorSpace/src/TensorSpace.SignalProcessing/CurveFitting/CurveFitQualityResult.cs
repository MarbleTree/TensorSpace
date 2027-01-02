using TensorSpace.Core.Diagnostics;
using TensorSpace.SignalProcessing.Analysis;

namespace TensorSpace.SignalProcessing.CurveFitting;

// T7.4 P-8/P-9/P-11/P-13: the closed result carrier of the curve goodness-of-fit analysis.
// It is not the harmonic FitQualityResult and it is not HarmonicFitResult (design §7 C-5):
// neither is extended, referenced or re-specified. Every figure below is a published state
// fixed at construction; no metric is recomputed, re-converted or re-verified on access, and
// nothing in the result aliases a mutable caller array.
public sealed class CurveFitQualityResult
{
    internal CurveFitQualityResult(
        CurveFitQualityOptions options,
        AnalysisMetric sumOfResidualSquares,
        AnalysisMetric totalSumOfSquares,
        AnalysisMetric coefficientOfDetermination,
        AnalysisMetric meanAbsoluteError,
        CurveSourceVerificationVerdict sourceVerification,
        int observationCount,
        int degree,
        double residualRootMeanSquare,
        CurveFitDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (sourceVerification == CurveSourceVerificationVerdict.Rejected)
        {
            throw new ArgumentException(
                "A rejected source is published as a failure, never as a result verdict.");
        }

        if (observationCount < 1 || degree < 0)
        {
            throw new ArgumentException("A goodness-of-fit result requires a positive count and a non-negative degree.");
        }

        if (!double.IsFinite(residualRootMeanSquare) || residualRootMeanSquare < 0)
        {
            throw new ArgumentException("The published residual root-mean-square must be a finite non-negative double.");
        }

        Options = options;
        SumOfResidualSquares = sumOfResidualSquares;
        TotalSumOfSquares = totalSumOfSquares;
        CoefficientOfDetermination = coefficientOfDetermination;
        MeanAbsoluteError = meanAbsoluteError;
        SourceVerification = sourceVerification;
        ObservationCount = observationCount;
        Degree = degree;
        ResidualRootMeanSquare = residualRootMeanSquare;
        Diagnostics = diagnostics;
    }

    public CurveFitQualityOptions Options { get; }

    public AnalysisMetric SumOfResidualSquares { get; }

    public AnalysisMetric TotalSumOfSquares { get; }

    public AnalysisMetric CoefficientOfDetermination { get; }

    public AnalysisMetric MeanAbsoluteError { get; }

    public CurveSourceVerificationVerdict SourceVerification { get; }

    public int ObservationCount { get; }

    public int Degree { get; }

    // D-17: copied from CurveFitResult.ResidualRootMeanSquare. The analysis never recomputes
    // it and never re-derives it from the published SSE (N-6).
    public double ResidualRootMeanSquare { get; }

    public CurveFitDiagnostics Diagnostics { get; }
}
