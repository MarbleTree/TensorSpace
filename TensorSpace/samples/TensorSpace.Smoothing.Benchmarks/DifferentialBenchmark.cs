using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis.Differential;

namespace TensorSpace.Smoothing.Benchmarks;

internal static class DifferentialBenchmark
{
    private const int WarmupCount = 3;
    private const int MeasuredCount = 5;
    private const int MemoryBudgetMegabytes = 128;
    private const ulong SignMask = 1UL << 63;
    private const ulong FractionMask = (1UL << 52) - 1;
    private const ulong HiddenBit = 1UL << 52;
    private const ulong MaximumFiniteBits = 0x7fef_ffff_ffff_ffff;

    private static readonly int[] InputCounts = [1_000, 10_000, 100_000, 1_000_000];
    private static readonly DifferenceKind[] Kinds = Enum.GetValues<DifferenceKind>();

    internal static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("TensorSpace backward-difference benchmark");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={WarmupCount}; measured iterations={MeasuredCount}; memory budget={MemoryBudgetMegabytes} MiB");
        Console.WriteLine("kind,input_count,operation,interval,output_count,median_ms,throughput_outputs_per_second,median_allocated_bytes,estimated_additional_memory_bytes,work_estimate,correctness");

        foreach (int inputCount in InputCounts)
        {
            foreach (string signalKind in new[] { "ordinary-integer", "mixed-scale-finite" })
            {
                double[] values = signalKind == "ordinary-integer"
                    ? CreateOrdinarySignal(inputCount)
                    : CreateMixedScaleSignal(inputCount);

                foreach (DifferenceKind kind in Kinds)
                {
                    double[] intervals = kind is DifferenceKind.First or DifferenceKind.Second
                        ? [1d]
                        : [1d, 0.3d];
                    foreach (double interval in intervals)
                    {
                        SampledSeries input = new(values, TimeAxis.CreateUniform(inputCount, interval, "sample"), "unitless");
                        NumericContext context = new(budget: new NumericBudget(
                            int.MaxValue,
                            MemoryBudgetMegabytes,
                            TimeSpan.FromMinutes(10)));
                        BackwardDifferenceAnalyzer analyzer = new();
                        BenchmarkOutcome baseline = Execute(analyzer, input, context, kind);
                        VerifyOutsideTimedRegion(input, baseline, kind);
                        (double medianMilliseconds, long medianAllocatedBytes) = Measure(
                            () => Execute(analyzer, input, context, kind),
                            WarmupCount,
                            MeasuredCount);
                        double throughput = baseline.Series.Count / (medianMilliseconds / 1_000d);
                        Console.WriteLine(string.Join(",",
                            signalKind,
                            inputCount,
                            KindName(kind),
                            interval.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                            baseline.Series.Count,
                            medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                            throughput.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
                            medianAllocatedBytes,
                            baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                            baseline.Diagnostics.EstimatedWorkUnits,
                            "finite shape/metadata and exact BigInteger first-middle-last reference"));
                    }
                }
            }
        }
    }

    internal static void RunSecondDividedOnly(bool reverseCases)
    {
        const int focusedWarmups = 3;
        const int focusedMeasurements = 7;
        (int Count, string Signal, double Interval)[] cases =
        [
            (100_000, "ordinary-integer", 1d),
            (100_000, "ordinary-integer", 0.3d),
            (100_000, "mixed-scale-finite", 1d),
            (100_000, "mixed-scale-finite", 0.3d),
            (1_000_000, "ordinary-integer", 1d),
            (1_000_000, "ordinary-integer", 0.3d),
            (1_000_000, "mixed-scale-finite", 1d),
            (1_000_000, "mixed-scale-finite", 0.3d)
        ];
        if (reverseCases)
        {
            Array.Reverse(cases);
        }

        Console.WriteLine("TensorSpace focused second-divided-difference Release benchmark");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "not reported"}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={focusedWarmups}; measured iterations={focusedMeasurements}; seed=existing deterministic count-derived seeds; case_order={(reverseCases ? "reversed" : "forward")}; input_counts=100000,1000000; operation=second-divided");
        Console.WriteLine("signal,input_count,interval,output_count,median_ms,throughput_outputs_per_second,median_allocated_bytes,estimated_additional_memory_bytes,work_estimate,correctness");

        foreach ((int count, string signal, double interval) in cases)
        {
            double[] values = signal == "ordinary-integer"
                ? CreateOrdinarySignal(count)
                : CreateMixedScaleSignal(count);
            SampledSeries input = new(values, TimeAxis.CreateUniform(count, interval, "sample"), "unitless");
            NumericContext context = new(budget: new NumericBudget(int.MaxValue, MemoryBudgetMegabytes, TimeSpan.FromMinutes(10)));
            BackwardDifferenceAnalyzer analyzer = new();
            BenchmarkOutcome baseline = Execute(analyzer, input, context, DifferenceKind.SecondDivided);
            VerifyOutsideTimedRegion(input, baseline, DifferenceKind.SecondDivided);
            (double medianMilliseconds, long medianAllocatedBytes) = Measure(
                () => Execute(analyzer, input, context, DifferenceKind.SecondDivided),
                focusedWarmups,
                focusedMeasurements);
            Console.WriteLine(string.Join(",",
                signal,
                count,
                interval.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                baseline.Series.Count,
                medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                (baseline.Series.Count / (medianMilliseconds / 1_000d)).ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
                medianAllocatedBytes,
                baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                baseline.Diagnostics.EstimatedWorkUnits,
                "finite shape/metadata and exact BigInteger first-middle-last reference"));
        }
    }

    internal static void RunRawOnly(bool reverseCases)
    {
        const int focusedWarmups = 3;
        const int focusedMeasurements = 7;
        (int Count, string Signal, DifferenceKind Kind)[] cases =
        [
            (100_000, "ordinary-integer", DifferenceKind.First),
            (100_000, "ordinary-integer", DifferenceKind.Second),
            (100_000, "mixed-scale-finite", DifferenceKind.First),
            (100_000, "mixed-scale-finite", DifferenceKind.Second),
            (1_000_000, "ordinary-integer", DifferenceKind.First),
            (1_000_000, "ordinary-integer", DifferenceKind.Second),
            (1_000_000, "mixed-scale-finite", DifferenceKind.First),
            (1_000_000, "mixed-scale-finite", DifferenceKind.Second)
        ];
        if (reverseCases)
        {
            Array.Reverse(cases);
        }

        Console.WriteLine("TensorSpace focused raw-difference Release benchmark");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "not reported"}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={focusedWarmups}; measured iterations={focusedMeasurements}; case_order={(reverseCases ? "reversed" : "forward")}; input_counts=100000,1000000; operations=first,second raw differences");
        Console.WriteLine("signal,input_count,operation,output_count,median_ms,throughput_outputs_per_second,median_allocated_bytes,estimated_additional_memory_bytes,work_estimate,correctness");

        foreach ((int count, string signal, DifferenceKind kind) in cases)
        {
            double[] values = signal == "ordinary-integer"
                ? CreateOrdinarySignal(count)
                : CreateMixedScaleSignal(count);
            SampledSeries input = new(values, TimeAxis.CreateUniform(count, 1d, "sample"), "unitless");
            NumericContext context = new(budget: new NumericBudget(int.MaxValue, MemoryBudgetMegabytes, TimeSpan.FromMinutes(10)));
            BackwardDifferenceAnalyzer analyzer = new();
            BenchmarkOutcome baseline = Execute(analyzer, input, context, kind);
            VerifyOutsideTimedRegion(input, baseline, kind);
            (double medianMilliseconds, long medianAllocatedBytes) = Measure(
                () => Execute(analyzer, input, context, kind),
                focusedWarmups,
                focusedMeasurements);

            Console.WriteLine(string.Join(",",
                signal,
                count,
                KindName(kind),
                baseline.Series.Count,
                medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
                (baseline.Series.Count / (medianMilliseconds / 1_000d)).ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
                medianAllocatedBytes,
                baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                baseline.Diagnostics.EstimatedWorkUnits,
                "finite shape/metadata and exact BigInteger first-middle/last reference"));
        }
    }

    private static BenchmarkOutcome Execute(
        BackwardDifferenceAnalyzer analyzer,
        SampledSeries input,
        NumericContext context,
        DifferenceKind kind)
    {
        return kind switch
        {
            DifferenceKind.First => Capture(Require(analyzer.FirstDifference(input, context))),
            DifferenceKind.FirstDivided => Capture(Require(analyzer.FirstDividedDifference(input, context))),
            DifferenceKind.Second => Capture(Require(analyzer.SecondDifference(input, context))),
            DifferenceKind.SecondDivided => Capture(Require(analyzer.SecondDividedDifference(input, context))),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private static BenchmarkOutcome Capture(FirstDifferenceResult result) => new(result.Series, result.Diagnostics);

    private static BenchmarkOutcome Capture(FirstDividedDifferenceResult result) => new(result.Series, result.Diagnostics);

    private static BenchmarkOutcome Capture(SecondDifferenceResult result) => new(result.Series, result.Diagnostics);

    private static BenchmarkOutcome Capture(SecondDividedDifferenceResult result) => new(result.Series, result.Diagnostics);

    private static T Require<T>(NumericResult<T> result)
    {
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Differential benchmark failed: {result.ErrorCode}: {result.ErrorMessage}");
        }

        return result.Value;
    }

    private static void VerifyOutsideTimedRegion(SampledSeries input, BenchmarkOutcome outcome, DifferenceKind kind)
    {
        int order = kind is DifferenceKind.First or DifferenceKind.FirstDivided ? 1 : 2;
        int expectedCount = input.Count - order;
        if (outcome.Series.Count != expectedCount || outcome.Diagnostics.OutputSampleCount != expectedCount
            || outcome.Diagnostics.Order != order || !outcome.Diagnostics.IsCausal)
        {
            throw new InvalidOperationException($"Differential benchmark shape/diagnostics mismatch for {KindName(kind)}.");
        }

        int[] sampleIndices = [0, expectedCount / 2, expectedCount - 1];
        BigInteger intervalUnits = ToUnits(input.Axis.SampleInterval);
        bool divided = kind is DifferenceKind.FirstDivided or DifferenceKind.SecondDivided;
        BigInteger denominator = !divided
            ? BigInteger.One
            : order == 1 ? intervalUnits : intervalUnits * intervalUnits;
        int binaryExponent = !divided ? -1_074 : order == 1 ? 0 : 1_074;
        foreach (int outputIndex in sampleIndices.Distinct())
        {
            BigInteger exactNumerator = order == 1
                ? ToUnits(input[outputIndex + 1]) - ToUnits(input[outputIndex])
                : ToUnits(input[outputIndex + 2]) - (2 * ToUnits(input[outputIndex + 1])) + ToUnits(input[outputIndex]);
            long? expectedBits = RoundRational(exactNumerator, denominator, binaryExponent);
            if (!expectedBits.HasValue
                || BitConverter.DoubleToInt64Bits(outcome.Series[outputIndex]) != expectedBits.Value)
            {
                throw new InvalidOperationException($"Independent exact reference mismatch for {KindName(kind)} at output {outputIndex}.");
            }
        }

        if (outcome.Series.Values.Any(value => !double.IsFinite(value)))
        {
            throw new InvalidOperationException($"Differential benchmark produced a non-finite value for {KindName(kind)}.");
        }
    }

    private static (double MedianMilliseconds, long MedianAllocatedBytes) Measure(
        Func<BenchmarkOutcome> operation,
        int warmupCount,
        int measuredCount)
    {
        for (int i = 0; i < warmupCount; i++)
        {
            GC.KeepAlive(operation());
        }

        double[] elapsed = new double[measuredCount];
        long[] allocations = new long[measuredCount];
        for (int i = 0; i < measuredCount; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long allocationStart = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch stopwatch = Stopwatch.StartNew();
            BenchmarkOutcome result = operation();
            stopwatch.Stop();
            allocations[i] = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
            elapsed[i] = stopwatch.Elapsed.TotalMilliseconds;
            GC.KeepAlive(result);
        }

        Array.Sort(elapsed);
        Array.Sort(allocations);
        return (elapsed[measuredCount / 2], allocations[measuredCount / 2]);
    }

    private static double[] CreateOrdinarySignal(int count)
    {
        double[] values = new double[count];
        ulong state = 0x9e37_79b9_7f4a_7c15UL ^ (uint)count;
        for (int i = 0; i < count; i++)
        {
            values[i] = (int)(NextRandom(ref state) % 2_001) - 1_000;
        }

        return values;
    }

    private static double[] CreateMixedScaleSignal(int count)
    {
        int[] exponents = [-1_070, -500, -100, 0, 100, 400, 900];
        double[] significands = [1.25, 1.5, 1.75, 1.125, 1.375, 1.625, 1.875];
        double[] values = new double[count];
        ulong state = 0xd1b5_4a32_d192_ed03UL ^ (uint)count;
        for (int i = 0; i < count; i++)
        {
            ulong random = NextRandom(ref state);
            double sign = (random & 1) == 0 ? 1d : -1d;
            int choice = (int)((random >> 1) % (uint)exponents.Length);
            values[i] = Math.ScaleB(sign * significands[choice], exponents[choice]);
        }

        return values;
    }

    private static ulong NextRandom(ref ulong state)
    {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return state * 0x2545_f491_4f6c_dd1dUL;
    }

    private static BigInteger ToUnits(double value)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & FractionMask;
        int shift = 0;
        if (exponent != 0)
        {
            significand |= HiddenBit;
            shift = exponent - 1;
        }

        BigInteger units = (BigInteger)significand << shift;
        return (bits & SignMask) == 0 ? units : -units;
    }

    private static long? RoundRational(BigInteger numerator, BigInteger denominator, int binaryExponent)
    {
        if (numerator.IsZero)
        {
            return 0L;
        }

        bool negative = numerator.Sign < 0;
        BigInteger magnitude = BigInteger.Abs(numerator);
        int unitExponent = binaryExponent + 1_074;
        if (unitExponent >= 0)
        {
            magnitude <<= unitExponent;
        }
        else
        {
            denominator <<= -unitExponent;
        }

        ulong lower = FindFloor(magnitude, denominator);
        ulong rounded;
        if (lower == MaximumFiniteBits)
        {
            BigInteger overflowUpperUnits = BigInteger.One << 2_098;
            BigInteger midpoint = (ToUnits(BitConverter.Int64BitsToDouble(unchecked((long)lower))) + overflowUpperUnits) * denominator;
            if ((magnitude << 1) >= midpoint)
            {
                return null;
            }

            rounded = lower;
        }
        else
        {
            BigInteger midpoint = (UnitsFromBits(lower) + UnitsFromBits(lower + 1)) * denominator;
            int comparison = (magnitude << 1).CompareTo(midpoint);
            rounded = comparison > 0 || (comparison == 0 && (lower & 1) != 0)
                ? lower + 1
                : lower;
        }

        if (negative)
        {
            rounded |= SignMask;
        }

        return unchecked((long)rounded);
    }

    private static ulong FindFloor(BigInteger numerator, BigInteger denominator)
    {
        ulong lower = 0;
        ulong upper = MaximumFiniteBits;
        while (lower < upper)
        {
            ulong distance = upper - lower;
            ulong candidate = lower + (distance / 2) + (distance & 1);
            if (UnitsFromBits(candidate) * denominator <= numerator)
            {
                lower = candidate;
            }
            else
            {
                upper = candidate - 1;
            }
        }

        return lower;
    }

    private static BigInteger UnitsFromBits(ulong bits)
    {
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = bits & FractionMask;
        int shift = 0;
        if (exponent != 0)
        {
            significand |= HiddenBit;
            shift = exponent - 1;
        }

        return (BigInteger)significand << shift;
    }

    private static string KindName(DifferenceKind kind) => kind switch
    {
        DifferenceKind.First => "first-raw",
        DifferenceKind.FirstDivided => "first-divided",
        DifferenceKind.Second => "second-raw",
        DifferenceKind.SecondDivided => "second-divided",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private enum DifferenceKind
    {
        First,
        FirstDivided,
        Second,
        SecondDivided
    }

    private sealed record BenchmarkOutcome(SampledSeries Series, DifferentialDiagnostics Diagnostics);
}
