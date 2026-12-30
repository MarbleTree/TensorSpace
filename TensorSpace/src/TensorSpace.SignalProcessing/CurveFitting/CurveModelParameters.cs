using System.Collections.Immutable;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveModelParameters
{
    internal CurveModelParameters(
        int trainingSampleCount,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax,
        ImmutableArray<double> coefficients,
        string independentUnit,
        string dependentUnit)
    {
        if (trainingSampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(trainingSampleCount), trainingSampleCount, "Training sample count must be positive.");
        }

        if (!double.IsFinite(centerX) || !double.IsFinite(scaleX) || scaleX <= 0)
        {
            throw new ArgumentException("Model parameters require a finite center and a positive finite abscissa scale.");
        }

        if (!double.IsFinite(trainingXMin) || !double.IsFinite(trainingXMax) || trainingXMin > trainingXMax)
        {
            throw new ArgumentException("Model parameters require finite, correctly ordered training coordinate bounds.");
        }

        if (coefficients.IsDefault || coefficients.Length < 1)
        {
            throw new ArgumentException("Model parameters require at least one normalized monomial coefficient.");
        }

        for (int index = 0; index < coefficients.Length; index++)
        {
            if (!double.IsFinite(coefficients[index]))
            {
                throw new ArgumentException("Model parameters require finite coefficients.");
            }
        }

        if (string.IsNullOrWhiteSpace(independentUnit) || string.IsNullOrWhiteSpace(dependentUnit))
        {
            throw new ArgumentException("Model parameters require non-blank coordinate and value units.");
        }

        TrainingSampleCount = trainingSampleCount;
        Degree = coefficients.Length - 1;
        CenterX = centerX;
        ScaleX = scaleX;
        TrainingXMin = trainingXMin;
        TrainingXMax = trainingXMax;
        Coefficients = coefficients;
        IndependentUnit = independentUnit.Trim();
        DependentUnit = dependentUnit.Trim();
    }

    public int TrainingSampleCount { get; }

    // T7.2 P-3: the degree is carried as model metadata, derived from the coefficient count.
    public int Degree { get; }

    public double CenterX { get; }

    public double ScaleX { get; }

    public double TrainingXMin { get; }

    public double TrainingXMax { get; }

    public ImmutableArray<double> Coefficients { get; }

    public string IndependentUnit { get; }

    public string DependentUnit { get; }
}
