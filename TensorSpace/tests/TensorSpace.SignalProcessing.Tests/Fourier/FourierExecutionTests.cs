using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierExecutionTests
{
    private static NumericContext CreateContext(
        int maxIterations = 8_000_000,
        int maxMemoryMegabytes = 512,
        TimeSpan? maxWallClockTime = null,
        CancellationToken cancellationToken = default)
    {
        return new NumericContext(
            budget: new NumericBudget(maxIterations, maxMemoryMegabytes, maxWallClockTime),
            cancellationToken: cancellationToken);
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

    private static FourierDirection[] Directions()
    {
        return [FourierDirection.Forward, FourierDirection.Inverse];
    }

    private static NumericResult<FourierTransformResult> Run(
        FourierTransform service,
        FourierDirection direction,
        Complex[] input,
        FourierNormalization normalization,
        NumericContext context)
    {
        return direction == FourierDirection.Forward
            ? service.Forward(input, normalization, context)
            : service.Inverse(input, normalization, context);
    }

    private static void AssertFailure(NumericResult<FourierTransformResult> result, string expectedErrorCode)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.False(result.TryGetValue(out FourierTransformResult? value));
        Assert.Null(value);
    }

    private static int CountPhaseLabel(string[] observed, int count, string phase)
    {
        int matches = 0;
        for (int index = 0; index < count; index++)
        {
            if (observed[index] == phase)
            {
                matches++;
            }
        }

        return matches;
    }

    [Fact]
    public void BackendIsNotInvokedAfterArgumentRejection()
    {
        Complex[] empty = [];
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            AssertFailure(
                Run(service, direction, empty, FourierNormalization.Orthonormal, CreateContext()),
                FourierErrorCodes.EmptyInput);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void BackendIsNotInvokedAfterInvalidNormalization()
    {
        Complex[] input = FourierReference.Deterministic(4, 4);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => Run(service, direction, input, (FourierNormalization)99, CreateContext()));
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void BackendIsNotInvokedAfterNullContext()
    {
        Complex[] input = FourierReference.Deterministic(4, 4);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            Assert.Throws<ArgumentNullException>(() => Run(service, direction, input, FourierNormalization.None, null!));
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void BackendIsNotInvokedAfterWorkOnlyPreflightFailure()
    {
        // A length-1023 Bluestein transform needs 87,037 work units and 115,664 bytes; one MiB is enough memory.
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            NumericContext workTooSmall = new(budget: new NumericBudget(87_036, 1, null));
            AssertFailure(Run(service, direction, input, FourierNormalization.None, workTooSmall), FourierErrorCodes.ResourceBudgetExceeded);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void BackendIsNotInvokedAfterMemoryOnlyPreflightFailure()
    {
        // A length-65,536 radix-2 transform needs 1,441,792 work units and 2,098,176 bytes, just over two MiB.
        Complex[] input = FourierReference.Deterministic(65_536, 65_536);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            NumericContext memoryTooSmall = new(budget: new NumericBudget(2_000_000, 2, null));
            AssertFailure(Run(service, direction, input, FourierNormalization.None, memoryTooSmall), FourierErrorCodes.ResourceBudgetExceeded);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void BackendIsNotInvokedAfterNonFiniteInputRejection()
    {
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        input[5] = new Complex(double.PositiveInfinity, 0d);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            AssertFailure(Run(service, direction, input, FourierNormalization.None, CreateContext()), FourierErrorCodes.NonFiniteInput);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void InitialCancellationPreventsAnyBackendInvocation()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        NumericContext context = new(cancellationToken: cancellation.Token);
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(CountingAdapter(counter));
            AssertFailure(Run(service, direction, input, FourierNormalization.None, context), FourierErrorCodes.CancellationRequested);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void InitialDeadlineExpiryPreventsAnyBackendInvocation()
    {
        TimeSpan limit = TimeSpan.FromSeconds(1);
        Complex[] input = FourierReference.Deterministic(1023, 1023);
        foreach (FourierDirection direction in Directions())
        {
            int[] counter = [0];
            FourierTransform service = new(
                CountingAdapter(counter),
                elapsedTimeProvider: phase => phase == "initial validation" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
            AssertFailure(
                Run(service, direction, input, FourierNormalization.None, CreateContext(maxWallClockTime: limit)),
                FourierErrorCodes.TimeBudgetExceeded);
            Assert.Equal(0, counter[0]);
        }
    }

    [Fact]
    public void CancellationDuringSimulatedBackendExecutionIsObservedAtTheCompletionCheckpoint()
    {
        Complex[] input = FourierReference.Deterministic(16, 16);
        foreach (FourierDirection direction in Directions())
        {
            using CancellationTokenSource cancellation = new();
            int[] counter = [0];
            int[] observedCount = [0];
            string[] observed = new string[(3 * 16) + 4];
            FourierTransform service = new(
                SimulatedBackend(
                    _ =>
                    {
                        cancellation.Cancel();
                    },
                    counter),
                checkpointObserver: phase =>
                {
                    observed[observedCount[0]++] = phase;
                });
            NumericResult<FourierTransformResult> result = Run(
                service,
                direction,
                input,
                FourierNormalization.None,
                CreateContext(cancellationToken: cancellation.Token));
            AssertFailure(result, FourierErrorCodes.CancellationRequested);
            Assert.Equal(1, counter[0]);

            // The completion checkpoint is the last observation, so the output-normalization pass and the
            // publication checkpoint are never reached after the cancellation is observed.
            Assert.Equal((2 * 16) + 3, observedCount[0]);
            Assert.Equal("fourier backend completion", observed[observedCount[0] - 1]);
            Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "output normalization"));
            Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "result publication"));
        }
    }

    [Fact]
    public void DeadlineExpiryDuringSimulatedBackendExecutionIsObservedAtTheCompletionCheckpoint()
    {
        Complex[] input = FourierReference.Deterministic(16, 16);
        const long limitMillis = 10_000L;

        // The elapsed-time state is mutable test-local state changed inside the simulated backend, which then
        // returns normally; the operation's own completion checkpoint must reject the expired deadline.
        foreach (long offsetMillis in new long[] { 0L, 1L })
        {
            foreach (FourierDirection direction in Directions())
            {
                long[] elapsedMillis = [0L];
                int[] counter = [0];
                int[] observedCount = [0];
                string[] observed = new string[(3 * 16) + 4];
                FourierTransform service = new(
                    SimulatedBackend(
                        phase =>
                        {
                            elapsedMillis[0] = limitMillis + offsetMillis;
                        },
                        counter),
                    checkpointObserver: phase =>
                    {
                        observed[observedCount[0]++] = phase;
                    },
                    elapsedTimeProvider: phase => TimeSpan.FromMilliseconds(elapsedMillis[0]));
                NumericResult<FourierTransformResult> result = Run(
                    service,
                    direction,
                    input,
                    FourierNormalization.None,
                    CreateContext(maxWallClockTime: TimeSpan.FromMilliseconds(limitMillis)));
                AssertFailure(result, FourierErrorCodes.TimeBudgetExceeded);
                Assert.Equal(1, counter[0]);

                // elapsed is exactly the deadline (offset 0) or one millisecond past it (offset 1), and the
                // completion checkpoint is the last observation.
                Assert.Equal(limitMillis + offsetMillis, elapsedMillis[0]);
                Assert.True(elapsedMillis[0] >= limitMillis);
                Assert.Equal((2 * 16) + 3, observedCount[0]);
                Assert.Equal("fourier backend completion", observed[observedCount[0] - 1]);
                Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "output normalization"));
                Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "result publication"));
            }
        }
    }

    [Fact]
    public void CancellationAtThePublicationCheckpointSuppressesPublication()
    {
        Complex[] input = FourierReference.Deterministic(16, 16);
        foreach (FourierDirection direction in Directions())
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
            NumericResult<FourierTransformResult> result = Run(
                service,
                direction,
                input,
                FourierNormalization.None,
                CreateContext(cancellationToken: cancellation.Token));
            AssertFailure(result, FourierErrorCodes.CancellationRequested);
            Assert.Equal(1, counter[0]);
        }
    }

    [Fact]
    public void DeadlineAtThePublicationCheckpointSuppressesPublication()
    {
        Complex[] input = FourierReference.Deterministic(16, 16);
        const long limitMillis = 10_000L;

        // The elapsed state stays below the deadline for every earlier checkpoint and is set to exactly the
        // deadline (or one millisecond past it) at the publication checkpoint itself.
        foreach (long offsetMillis in new long[] { 0L, 1L })
        {
            foreach (FourierDirection direction in Directions())
            {
                long[] elapsedMillis = [0L];
                int[] counter = [0];
                int[] observedCount = [0];
                string[] observed = new string[(3 * 16) + 4];
                FourierTransform service = new(
                    CountingAdapter(counter),
                    checkpointObserver: phase =>
                    {
                        observed[observedCount[0]++] = phase;
                        if (phase == "result publication")
                        {
                            elapsedMillis[0] = limitMillis + offsetMillis;
                        }
                    },
                    elapsedTimeProvider: phase => TimeSpan.FromMilliseconds(elapsedMillis[0]));
                NumericResult<FourierTransformResult> result = Run(
                    service,
                    direction,
                    input,
                    FourierNormalization.None,
                    CreateContext(maxWallClockTime: TimeSpan.FromMilliseconds(limitMillis)));
                AssertFailure(result, FourierErrorCodes.TimeBudgetExceeded);
                Assert.Equal(1, counter[0]);
                Assert.Equal(limitMillis + offsetMillis, elapsedMillis[0]);

                // every earlier checkpoint, including the whole output-normalization pass, did run; only
                // publication is suppressed.
                Assert.Equal((3 * 16) + 4, observedCount[0]);
                Assert.Equal(16, CountPhaseLabel(observed, observedCount[0], "output normalization"));
                Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "result publication"));
                Assert.Equal("result publication", observed[observedCount[0] - 1]);
            }
        }
    }

    [Fact]
    public void SuccessfulTransformsInvokeTheBackendExactlyOnce()
    {
        foreach (int length in new int[] {   1, 4, 6, 1023  })
        {
            foreach (FourierDirection direction in Directions())
            {
                int[] counter = [0];
                FourierTransform service = new(CountingAdapter(counter));
                Complex[] input = FourierReference.Deterministic(length, length);
                Assert.True(Run(service, direction, input, FourierNormalization.Orthonormal, CreateContext()).IsSuccess);
                Assert.Equal(1, counter[0]);
            }
        }
    }

    [Fact]
    public void CheckpointObserverSeesTheDocumentedPhaseOrderingAndCounts()
    {
        foreach (FourierDirection direction in Directions())
        {
            foreach (int length in new int[] {   1, 8, 1023  })
            {
                int[] counter = [0];
                int[] observedCount = [0];
                string[] observed = new string[(3 * length) + 4];
                FourierTransform service = new(
                    CountingAdapter(counter),
                    checkpointObserver: phase =>
                    {
                        observed[observedCount[0]++] = phase;
                    });
                Complex[] input = FourierReference.Deterministic(length, length);
                NumericResult<FourierTransformResult> result = Run(
                    service,
                    direction,
                    input,
                    FourierNormalization.None,
                    CreateContext());
                Assert.True(result.IsSuccess);
                Assert.Equal(1, counter[0]);
                Assert.Equal((3 * length) + 4, observedCount[0]);
                Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "initial validation"));
                Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "input validation"));
                Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "input copy"));
                Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "fourier backend dispatch"));
                Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "fourier backend completion"));
                Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "output normalization"));
                Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "result publication"));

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
            }
        }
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
}
