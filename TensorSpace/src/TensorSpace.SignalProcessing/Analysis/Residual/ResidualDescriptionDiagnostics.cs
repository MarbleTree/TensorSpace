using TensorSpace.Core.Data;
using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.SignalProcessing.Analysis.Residual;

public sealed class ResidualDescriptionDiagnostics
{
    internal ResidualDescriptionDiagnostics(
        AlgorithmDescriptor algorithmDescriptor,
        int observationCount,
        TimeAxisKind inputAxisKind,
        string valueUnit,
        string energyUnit,
        bool includesEnergy,
        bool isFromHarmonicFit,
        HarmonicFitDiagnostics? fitDiagnostics,
        long statisticsWorkUnits,
        long estimatedWorkUnits,
        long estimatedAdditionalMemoryBytes)
    {
        AlgorithmDescriptor = algorithmDescriptor;
        ObservationCount = observationCount;
        InputAxisKind = inputAxisKind;
        ValueUnit = valueUnit;
        EnergyUnit = energyUnit;
        IncludesEnergy = includesEnergy;
        IsFromHarmonicFit = isFromHarmonicFit;
        FitDiagnostics = fitDiagnostics;
        StatisticsWorkUnits = statisticsWorkUnits;
        EstimatedWorkUnits = estimatedWorkUnits;
        EstimatedAdditionalMemoryBytes = estimatedAdditionalMemoryBytes;
    }

    public AlgorithmDescriptor AlgorithmDescriptor { get; }

    public int ObservationCount { get; }

    public TimeAxisKind InputAxisKind { get; }

    public string ValueUnit { get; }

    public string EnergyUnit { get; }

    public bool IncludesEnergy { get; }

    public bool IsFromHarmonicFit { get; }

    public HarmonicFitDiagnostics? FitDiagnostics { get; }

    public long StatisticsWorkUnits { get; }

    public int WorkEstimateVersion => 1;

    public long EstimatedWorkUnits { get; }

    public int MemoryEstimateVersion => 1;

    public long EstimatedAdditionalMemoryBytes { get; }
}
