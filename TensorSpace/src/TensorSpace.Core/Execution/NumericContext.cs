using TensorSpace.Core.Data;

namespace TensorSpace.Core.Execution;

public sealed record NumericContext
{
    public NumericContext(
        int? seed = null,
        double relativeTolerance = 1e-8,
        double absoluteTolerance = 1e-10,
        NumericBudget? budget = null,
        MissingValuePolicy missingValuePolicy = MissingValuePolicy.RejectMissing,
        InfiniteValuePolicy infiniteValuePolicy = InfiniteValuePolicy.RejectInfinity,
        CancellationToken cancellationToken = default)
    {
        ValidateEnum(missingValuePolicy, nameof(missingValuePolicy));
        ValidateEnum(infiniteValuePolicy, nameof(infiniteValuePolicy));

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
        InfiniteValuePolicy = infiniteValuePolicy;
        CancellationToken = cancellationToken;
    }

    public int? Seed { get; }

    public double RelativeTolerance { get; }

    public double AbsoluteTolerance { get; }

    public NumericBudget Budget { get; }

    public MissingValuePolicy MissingValuePolicy { get; }

    public InfiniteValuePolicy InfiniteValuePolicy { get; }

    public CancellationToken CancellationToken { get; }

    private static void ValidateEnum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Unsupported enum value.");
        }
    }
}
