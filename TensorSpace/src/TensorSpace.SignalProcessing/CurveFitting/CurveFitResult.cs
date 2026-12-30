using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;

namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed class CurveFitResult
{
    internal CurveFitResult(
        CurveFitOptions options,
        ImmutableArray<double> independentValues,
        string independentUnit,
        string dependentUnit,
        ImmutableArray<double> normalizedCoefficients,
        double centerX,
        double scaleX,
        double trainingXMin,
        double trainingXMax,
        ImmutableArray<double> fittedValues,
        ImmutableArray<double> residualValues,
        double residualRootMeanSquare,
        int residualDegreesOfFreedom,
        CurveFitDiagnostics diagnostics,
        CurveSolverDiagnostics? solverDiagnostics,
        ObservationSet? source)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (independentValues.IsDefault
            || fittedValues.IsDefault
            || residualValues.IsDefault
            || normalizedCoefficients.IsDefault)
        {
            throw new ArgumentException("A curve-fit result requires materialized coordinate, coefficient, fitted and residual arrays.");
        }

        if (independentValues.Length != fittedValues.Length || independentValues.Length != residualValues.Length)
        {
            throw new ArgumentException("Fitted and residual values must align one-to-one with the training coordinates.");
        }

        if (normalizedCoefficients.Length < 1)
        {
            throw new ArgumentException("A curve-fit result carries at least one normalized-basis coefficient.");
        }

        // T7.2 F145: the requested degree and the coefficient count are one quantity, so a result
        // cannot advertise a degree its coefficient array does not carry.
        if (options.Degree + 1 != normalizedCoefficients.Length)
        {
            throw new ArgumentException("The requested degree must agree with the normalized-basis coefficient count.");
        }

        if (independentValues.Length < Math.Max(2, normalizedCoefficients.Length))
        {
            throw new ArgumentException("A curve-fit result requires at least max(2, parameter count) training observations.");
        }

        for (int index = 0; index < normalizedCoefficients.Length; index++)
        {
            if (!double.IsFinite(normalizedCoefficients[index]))
            {
                throw new ArgumentException("Normalized-basis coefficients must be finite.");
            }
        }

        if (!double.IsFinite(centerX) || !double.IsFinite(scaleX) || scaleX <= 0)
        {
            throw new ArgumentException("The normalization record requires a finite center and a positive finite scale.");
        }

        if (!double.IsFinite(trainingXMin) || !double.IsFinite(trainingXMax) || trainingXMin > trainingXMax)
        {
            throw new ArgumentException("Training coordinate bounds must be finite and correctly ordered.");
        }

        if (!double.IsFinite(residualRootMeanSquare) || residualRootMeanSquare < 0)
        {
            throw new ArgumentException("The residual root-mean-square must be a finite non-negative double.");
        }

        if (residualDegreesOfFreedom != independentValues.Length - normalizedCoefficients.Length)
        {
            throw new ArgumentException("Residual degrees of freedom must equal the sample count minus the parameter count.");
        }

        if (diagnostics.SampleCount != independentValues.Length
            || diagnostics.ParameterCount != normalizedCoefficients.Length
            || diagnostics.NumericalRank != normalizedCoefficients.Length)
        {
            throw new ArgumentException("Diagnostics metadata must agree with the result arrays and the full-rank invariant.");
        }

        if (options.RetainSource != (source is not null))
        {
            throw new ArgumentException("The source reference is populated only when RetainSource is set.");
        }

        // T7.2 P-8: the solver-diagnostics carrier is present iff retention is not None, and its
        // published shape agrees with the retention mode and the result's own dimensions.
        if (solverDiagnostics is not null)
        {
            if (options.SingularValueRetention == CurveSingularValueRetention.None)
            {
                throw new ArgumentException("Solver diagnostics are published only when singular-value retention is requested.");
            }

            int expectedSingularValueCount = options.SingularValueRetention == CurveSingularValueRetention.FullArray
                ? normalizedCoefficients.Length
                : 0;
            if (solverDiagnostics.SampleCount != independentValues.Length
                || solverDiagnostics.ParameterCount != normalizedCoefficients.Length
                || solverDiagnostics.Retention != options.SingularValueRetention
                || solverDiagnostics.SingularValues.Length != expectedSingularValueCount)
            {
                throw new ArgumentException("Solver diagnostics must agree with the retention mode and the result dimensions.");
            }
        }
        else if (options.SingularValueRetention != CurveSingularValueRetention.None)
        {
            throw new ArgumentException("A retention-requesting successful fit must publish solver diagnostics.");
        }

        Options = options;
        IndependentValues = independentValues;
        IndependentUnit = independentUnit;
        DependentUnit = dependentUnit;
        NormalizedCoefficients = normalizedCoefficients;
        CenterX = centerX;
        ScaleX = scaleX;
        TrainingXMin = trainingXMin;
        TrainingXMax = trainingXMax;
        FittedValues = fittedValues;
        ResidualValues = residualValues;
        ResidualRootMeanSquare = residualRootMeanSquare;
        ResidualDegreesOfFreedom = residualDegreesOfFreedom;
        Diagnostics = diagnostics;
        SolverDiagnostics = solverDiagnostics;
        Source = source;
    }

    public CurveFitOptions Options { get; }

    public ImmutableArray<double> IndependentValues { get; }

    public string IndependentUnit { get; }

    public string DependentUnit { get; }

    public ImmutableArray<double> NormalizedCoefficients { get; }

    public double CenterX { get; }

    public double ScaleX { get; }

    public double TrainingXMin { get; }

    public double TrainingXMax { get; }

    public ImmutableArray<double> FittedValues { get; }

    public ImmutableArray<double> ResidualValues { get; }

    public double ResidualRootMeanSquare { get; }

    public int ResidualDegreesOfFreedom { get; }

    public CurveFitDiagnostics Diagnostics { get; }

    public CurveSolverDiagnostics? SolverDiagnostics { get; }

    public ObservationSet? Source { get; }

    public int Count => IndependentValues.Length;

    // T7.2 P-2: the degree is derived from the normalized-basis coefficient count.
    public int Degree => NormalizedCoefficients.Length - 1;

    // Complete bridge (F117): the snapshot carries the units, coefficients, normalization
    // record and training bounds, so it never requires the ObservationSet.
    public CurveModelSnapshot ToModelSnapshot()
    {
        CurveModelParameters parameters = new(
            IndependentValues.Length,
            CenterX,
            ScaleX,
            TrainingXMin,
            TrainingXMax,
            NormalizedCoefficients,
            IndependentUnit,
            DependentUnit);

        CurveFitProvenance provenance = new(
            Diagnostics.AlgorithmDescriptor,
            Diagnostics.SampleCount,
            Diagnostics.ParameterCount,
            Diagnostics.NumericalRank,
            Diagnostics.RankTolerance,
            Diagnostics.ConditionNumberAvailable,
            Diagnostics.ConditionNumber,
            Diagnostics.IllConditioningPolicy,
            Diagnostics.Warnings);

        return new(CurveModelDescriptor.Current, parameters, provenance);
    }
}
