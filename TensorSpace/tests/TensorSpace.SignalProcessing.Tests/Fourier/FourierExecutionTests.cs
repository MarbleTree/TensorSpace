using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierExecutionTests
{
    private static NumericContext CreateContext(int maxIterations = 8_000_000, int maxMemoryMegabytes = 512, TimeSpan? maxWallClockTime = null, CancellationToken cancellationToken = default)
    {
        return new NumericContext(budget: new NumericBudget(maxIterations, maxMemoryMegabytes, maxWallClockTime), cancellationToken: cancellationToken);
    }

    private static FourierBackendAdapter CountingAdapter(int[] counter)
    {
        return new FourierBackendAdapter(
            work =>
            {
                counter[0]++;
                return work;
            },
            work =>
            {
                counter[0]++;
                return work;
            });
    }

    private static FourierBackendAdapter SimulatedBackend(Action<string> observePhase, int[] counter)
    {
        return new FourierBackendAdapter(
            work =>
            {
                counter[0]++;
                observePhase("fourier backend execution");
                return work;
            },
            work =>
            {
                counter[0]++;
                observePhase("fourier backend execution");
                return work;
            });
    }

    [Fact]
    public void BackendIsNotInvokedAfterArgumentRejection()
    {
        int[] counter = [0];
        FourierTransform service = new(new FourierBackendAdapter(work => work, work => work));
        NumericResult<FourierTransformResult> result = service.Forward([], FourierNormalization.None, CreateContext());
        AssertFailure(result, FourierErrorCodes.EmptyInput);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void BackendIsNotInvokedAfterResourcePreflightFailure()
    {
        int[] counter = [0];
        FourierTransform service = new(CountingAdapter(counter));
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        NumericContext tooSmall = new(budget: new NumericBudget(1, 1, null));
        AssertFailure(service.Forward(input, FourierNormalization.None, tooSmall), FourierErrorCodes.ResourceBudgetExceeded);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void BackendIsNotInvokedAfterNonFiniteInputRejection()
    {
        int[] counter = [0];
        FourierTransform service = new(CountingAdapter(counter));
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        input[5] = new Complex(double.PositiveInfinity, 0d);
        AssertFailure(service.Forward(input, FourierNormalization.None, CreateContext()), FourierErrorCodes.NonFiniteInput);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void SuccessfulTransformsInvokeTheBackendExactlyOnce()
    {
        foreach (int length in new int[] {   1, 4, 6, 1023  })
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            Complex[] input = FourierReference.Deterministic(length, length);
            Assert.True(service.Forward(input, FourierNormalization.Orthonormal, CreateContext()).IsSuccess);
            Assert.Equal(1, counter[0]);

            int[] inverseCounter = [0];
            FourierTransform inverseService = new(CountingAdapter(inverseCounter));
            Assert.True(inverseService.Inverse(input, FourierNormalization.Orthonormal, CreateContext()).IsSuccess);
            Assert.Equal(1, inverseCounter[0]);
        }
    }

    [Fact]
    public void CancellationDuringSimulatedBackendExecutionIsObservedAtTheCompletionCheckpoint()
    {
        using CancellationTokenSource cancellation = new();
        int[] counter = [0];
        FourierBackendAdapter adapter = SimulatedBackend(
            _ =>
            {
                cancellation.Cancel();
            },
            counter);
        FourierTransform service = new(adapter);
        Complex[] input = FourierReference.Deterministic(16, 16);
        NumericResult<FourierTransformResult> result = service.Forward(input, FourierNormalization.None, CreateContext(cancellationToken: cancellation.Token));
        AssertFailure(result, FourierErrorCodes.CancellationRequested);
        Assert.Equal(1, counter[0]);
    }

    [Fact]
    public void DeadlineExpiryDuringSimulatedBackendExecutionIsObservedAtTheCompletionCheckpoint()
    {
        int[] counter = [0];
        FourierTransform service = new(
            SimulatedBackend(_ => { }, counter),
            elapsedTimeProvider: phase => phase == "fourier backend completion" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        Complex[] input = FourierReference.Deterministic(16, 16);
        NumericResult<FourierTransformResult> result = service.Forward(input, FourierNormalization.None, CreateContext(maxWallClockTime: TimeSpan.FromSeconds(1)));
        AssertFailure(result, FourierErrorCodes.TimeBudgetExceeded);
        Assert.Equal(1, counter[0]);
    }

    [Fact]
    public void CancellationAtThePublicationCheckpointSuppressesPublication()
    {
        using CancellationTokenSource cancellation = new();
        int[] counter = [0];
        FourierTransform service = new(
            CountingAdapter(counter),
            checkpointObserver: phase =>
            {
                if (phase == "result publication")
                {
                    cancellation.Cancel();
                }
            });
        Complex[] input = FourierReference.Deterministic(16, 16);
        NumericResult<FourierTransformResult> result = service.Forward(input, FourierNormalization.None, CreateContext(cancellationToken: cancellation.Token));
        AssertFailure(result, FourierErrorCodes.CancellationRequested);
        Assert.Equal(1, counter[0]);
    }

    [Fact]
    public void DeadlineAtThePublicationCheckpointSuppressesPublication()
    {
        FourierTransform service = new(
            FourierBackendAdapter.DefaultAdapter(),
            elapsedTimeProvider: phase => phase == "result publication" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        Complex[] input = FourierReference.Deterministic(16, 16);
        NumericResult<FourierTransformResult> result = service.Forward(input, FourierNormalization.None, CreateContext(maxWallClockTime: TimeSpan.FromSeconds(1)));
        AssertFailure(result, FourierErrorCodes.TimeBudgetExceeded);
    }

    [Fact]
    public void DeadlineAtTheInitialCheckpointPreventsAnyBackendInvocation()
    {
        int[] counter = [0];
        FourierTransform service = new(
            CountingAdapter(counter),
            elapsedTimeProvider: phase => phase == "initial validation" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        NumericResult<FourierTransformResult> result = service.Forward(input, FourierNormalization.None, CreateContext(maxWallClockTime: TimeSpan.FromSeconds(1)));
        AssertFailure(result, FourierErrorCodes.TimeBudgetExceeded);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void CheckpointObserverSeesTheDocumentedPhaseOrdering()
    {
        int[] counter = [0];
        string[] observed = new string[64];
        int[] observedCount = [0];
        FourierTransform service = new(
            CountingAdapter(counter),
            checkpointObserver: phase =>
            {
                observed[observedCount[0]++] = phase;
            });
        Complex[] input = FourierReference.Deterministic(8, 8);
        Assert.True(service.Forward(input, FourierNormalization.None, CreateContext()).IsSuccess);
        string[] expected =
            [
                "initial validation",
                "input validation",
                "input copy",
                "fourier backend dispatch",
                "fourier backend completion",
                "output normalization",
                "result publication",
            ];
        string[] distinct = DistinctPhaseLabels(observed, observedCount[0]);
        Assert.Equal(expected.Length, distinct.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], distinct[index]);
        }

        Assert.Equal(1, counter[0]);
    }

    // The observer fires once per checkpoint; the validation, copy and normalization passes checkpoint
    // every element, so the ordering contract is on the distinct phase labels, not the call count.
    private static string[] DistinctPhaseLabels(string[] observed, int count)
    {
        string[] labels = new string[count];
        int used = 0;
        for (int index = 0; index < count; index++)
        {
            string phase = observed[index];
            if (index == 0 || !phase.Equals(labels[used - 1]))
            {
                labels[used++] = phase;
            }
        }

        string[] distinct = new string[used];
        for (int index = 0; index < used; index++)
        {
            distinct[index] = labels[index];
        }

        return distinct;
    }

    private static void AssertFailure(NumericResult<FourierTransformResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierTransformResult? value));
        Assert.Null(value);
    }
}
