using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// Resource and execution contracts of the T6.3 operations: the checkpoint inventories, the accepted work and
// memory rows, cancellation, deadlines and atomic publication.
public sealed class FourierRealExecutionTests
{
    private static readonly string[] ForwardRealPhases =
    [
        "initial validation",
        "input validation",
        "input copy",
        "fourier backend dispatch",
        "fourier backend completion",
        "output normalization",
        "result publication",
    ];

    private static readonly string[] ReconstructionPhases =
    [
        "initial validation",
        "input validation",
        "input copy",
        "symmetry validation",
        "fourier backend dispatch",
        "fourier backend completion",
        "output normalization",
        "result publication",
    ];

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

    private static double[] SignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static Complex[] SpectrumOfLength(int length)
    {
        Complex[] spectrum = new Complex[length];
        spectrum[0] = new Complex(3.5d, 0d);
        if (length % 2 == 0)
        {
            spectrum[length / 2] = new Complex(-2.25d, 0d);
        }

        for (int bin = 1; bin <= (length - 1) / 2; bin++)
        {
            double real = (((bin % 5) - 2d) * (1d + (bin % 3))) + (0.125d * (bin % 4));
            double imaginary = (0.5d * (bin % 7)) - 1d;
            spectrum[bin] = new Complex(real, imaginary);
            spectrum[length - bin] = new Complex(real, -imaginary);
        }

        return spectrum;
    }

    // A palindromic real-valued spectrum is exactly conjugate-symmetric with zero imaginary content, so a stub
    // backend that returns its working array unchanged leaves an output that passes the imaginary-residual
    // acceptance. Facts that drive the operation with a stub backend use this spectrum so the checkpoints after
    // the backend are reached.
    private static Complex[] RealSpectrumOfLength(int length)
    {
        Complex[] spectrum = new Complex[length];
        for (int bin = 0; bin <= length / 2; bin++)
        {
            double value = (((bin % 5) - 2d) * (1d + (bin % 3))) + (0.125d * (bin % 4)) + 1d;
            spectrum[bin] = new Complex(value, 0d);
            spectrum[(length - bin) % length] = new Complex(value, 0d);
        }

        return spectrum;
    }

    [Fact]
    public void ForwardRealCheckpointsTheComplexInventory()
    {
        foreach (int length in new int[] { 1, 8, 1023 })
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
            NumericResult<FourierTransformResult> result = service.ForwardReal(
                SignalOfLength(length),
                FourierNormalization.None,
                new NumericContext(budget: new NumericBudget(8_000_000, 512, null)));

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

            string[] distinct = DistinctPhaseLabels(observed, observedCount[0]);
            Assert.Equal(ForwardRealPhases.Length, distinct.Length);
            for (int index = 0; index < ForwardRealPhases.Length; index++)
            {
                Assert.Equal(ForwardRealPhases[index], distinct[index]);
            }
        }
    }

    [Fact]
    public void ReconstructionCheckpointsTheDocumentedInventory()
    {
        foreach (int length in new int[] { 1, 7, 8, 1023 })
        {
            int[] counter = [0];
            int[] observedCount = [0];
            int symmetryChecks = (length / 2) + 1;
            string[] observed = new string[(3 * length) + symmetryChecks + 4];
            FourierRealReconstructor service = new(
                CountingAdapter(counter),
                checkpointObserver: phase =>
                {
                    observed[observedCount[0]++] = phase;
                });
            NumericResult<FourierRealReconstructionResult> result = service.Reconstruct(
                RealSpectrumOfLength(length),
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget(8_000_000, 512, null)));

            Assert.True(result.IsSuccess);
            Assert.Equal(1, counter[0]);
            Assert.Equal((3 * length) + symmetryChecks + 4, observedCount[0]);
            Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "initial validation"));
            Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "input validation"));
            Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "input copy"));
            Assert.Equal(symmetryChecks, CountPhaseLabel(observed, observedCount[0], "symmetry validation"));
            Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "fourier backend dispatch"));
            Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "fourier backend completion"));
            Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "output normalization"));
            Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "result publication"));

            string[] distinct = DistinctPhaseLabels(observed, observedCount[0]);
            Assert.Equal(ReconstructionPhases.Length, distinct.Length);
            for (int index = 0; index < ReconstructionPhases.Length; index++)
            {
                Assert.Equal(ReconstructionPhases[index], distinct[index]);
            }
        }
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

    [Fact]
    public void CancellationDuringBackendExecutionIsObservedAtTheCompletionCheckpoint()
    {
        foreach (int length in new int[] { 16, 1023 })
        {
            using CancellationTokenSource cancellation = new();
            int[] counter = [0];
            int[] observedCount = [0];
            int symmetryChecks = (length / 2) + 1;
            string[] observed = new string[(3 * length) + symmetryChecks + 4];
            FourierRealReconstructor service = new(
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
            NumericResult<FourierRealReconstructionResult> result = service.Reconstruct(
                SpectrumOfLength(length),
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget(8_000_000, 512, null), cancellationToken: cancellation.Token));

            Assert.False(result.IsSuccess);
            Assert.Equal(FourierErrorCodes.CancellationRequested, result.ErrorCode);
            Assert.Equal(1, counter[0]);

            // The output-normalization pass and the publication checkpoint are never reached.
            Assert.Equal((2 * length) + symmetryChecks + 3, observedCount[0]);
            Assert.Equal("fourier backend completion", observed[observedCount[0] - 1]);
            Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "output normalization"));
            Assert.Equal(0, CountPhaseLabel(observed, observedCount[0], "result publication"));
        }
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
    public void DeadlineAtThePublicationCheckpointSuppressesPublication()
    {
        const long limitMillis = 10_000L;
        foreach (long offsetMillis in new long[] { 0L, 1L })
        {
            long[] elapsedMillis = [0L];
            int[] counter = [0];
            int[] observedCount = [0];
            int length = 16;
            int symmetryChecks = (length / 2) + 1;
            string[] observed = new string[(3 * length) + symmetryChecks + 4];
            FourierRealReconstructor service = new(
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
            NumericResult<FourierRealReconstructionResult> result = service.Reconstruct(
                RealSpectrumOfLength(length),
                FourierNormalization.Backward,
                new NumericContext(
                    budget: new NumericBudget(8_000_000, 512, TimeSpan.FromMilliseconds(limitMillis))));

            Assert.False(result.IsSuccess);
            Assert.Equal(FourierErrorCodes.TimeBudgetExceeded, result.ErrorCode);
            Assert.Equal(1, counter[0]);
            Assert.Equal(limitMillis + offsetMillis, elapsedMillis[0]);
            Assert.Equal((3 * length) + symmetryChecks + 4, observedCount[0]);
            Assert.Equal(length, CountPhaseLabel(observed, observedCount[0], "output normalization"));
            Assert.Equal(1, CountPhaseLabel(observed, observedCount[0], "result publication"));
            Assert.Equal("result publication", observed[observedCount[0] - 1]);
        }
    }

    [Fact]
    public void CancellationAndDeadlineBeforeDispatchPreventAnyBackendCall()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        int[] counter = [0];
        FourierRealReconstructor service = new(CountingAdapter(counter));
        NumericResult<FourierRealReconstructionResult> cancelled = service.Reconstruct(
            SpectrumOfLength(16),
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 512, null), cancellationToken: cancellation.Token));
        Assert.False(cancelled.IsSuccess);
        Assert.Equal(FourierErrorCodes.CancellationRequested, cancelled.ErrorCode);
        Assert.Equal(0, counter[0]);

        FourierRealReconstructor timed = new(
            CountingAdapter(counter),
            elapsedTimeProvider: phase => phase == "initial validation" ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        NumericResult<FourierRealReconstructionResult> expired = timed.Reconstruct(
            SpectrumOfLength(16),
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 512, TimeSpan.FromSeconds(1))));
        Assert.False(expired.IsSuccess);
        Assert.Equal(FourierErrorCodes.TimeBudgetExceeded, expired.ErrorCode);
        Assert.Equal(0, counter[0]);
    }

    [Fact]
    public void ReconstructionWorkAndMemoryRowsMatchTheAcceptedEstimates()
    {
        int[] lengths = [1, 8, 1023, 65_536];
        long[] planWork = [6L, 72L, 87_037L, 1_441_792L];
        long[] planMemory = [1_056L, 1_280L, 115_664L, 2_098_176L];
        long[] reconstructionWork = [12L, 120L, 93_175L, 1_835_008L];
        long[] reconstructionMemory = [1_048L, 1_216L, 107_480L, 1_573_888L];
        for (int row = 0; row < lengths.Length; row++)
        {
            int length = lengths[row];
            FourierTransformPlan plan = FourierTransformPlan.Create(length);
            Assert.Equal(planWork[row], plan.WorkUnits);
            Assert.Equal(planMemory[row], plan.MemoryBytes);
            Assert.Equal(reconstructionWork[row], checked(plan.WorkUnits + checked(6L * (long)length)));
            Assert.Equal(reconstructionMemory[row], checked(plan.MemoryBytes - checked(8L * (long)length)));

            Complex[] spectrum = SpectrumOfLength(length);
            NumericResult<FourierRealReconstructionResult> admitted = new FourierRealReconstructor().Reconstruct(
                spectrum,
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget((int)reconstructionWork[row], 512, null)));
            Assert.True(admitted.IsSuccess);

            NumericResult<FourierRealReconstructionResult> rejected = new FourierRealReconstructor().Reconstruct(
                spectrum,
                FourierNormalization.Backward,
                new NumericContext(budget: new NumericBudget((int)(reconstructionWork[row] - 1L), 512, null)));
            Assert.False(rejected.IsSuccess);
            Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
            Assert.Contains(reconstructionWork[row].ToString(), rejected.ErrorMessage);
        }

        // The largest admissible length is checked arithmetically because no 2^29-element spectrum is
        // allocated by these facts.
        FourierTransformPlan largest = FourierTransformPlan.Create(536_870_912);
        Assert.Equal(18_790_481_920L, largest.WorkUnits);
        Assert.Equal(17_179_870_208L, largest.MemoryBytes);
        Assert.Equal(22_011_707_392L, checked(largest.WorkUnits + checked(6L * 536_870_912L)));
        Assert.Equal(12_884_902_912L, checked(largest.MemoryBytes - checked(8L * 536_870_912L)));
        Assert.Equal(1_879_048_197L, checked(3L * 536_870_912L) + (536_870_912L / 2L) + 5L);
    }

    [Fact]
    public void ReconstructionMemoryRowIsRejectedByTheBudgetBelowIt()
    {
        // A length-65,536 reconstruction owns 1,573,888 bytes: 16N of working buffer plus 8N of published
        // real values plus the 1024-byte allowance. Two MiB admits it, one MiB does not.
        Complex[] spectrum = SpectrumOfLength(65_536);
        NumericResult<FourierRealReconstructionResult> rejected = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 1, null)));
        Assert.False(rejected.IsSuccess);
        Assert.Equal(FourierErrorCodes.ResourceBudgetExceeded, rejected.ErrorCode);
        Assert.Contains("1573888", rejected.ErrorMessage);

        NumericResult<FourierRealReconstructionResult> admitted = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 2, null)));
        Assert.True(admitted.IsSuccess);
    }

    [Fact]
    public void NoIntermediatePublishedComplexInverseResultIsMaterialized()
    {
        // The reconstruction publishes real values only; the published array is half the size of the complex
        // result the equivalent Inverse call publishes.
        Complex[] spectrum = SpectrumOfLength(1023);
        FourierRealReconstructionResult reconstruction = new FourierRealReconstructor().Reconstruct(
            spectrum,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 512, null))).Value;
        FourierTransformResult inverse = new FourierTransform().Inverse(
            spectrum,
            FourierNormalization.Backward,
            new NumericContext(budget: new NumericBudget(8_000_000, 512, null))).Value;

        Assert.Equal(inverse.Length, reconstruction.Value.Length);
        Assert.Equal(FourierDirection.Inverse, reconstruction.Direction);
        Assert.Equal(FourierDirection.Inverse, inverse.Direction);
        Assert.Equal(inverse.ScaleFactor, reconstruction.ScaleFactor);
        Assert.Equal(inverse.Backend.InternalTransformLength, reconstruction.Backend.InternalTransformLength);
    }
}
