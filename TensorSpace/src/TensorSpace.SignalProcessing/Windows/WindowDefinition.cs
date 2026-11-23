using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.Windows;

public sealed class WindowDefinition
{
    internal WindowDefinition(
        WindowType type,
        WindowConvention convention,
        ImmutableArray<double> coefficients,
        double coefficientSum,
        double coherentGain,
        double energy,
        double meanSquare)
    {
        Type = type;
        Convention = convention;
        Coefficients = coefficients;
        CoefficientSum = coefficientSum;
        CoherentGain = coherentGain;
        Energy = energy;
        MeanSquare = meanSquare;
    }

    public WindowType Type { get; }

    public WindowConvention Convention { get; }

    public int Length => Coefficients.Length;

    public ImmutableArray<double> Coefficients { get; }

    public double CoefficientSum { get; }

    public double CoherentGain { get; }

    public double Energy { get; }

    public double MeanSquare { get; }
}
