using System.Diagnostics;
using System.Runtime.InteropServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis.TurningPoints;

namespace TensorSpace.Smoothing.Benchmarks;

internal static class TurningPointBenchmark
{
    private const int WarmupCount = 3;
    private const int MeasuredCount = 7;
    private const int MemoryBudgetMegabytes = 256;

    internal static void Run()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        int[] sizes = [1_000, 10_000, 100_000, 1_000_000];
        string[] patterns = ["monotone", "constant", "alternating", "repeated-plateaus", "mixed-scale"];

        Console.WriteLine("TensorSpace T5.4 observed local-extrema benchmark");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={GetCpuDescription()}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration={configuration}; warmups={WarmupCount}; measured iterations={MeasuredCount}; memory budget={MemoryBudgetMegabytes} MiB; time budget=00:15:00");
        Console.WriteLine("pattern,observations,event_count,median_ms,observations_per_second,median_allocated_bytes_per_call,preflight_work,realized_work,estimated_additional_memory_bytes,validation");

        foreach (int observationCount in sizes)
        {
            foreach (string pattern in patterns)
            {
                double[] values = CreateSignal(pattern, observationCount);
                SampledSeries input = new(values, TimeAxis.CreateUniform(observationCount, 0.25d, "s"), "unitless");
                NumericContext context = new(budget: new NumericBudget(
                    int.MaxValue,
                    MemoryBudgetMegabytes,
                    TimeSpan.FromMinutes(15)));
                LocalExtremaDetector detector = new();

                ExpectedEvent[] reference = CreateIndependentReference(values, pattern);
                NumericResult<TurningPointResult> baseline = detector.Detect(input, context);
                if (!baseline.IsSuccess)
                {
                    throw new InvalidOperationException($"Baseline detection failed for {pattern}, N={observationCount}: {baseline.ErrorCode}: {baseline.ErrorMessage}");
                }

                VerifyAgainstReference(values, baseline.Value, reference, pattern, observationCount);
                double[] elapsedMilliseconds = new double[MeasuredCount];
                long[] allocatedBytes = new long[MeasuredCount];

                for (int warmup = 0; warmup < WarmupCount; warmup++)
                {
                    NumericResult<TurningPointResult> warmupResult = detector.Detect(input, context);
                    if (!warmupResult.IsSuccess)
                    {
                        throw new InvalidOperationException($"Warm-up failed for {pattern}, N={observationCount}: {warmupResult.ErrorCode}: {warmupResult.ErrorMessage}");
                    }
                }

                for (int repetition = 0; repetition < MeasuredCount; repetition++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    long allocationStart = GC.GetAllocatedBytesForCurrentThread();
                    Stopwatch stopwatch = Stopwatch.StartNew();
                    NumericResult<TurningPointResult> measured = detector.Detect(input, context);
                    stopwatch.Stop();
                    allocatedBytes[repetition] = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                    elapsedMilliseconds[repetition] = stopwatch.Elapsed.TotalMilliseconds;
                    if (!measured.IsSuccess)
                    {
                        throw new InvalidOperationException($"Measured detection failed for {pattern}, N={observationCount}: {measured.ErrorCode}: {measured.ErrorMessage}");
                    }

                    VerifyAgainstReference(values, measured.Value, reference, pattern, observationCount);
                }

                double medianMilliseconds = Median(elapsedMilliseconds);
                double observationsPerSecond = observationCount / (medianMilliseconds / 1_000d);
                Console.WriteLine(string.Join(",",
                    pattern,
                    observationCount,
                    baseline.Value.Diagnostics.EventCount,
                    medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                    observationsPerSecond.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
                    Median(allocatedBytes),
                    baseline.Value.Diagnostics.PreflightEstimatedWorkUnits,
                    baseline.Value.Diagnostics.RealizedEstimatedWorkUnits,
                    baseline.Value.Diagnostics.EstimatedAdditionalMemoryBytes,
                    "complete reference event-sequence match"));
            }
        }
    }

    internal static void RunInvestigationCases(bool reverseCases = false)
    {
        const int observationCount = 1_000_000;
        string[] patterns = reverseCases
            ? ["constant", "monotone"]
            : ["monotone", "constant"];
        Console.WriteLine("TensorSpace focused F23 turning-point benchmark: monotone versus constant");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={GetCpuDescription()}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={WarmupCount}; measured iterations={MeasuredCount}; N={observationCount}; memory budget={MemoryBudgetMegabytes} MiB; case_order={(reverseCases ? "reversed" : "forward")}");
        Console.WriteLine("pattern,observations,event_count,median_ms,observations_per_second,median_allocated_bytes_per_call,preflight_work,realized_work,estimated_additional_memory_bytes,validation");

        foreach (string pattern in patterns)
        {
            double[] values = CreateSignal(pattern, observationCount);
            SampledSeries input = new(values, TimeAxis.CreateUniform(observationCount, 0.25d, "s"), "unitless");
            NumericContext context = new(budget: new NumericBudget(int.MaxValue, MemoryBudgetMegabytes, TimeSpan.FromMinutes(15)));
            LocalExtremaDetector detector = new();
            ExpectedEvent[] reference = [];
            NumericResult<TurningPointResult> baselineResult = detector.Detect(input, context);
            if (!baselineResult.IsSuccess)
            {
                throw new InvalidOperationException($"Baseline detection failed for {pattern}: {baselineResult.ErrorCode}: {baselineResult.ErrorMessage}");
            }

            TurningPointResult baseline = baselineResult.Value;
            VerifyAgainstReference(values, baseline, reference, pattern, observationCount);
            double[] elapsedMilliseconds = new double[MeasuredCount];
            long[] allocatedBytes = new long[MeasuredCount];
            for (int warmup = 0; warmup < WarmupCount; warmup++)
            {
                NumericResult<TurningPointResult> warmupResult = detector.Detect(input, context);
                if (!warmupResult.IsSuccess)
                {
                    throw new InvalidOperationException($"Warm-up failed for {pattern}: {warmupResult.ErrorCode}: {warmupResult.ErrorMessage}");
                }
            }

            for (int repetition = 0; repetition < MeasuredCount; repetition++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                long allocationStart = GC.GetAllocatedBytesForCurrentThread();
                Stopwatch stopwatch = Stopwatch.StartNew();
                NumericResult<TurningPointResult> result = detector.Detect(input, context);
                stopwatch.Stop();
                allocatedBytes[repetition] = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                elapsedMilliseconds[repetition] = stopwatch.Elapsed.TotalMilliseconds;
                if (!result.IsSuccess)
                {
                    throw new InvalidOperationException($"Measured detection failed for {pattern}: {result.ErrorCode}: {result.ErrorMessage}");
                }

                VerifyAgainstReference(values, result.Value, reference, pattern, observationCount);
            }

            double medianMilliseconds = Median(elapsedMilliseconds);
            Console.WriteLine(string.Join(",",
                pattern,
                observationCount,
                baseline.Diagnostics.EventCount,
                medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                (observationCount / (medianMilliseconds / 1_000d)).ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
                Median(allocatedBytes),
                baseline.Diagnostics.PreflightEstimatedWorkUnits,
                baseline.Diagnostics.RealizedEstimatedWorkUnits,
                baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                "complete reference event-sequence match"));
        }
    }

    private static double[] CreateSignal(string pattern, int count)
    {
        double[] values = new double[count];
        switch (pattern)
        {
            case "monotone":
                for (int i = 0; i < count; i++)
                {
                    values[i] = i;
                }

                break;
            case "constant":
                Array.Fill(values, 3d);
                break;
            case "alternating":
                for (int i = 0; i < count; i++)
                {
                    values[i] = (i & 1) == 0 ? 0d : 1d;
                }

                break;
            case "repeated-plateaus":
                double[] levels = [0d, 3d, 3d, 1d, 1d, 4d, 4d, 4d, 0d];
                for (int i = 0; i < count; i++)
                {
                    values[i] = levels[i % levels.Length];
                }

                break;
            case "mixed-scale":
                FillMixedScale(values);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown benchmark signal pattern.");
        }

        return values;
    }

    private static void FillMixedScale(double[] values)
    {
        int[] exponents = [-1_000, -500, -8, 0, 8, 500, 1_000];
        ulong state = 0xd1b5_4a32_d192_ed03UL ^ (uint)values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            ulong random = NextRandom(ref state);
            double sign = (random & 1) == 0 ? 1d : -1d;
            int exponent = exponents[(int)((random >> 1) % (uint)exponents.Length)];
            double significand = 1d + ((random >> 16) & 0xffff) / 65_536d;
            values[i] = sign * Math.ScaleB(significand, exponent);
        }
    }

    private static ExpectedEvent[] CreateIndependentReference(double[] values, string pattern)
    {
        if (pattern is "monotone" or "constant")
        {
            return [];
        }

        List<ExpectedEvent> expected = [];
        for (int candidate = 1; candidate < values.Length - 1; candidate++)
        {
            double value = values[candidate];
            int start = candidate;
            int end = candidate;
            while (start > 0 && values[start - 1] == value)
            {
                start--;
            }

            while (end < values.Length - 1 && values[end + 1] == value)
            {
                end++;
            }

            int representative = start + ((end - start) / 2);
            if (candidate != representative || start == 0 || end == values.Length - 1)
            {
                continue;
            }

            TurningPointKind? kind = values[start - 1] < value && value > values[end + 1]
                ? TurningPointKind.Maximum
                : values[start - 1] > value && value < values[end + 1]
                    ? TurningPointKind.Minimum
                    : null;
            if (kind.HasValue)
            {
                expected.Add(new ExpectedEvent(kind.Value, representative, values[representative], start, end, end + 1));
            }
        }

        return expected.ToArray();
    }

    private static void VerifyAgainstReference(
        double[] values,
        TurningPointResult result,
        ExpectedEvent[] expected,
        string pattern,
        int observationCount)
    {
        TurningPointDiagnostics diagnostics = result.Diagnostics;
        if (result.TurningPoints.Length != expected.Length
            || diagnostics.InputObservationCount != observationCount
            || diagnostics.EventCount != expected.Length
            || diagnostics.PreflightEstimatedWorkUnits != 4L * observationCount - 4L
            || diagnostics.RealizedEstimatedWorkUnits != 2L * observationCount + 2L * expected.Length
            || diagnostics.EstimatedAdditionalMemoryBytes != 4_096L
                + (2L * (observationCount - 2L) * diagnostics.TurningPointSizeBytes))
        {
            throw new InvalidOperationException($"Shape or diagnostics mismatch for {pattern}, N={observationCount}.");
        }

        for (int i = 0; i < expected.Length; i++)
        {
            TurningPoint actual = result.TurningPoints[i];
            ExpectedEvent reference = expected[i];
            if (actual.Kind != reference.Kind
                || actual.RepresentativeIndex != reference.RepresentativeIndex
                || actual.PlateauStartIndex != reference.PlateauStartIndex
                || actual.PlateauEndIndex != reference.PlateauEndIndex
                || BitConverter.DoubleToInt64Bits(actual.Value) != BitConverter.DoubleToInt64Bits(reference.Value)
                || actual.ConfirmationIndex != reference.ConfirmationIndex
                || actual.AvailabilityIndex != reference.ConfirmationIndex
                || (i > 0 && actual.RepresentativeIndex <= result.TurningPoints[i - 1].RepresentativeIndex)
                || BitConverter.DoubleToInt64Bits(actual.Value)
                    != BitConverter.DoubleToInt64Bits(values[actual.RepresentativeIndex]))
            {
                throw new InvalidOperationException($"Event mismatch for {pattern}, N={observationCount}, event={i}.");
            }
        }
    }

    private static double Median(double[] values)
    {
        double[] sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private static long Median(long[] values)
    {
        long[] sorted = (long[])values.Clone();
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private static ulong NextRandom(ref ulong state)
    {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return state * 0x2545_f491_4f6c_dd1dUL;
    }

    private static string GetCpuDescription()
    {
        string? processorName = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        return string.IsNullOrWhiteSpace(processorName) ? "not reported by environment" : processorName;
    }

    private readonly record struct ExpectedEvent(
        TurningPointKind Kind,
        int RepresentativeIndex,
        double Value,
        int PlateauStartIndex,
        int PlateauEndIndex,
        int ConfirmationIndex);
}
