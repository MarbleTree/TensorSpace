using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Preprocessing;

public class SignalPreprocessorLinearDetrendTests
{
    private readonly SignalPreprocessor _preprocessor = new();

    [Fact]
    public void DetrendLinear_RecoversKnownTrend()
    {
        double[] values = SeriesFactory.CreateLinearSeries(64, intercept: 4, slope: 0.02);
        var input = SeriesFactory.CreateUniformSeries(values);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value.Intercept, precision: 12);
        Assert.Equal(0.02, result.Value.Slope, precision: 12);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare, precision: 12);
        for (int i = 0; i < result.Value.ResidualSeries.Count; i++)
        {
            Assert.Equal(0, result.Value.ResidualSeries[i], precision: 10);
        }
    }

    [Fact]
    public void DetrendLinear_ConstantSignalReturnsNearZeroSlopeAndResidual()
    {
        var input = SeriesFactory.CreateUniformSeries([3.5, 3.5, 3.5, 3.5, 3.5]);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(3.5, result.Value.Intercept, precision: 13);
        Assert.Equal(0, result.Value.Slope, precision: 13);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare, precision: 13);
    }

    [Fact]
    public void DetrendLinear_TwoSamplesFitExactly()
    {
        var input = SeriesFactory.CreateUniformSeries([1, 3]);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Intercept, precision: 14);
        Assert.Equal(2, result.Value.Slope, precision: 14);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare, precision: 14);
    }

    [Fact]
    public void DetrendLinear_SingleSampleHasExplicitBehavior()
    {
        var input = SeriesFactory.CreateUniformSeries([9.25]);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(9.25, result.Value.Intercept, precision: 14);
        Assert.Equal(0, result.Value.Slope, precision: 14);
        Assert.Equal(0, result.Value.ResidualSeries[0], precision: 14);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void DetrendLinear_PreservesInputImmutability()
    {
        var input = SeriesFactory.CreateUniformSeries([2, 4, 6, 8]);

        _ = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.Equal(2, input[0]);
        Assert.Equal(8, input[3]);
    }

    [Fact]
    public void DetrendLinear_RejectsTimestampedAxis()
    {
        var input = SeriesFactory.CreateTimestampedSeries([1, 2, 3]);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.InvalidAxisKind, result.ErrorCode);
    }

    [Fact]
    public void DetrendLinear_RecoversExtremeRepresentableTrendWithoutOverflow()
    {
        var input = SeriesFactory.CreateUniformSeries([-8e307, -4e307, 0, 4e307, 8e307]);

        var result = _preprocessor.DetrendLinear(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.True(Math.Abs((result.Value.Intercept - (-8e307)) / 8e307) < 1e-14);
        Assert.True(Math.Abs((result.Value.Slope - 4e307) / 4e307) < 1e-14);
        Assert.True(double.IsFinite(result.Value.ResidualRootMeanSquare));
        Assert.All(result.Value.ResidualSeries.Values, value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void DetrendLinear_EnforcesIterationBudgetBoundary()
    {
        var input = SeriesFactory.CreateUniformSeries([1, 3]);
        NumericContext exactBudget = new(budget: new NumericBudget(maxIterations: 12, maxMemoryMegabytes: 32, maxWallClockTime: null));
        NumericContext insufficientBudget = new(budget: new NumericBudget(maxIterations: 11, maxMemoryMegabytes: 32, maxWallClockTime: null));

        Assert.True(_preprocessor.DetrendLinear(input, exactBudget).IsSuccess);
        var rejected = _preprocessor.DetrendLinear(input, insufficientBudget);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    [Fact]
    public void DetrendLinear_IsDeterministic()
    {
        var input = SeriesFactory.CreateUniformSeries([1.1, 2.9, 5.2, 7.8, 10.1, 12.4]);
        NumericContext context = new(seed: 123);

        var first = _preprocessor.DetrendLinear(input, context);
        var second = _preprocessor.DetrendLinear(input, context);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.Intercept, second.Value.Intercept, precision: 14);
        Assert.Equal(first.Value.Slope, second.Value.Slope, precision: 14);

        for (int i = 0; i < first.Value.ResidualSeries.Count; i++)
        {
            Assert.Equal(first.Value.ResidualSeries[i], second.Value.ResidualSeries[i], precision: 14);
        }
    }
}
