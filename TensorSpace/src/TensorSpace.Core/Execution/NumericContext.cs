using TensorSpace.Core.Data;

namespace TensorSpace.Core.Execution;

public sealed record NumericContext
{
    public NumericContext(
        int? seed = null,
        double relativeTolerance = 1e-8,
        double absoluteTolerance = 1e-10,
        NumericBudget? budget = null,
        MissingValuePolicy missingValuePolicy = MissingValuePolicy.RejectNonFinite,
        CancellationToken cancellationToken = default)
    {
        if (relativeTolerance <= 0 || double.IsNaN(relativeTolerance) || double.IsInfinity(relativeTolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(relativeTolerance), relativeTolerance, "Relative tolerance must be finite and greater than zero.");
        }

        if (absoluteTolerance < 0 || double.IsNaN(absoluteTolerance) || double.IsInfinity(absoluteTolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(absoluteTolerance), absoluteTolerance, "Absolute tolerance must be finite and zero or greater.");
        }

        Seed = seed;
        RelativeTolerance = relativeTolerance;
        AbsoluteTolerance = absoluteTolerance;
        Budget = budget ?? NumericBudget.Default;
        MissingValuePolicy = missingValuePolicy;
        CancellationToken = cancellationToken;
    }

    public int? Seed { get; }

    public double RelativeTolerance { get; }

    public double AbsoluteTolerance { get; }

    public NumericBudget Budget { get; }

    public MissingValuePolicy MissingValuePolicy { get; }

    public CancellationToken CancellationToken { get; }
}
