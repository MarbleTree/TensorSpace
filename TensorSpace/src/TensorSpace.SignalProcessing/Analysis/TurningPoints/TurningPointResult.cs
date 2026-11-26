using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Analysis.TurningPoints;

public sealed class TurningPointResult
{
    internal TurningPointResult(ImmutableArray<TurningPoint> turningPoints, TurningPointDiagnostics diagnostics)
    {
        if (turningPoints.IsDefault)
        {
            throw new ArgumentException("Turning-point storage must be initialized.", nameof(turningPoints));
        }

        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        TurningPoints = turningPoints;
    }

    public ImmutableArray<TurningPoint> TurningPoints { get; }

    public TurningPointDiagnostics Diagnostics { get; }
}
