using System.Collections.Immutable;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Tests.Fixtures;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.SignalProcessing.Tests.Windows;

public class WindowFunctionTests
{
    [Theory]
    [InlineData(WindowType.Rectangular, new double[] { 1, 1, 1, 1 })]
    [InlineData(WindowType.Hann, new double[] { 0, 0.75, 0.75, 0 })]
    [InlineData(WindowType.Hamming, new double[] { 0.08, 0.77, 0.77, 0.08 })]
    [InlineData(WindowType.Blackman, new double[] { 0, 0.63, 0.63, 0 })]
    public void Create_SymmetricFourSampleWindowsMatchIndependentReferences(WindowType type, double[] expected)
    {
        WindowDefinition window = WindowFunction.Create(4, type);

        Assert.Equal(expected.Length, window.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], window.Coefficients[i], precision: 14);
        }

        Assert.Equal(WindowConvention.Symmetric, window.Convention);
    }

    [Theory]
    [InlineData(WindowType.Rectangular, new double[] { 1, 1, 1, 1 })]
    [InlineData(WindowType.Hann, new double[] { 0, 0.5, 1, 0.5 })]
    [InlineData(WindowType.Hamming, new double[] { 0.08, 0.54, 1, 0.54 })]
    [InlineData(WindowType.Blackman, new double[] { 0, 0.34, 1, 0.34 })]
    public void Create_PeriodicFourSampleWindowsMatchIndependentReferences(WindowType type, double[] expected)
    {
        WindowDefinition window = WindowFunction.Create(4, type, WindowConvention.Periodic);

        Assert.Equal(expected.Length, window.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], window.Coefficients[i], precision: 14);
        }

        Assert.Equal(WindowConvention.Periodic, window.Convention);
    }

    [Theory]
    [InlineData(WindowType.Rectangular, 1)]
    [InlineData(WindowType.Hann, 1)]
    [InlineData(WindowType.Hamming, 1)]
    [InlineData(WindowType.Blackman, 1)]
    public void Create_SingleSampleWindowHasUnitCoefficient(WindowType type, double expected)
    {
        WindowDefinition symmetric = WindowFunction.Create(1, type, WindowConvention.Symmetric);
        WindowDefinition periodic = WindowFunction.Create(1, type, WindowConvention.Periodic);

        Assert.Equal(expected, symmetric.Coefficients[0]);
        Assert.Equal(expected, periodic.Coefficients[0]);
        Assert.Equal(expected, symmetric.CoherentGain);
        Assert.Equal(expected * expected, symmetric.Energy);
    }

    [Theory]
    [InlineData(WindowType.Rectangular, new double[] { 1, 1 }, new double[] { 1, 1 })]
    [InlineData(WindowType.Hann, new double[] { 0, 0 }, new double[] { 0, 1 })]
    [InlineData(WindowType.Hamming, new double[] { 0.08, 0.08 }, new double[] { 0.08, 1 })]
    [InlineData(WindowType.Blackman, new double[] { 0, 0 }, new double[] { 0, 1 })]
    public void Create_TwoSampleWindowEdgeBehaviorMatchesSpecification(
        WindowType type,
        double[] expectedSymmetric,
        double[] expectedPeriodic)
    {
        WindowDefinition symmetric = WindowFunction.Create(2, type, WindowConvention.Symmetric);
        WindowDefinition periodic = WindowFunction.Create(2, type, WindowConvention.Periodic);

        Assert.Equal(expectedSymmetric, symmetric.Coefficients);
        for (int i = 0; i < expectedPeriodic.Length; i++)
        {
            Assert.Equal(expectedPeriodic[i], periodic.Coefficients[i], precision: 14);
        }
    }

    [Fact]
    public void Create_ReportsCoherentGainAndEnergyMetadata()
    {
        WindowDefinition hann = WindowFunction.Create(4, WindowType.Hann);

        Assert.Equal(1.5, hann.CoefficientSum, precision: 14);
        Assert.Equal(0.375, hann.CoherentGain, precision: 14);
        Assert.Equal(1.125, hann.Energy, precision: 14);
        Assert.Equal(0.28125, hann.MeanSquare, precision: 14);
    }

    [Fact]
    public void Create_CoefficientsAreImmutable()
    {
        WindowDefinition window = WindowFunction.Create(4, WindowType.Hamming);
        ImmutableArray<double> coefficients = window.Coefficients;

        Assert.Throws<NotSupportedException>(() => ((IList<double>)coefficients)[0] = 100);
        Assert.Equal(0.08, window.Coefficients[0], precision: 14);
    }

    [Fact]
    public void Apply_MultipliesSamplesWithoutMutatingSource()
    {
        double[] values = [1, 2, 3, 4];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        WindowDefinition window = WindowFunction.Create(4, WindowType.Hann);

        NumericResult<WindowApplicationResult> result = WindowFunction.Apply(input, window, new NumericContext());

        Assert.True(result.IsSuccess);
        double[] expected = [0, 1.5, 2.25, 0];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], result.Value.WindowedSeries[i], precision: 14);
        }

        Assert.Equal(new double[] { 1, 2, 3, 4 }, input.Values);
        Assert.Same(window, result.Value.Definition);
        Assert.Equal(input.Axis, result.Value.WindowedSeries.Axis);
    }

    [Fact]
    public void Apply_IsDeterministic()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([0.25, -2, 3.125, 9]);
        WindowDefinition window = WindowFunction.Create(4, WindowType.Blackman, WindowConvention.Periodic);

        NumericResult<WindowApplicationResult> first = WindowFunction.Apply(input, window, new NumericContext());
        NumericResult<WindowApplicationResult> second = WindowFunction.Apply(input, window, new NumericContext());

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.WindowedSeries.Values, second.Value.WindowedSeries.Values);
        Assert.Equal(first.Value.Definition.Coefficients, second.Value.Definition.Coefficients);
    }

    [Fact]
    public void Create_RejectsInvalidLengthAndEnumOptions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowFunction.Create(0, WindowType.Hann));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowFunction.Create(4, (WindowType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowFunction.Create(4, WindowType.Hann, (WindowConvention)99));
    }

    [Fact]
    public void Apply_RejectsMismatchedLengthAndNonFiniteInput()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3, 4]);
        WindowDefinition mismatched = WindowFunction.Create(3, WindowType.Rectangular);
        WindowDefinition hamming = WindowFunction.Create(4, WindowType.Hamming);

        NumericResult<WindowApplicationResult> mismatchResult = WindowFunction.Apply(input, mismatched, new NumericContext());
        NumericResult<WindowApplicationResult> nonFiniteResult = WindowFunction.Apply(
            SeriesFactory.CreateUniformSeries([1, double.NaN, 3, 4]),
            hamming,
            new NumericContext());

        Assert.False(mismatchResult.IsSuccess);
        Assert.Equal(WindowErrorCodes.InvalidInput, mismatchResult.ErrorCode);
        Assert.False(nonFiniteResult.IsSuccess);
        Assert.Equal(WindowErrorCodes.NonFiniteInput, nonFiniteResult.ErrorCode);
    }

    [Fact]
    public void Apply_ReportsNonzeroUnderflowExplicitly()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([0, double.Epsilon, 0, 0]);
        WindowDefinition window = WindowFunction.Create(4, WindowType.Hann, WindowConvention.Periodic);

        NumericResult<WindowApplicationResult> result = WindowFunction.Apply(input, window, new NumericContext());

        Assert.False(result.IsSuccess);
        Assert.Equal(WindowErrorCodes.NumericalFailure, result.ErrorCode);
        Assert.Contains("underflowed", result.ErrorMessage);
    }

    [Fact]
    public void Apply_EnforcesIterationBudgetAtBoundary()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2, 3, 4]);
        WindowDefinition window = WindowFunction.Create(4, WindowType.Rectangular);
        NumericContext exact = new(budget: new NumericBudget(8, 32, null));
        NumericContext under = new(budget: new NumericBudget(7, 32, null));

        Assert.True(WindowFunction.Apply(input, window, exact).IsSuccess);
        NumericResult<WindowApplicationResult> rejected = WindowFunction.Apply(input, window, under);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(WindowErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
    }

    [Fact]
    public void Apply_EnforcesMemoryBudget()
    {
        double[] values = new double[70_000];
        SampledSeries input = SeriesFactory.CreateUniformSeries(values);
        WindowDefinition window = WindowFunction.Create(values.Length, WindowType.Rectangular);
        NumericContext context = new(budget: new NumericBudget(200_000, 1, null));

        NumericResult<WindowApplicationResult> result = WindowFunction.Apply(input, window, context);

        Assert.False(result.IsSuccess);
        Assert.Equal(WindowErrorCodes.ResourceBudgetExceeded, result.ErrorCode);
    }

    [Fact]
    public void Apply_EnforcesCancellationAndTimeBudget()
    {
        SampledSeries input = SeriesFactory.CreateUniformSeries([1, 2]);
        WindowDefinition window = WindowFunction.Create(2, WindowType.Rectangular);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        NumericResult<WindowApplicationResult> cancelled = WindowFunction.Apply(
            input,
            window,
            new NumericContext(cancellationToken: cancellation.Token));
        NumericResult<WindowApplicationResult> timedOut = WindowFunction.Apply(
            input,
            window,
            new NumericContext(budget: new NumericBudget(10, 32, TimeSpan.FromTicks(1))));

        Assert.False(cancelled.IsSuccess);
        Assert.Equal(WindowErrorCodes.CancellationRequested, cancelled.ErrorCode);
        Assert.False(timedOut.IsSuccess);
        Assert.Equal(WindowErrorCodes.TimeBudgetExceeded, timedOut.ErrorCode);
    }
}
