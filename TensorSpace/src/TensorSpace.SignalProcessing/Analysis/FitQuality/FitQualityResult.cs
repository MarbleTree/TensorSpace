using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.FitQuality;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Analysis.FitQuality;

public sealed class FitQualityResult
{
    internal FitQualityResult(
        int observationCount,
        TimeAxisKind inputAxisKind,
        string valueUnit,
        string totalSumOfSquaresUnit,
        FitQualityOptions options,
        AlgorithmDescriptor algorithmDescriptor,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes,
        SourceVerificationVerdict sourceVerification,
        AnalysisMetric totalSumOfSquares,
        AnalysisMetric coefficientOfDetermination,
        HarmonicFitDiagnostics fitDiagnostics)
    {
        ObservationCount = observationCount;
        InputAxisKind = inputAxisKind;
        ValueUnit = valueUnit;
        TotalSumOfSquaresUnit = totalSumOfSquaresUnit;
        Options = options;
        AlgorithmDescriptor = algorithmDescriptor;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
        SourceVerification = sourceVerification;
        TotalSumOfSquares = totalSumOfSquares;
        CoefficientOfDetermination = coefficientOfDetermination;
        FitDiagnostics = fitDiagnostics;
    }

    public int ObservationCount { get; }

    public TimeAxisKind InputAxisKind { get; }

    public string ValueUnit { get; }

    public string TotalSumOfSquaresUnit { get; }

    public FitQualityOptions Options { get; }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }

    // The outcome of the explicitly selected source-verification tier. A
    // ConsistentNotVerified verdict never asserts that the supplied series is the
    // consumed source; VerifiedByReferenceIdentity does.
    public SourceVerificationVerdict SourceVerification { get; }

    // SST of the verified source series, in "{valueUnit}^2".
    public AnalysisMetric TotalSumOfSquares { get; }

    // R-squared of the fit against the verified source series, unitless. It is never
    // a statement about predictive reliability.
    public AnalysisMetric CoefficientOfDetermination { get; }

    // The fit's own diagnostics, carried by reference (the ResidualDescriber
    // precedent) and never re-projected into a new record.
    public HarmonicFitDiagnostics FitDiagnostics { get; }
}
