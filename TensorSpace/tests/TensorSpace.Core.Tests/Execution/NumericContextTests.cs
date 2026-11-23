using TensorSpace.Core.Data;
using TensorSpace.Core.Execution;

namespace TensorSpace.Core.Tests.Execution;

public class NumericContextTests
{
    [Fact]
    public void Constructor_AssignsExpectedDefaults()
    {
        NumericContext context = new();

        Assert.Equal(1e-8, context.RelativeTolerance);
        Assert.Equal(1e-10, context.AbsoluteTolerance);
        Assert.Equal(MissingValuePolicy.RejectMissing, context.MissingValuePolicy);
        Assert.Equal(InfiniteValuePolicy.RejectInfinity, context.InfiniteValuePolicy);
        Assert.Equal(NumericBudget.Default, context.Budget);
    }

    [Fact]
    public void Constructor_RejectsInvalidTolerances()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(relativeTolerance: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(relativeTolerance: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(absoluteTolerance: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(absoluteTolerance: double.NaN));
    }

    [Fact]
    public void Budget_RejectsInvalidValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericBudget(0, 512, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericBudget(1, 0, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericBudget(1, 1, TimeSpan.Zero));
    }

    [Fact]
    public void Constructor_RejectsInvalidEnumValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(missingValuePolicy: (MissingValuePolicy)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericContext(infiniteValuePolicy: (InfiniteValuePolicy)999));
    }
}
