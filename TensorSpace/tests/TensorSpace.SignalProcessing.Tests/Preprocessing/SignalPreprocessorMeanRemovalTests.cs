using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Preprocessing;
using TensorSpace.SignalProcessing.Tests.Fixtures;

namespace TensorSpace.SignalProcessing.Tests.Preprocessing;

public class SignalPreprocessorMeanRemovalTests
{
    private readonly SignalPreprocessor _preprocessor = new();

    [Fact]
    public void RemoveMean_ComputesExpectedResidualAndMean()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 3, 5, 7], sampleInterval: 0.25, sampleIntervalUnit: "seconds");

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.True(result.IsSuccess);
        MeanRemovalResult value = result.Value;
        Assert.Equal(4, value.Mean, precision: 14);
        Assert.Equal(-3, value.ResidualSeries[0], precision: 14);
        Assert.Equal(3, value.ResidualSeries[3], precision: 14);
        Assert.Equal(0.25, value.SampleInterval, precision: 14);
        Assert.Equal("seconds", value.SampleIntervalUnit);
    }

    [Fact]
    public void RemoveMean_ConstantSignalReturnsZeroResiduals()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([2, 2, 2, 2]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.True(result.IsSuccess);
        for (int i = 0; i < result.Value.ResidualSeries.Count; i++)
        {
            Assert.Equal(0, result.Value.ResidualSeries[i], precision: 14);
        }

        Assert.Equal(2, result.Value.Mean, precision: 14);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare, precision: 14);
    }

    [Fact]
    public void RemoveMean_PreservesInputImmutability()
    {
        double[] values = [1, 2, 3];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);

        _ = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.Equal(1, input[0]);
        Assert.Equal(2, input[1]);
        Assert.Equal(3, input[2]);
    }

    [Fact]
    public void RemoveMean_RejectsTimestampedAxis()
    {
        SampledSeries input = SeriesFactory.CreateTimestampedSeries([1, 2, 3]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.InvalidAxisKind, result.ErrorCode);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RemoveMean_RejectsNonFiniteInputs(double nonFinite)
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, nonFinite, 3]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.NonFiniteInput, result.ErrorCode);
    }

    [Fact]
    public void RemoveMean_HandlesRepresentableExtremeMeanWithoutOverflow()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.MaxValue, double.MaxValue]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(double.MaxValue, result.Value.Mean);
        Assert.Equal(0, result.Value.ResidualRootMeanSquare);
        Assert.All(result.Value.ResidualSeries.Values, value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void RemoveMean_UsesScaledRmsForExtremeResiduals()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.MaxValue, -double.MaxValue]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Mean);
        Assert.Equal(double.MaxValue, result.Value.ResidualRootMeanSquare);
    }

    [Fact]
    public void RemoveMean_FailsWhenResidualCannotBeRepresented()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([double.MaxValue, double.MaxValue, -double.MaxValue]);

        var result = _preprocessor.RemoveMean(input, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.NumericalFailure, result.ErrorCode);
    }

    [Fact]
    public void RemoveMean_EnforcesIterationBudgetAtOperationBoundary()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);
        NumericContext exactBudget = new(budget: new NumericBudget(maxIterations: 10, maxMemoryMegabytes: 32, maxWallClockTime: TimeSpan.FromSeconds(1)));
        NumericContext insufficientBudget = new(budget: new NumericBudget(maxIterations: 9, maxMemoryMegabytes: 32, maxWallClockTime: TimeSpan.FromSeconds(1)));

        Assert.True(_preprocessor.RemoveMean(input, exactBudget).IsSuccess);
        NumericResult<MeanRemovalResult> rejected = _preprocessor.RemoveMean(input, insufficientBudget);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    [Fact]
    public void RemoveMean_EnforcesMemoryAndTimeBudgets()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3]);
        NumericContext memoryBudget = new(budget: new NumericBudget(maxIterations: 500_000, maxMemoryMegabytes: 1, maxWallClockTime: null));
        NumericContext timeBudget = new(budget: new NumericBudget(maxIterations: 100, maxMemoryMegabytes: 32, maxWallClockTime: TimeSpan.FromTicks(1)));

        NumericResult<MeanRemovalResult> timeRejected = _preprocessor.RemoveMean(input, timeBudget);
        Assert.False(timeRejected.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.TimeBudgetExceeded, timeRejected.ErrorCode);

        double[] largeValues = new double[70_000];
        SampledSeries largeInput = SeriesFactory.CreateUniformSeries(largeValues);
        NumericResult<MeanRemovalResult> memoryRejected = _preprocessor.RemoveMean(largeInput, memoryBudget);
        Assert.False(memoryRejected.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.ResourceBudgetExceeded, memoryRejected.ErrorCode);
    }

    [Fact]
    public void RemoveMean_HonorsCancellation()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3]);
        using CancellationTokenSource cts = new();
        cts.Cancel();
        NumericContext context = new(cancellationToken: cts.Token);

        var result = _preprocessor.RemoveMean(input, context);

        Assert.False(result.IsSuccess);
        Assert.Equal(PreprocessingErrorCodes.CancellationRequested, result.ErrorCode);
    }
}
