using System.Diagnostics;
using System.Runtime.InteropServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Harmonic;

namespace TensorSpace.Smoothing.Benchmarks;

internal static class TrendBenchmark
{
    private const int WarmupCount = 3;
    private const int MeasuredCount = 7;
    private const int MemoryBudgetMegabytes = 128;

    internal static void Run()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        int[][] globalCases = [[1_000], [10_000], [100_000]];
        int[][] trailingCases =
        [
            [1_000, 2, 5, 20, 100],
            [10_000, 5, 20, 100]
        ];

        Console.WriteLine("TensorSpace T5.3 global/trailing trend Release benchmark");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={GetCpuDescription()}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration={configuration}; warmups={WarmupCount}; measured iterations={MeasuredCount}; memory budget={MemoryBudgetMegabytes} MiB; time budget=00:15:00");
        Console.WriteLine("kind,input_count,operation,window,output_count,median_ms,throughput_per_second,median_allocated_bytes_per_call,work_estimate,approved_memory_estimate_bytes,numerical_validation");

        foreach (int[] globalCase in globalCases)
        {
            int observationCount = globalCase[0];
            foreach (string signalKind in new[] { "ordinary-scale", "mixed-scale" })
            {
                SampledSeries input = CreateInput(observationCount, signalKind);
                TrendAnalyzer analyzer = new();
                NumericContext context = CreateContext();
                LinearTrendResult baseline = RunGlobal(analyzer, input, context);
                VerifyGlobal(input, baseline, context);
                WriteMeasurement(
                    signalKind,
                    observationCount,
                    "global",
                    0,
                    baseline.ObservationCount,
                    baseline.EstimatedWorkUnits,
                    baseline.EstimatedAdditionalMemoryBytes,
                    () => RunGlobal(analyzer, input, context));
            }
        }

        foreach (int[] trailingCase in trailingCases)
        {
            int observationCount = trailingCase[0];
            foreach (int windowLength in trailingCase.Skip(1))
            {
                foreach (string signalKind in new[] { "ordinary-scale", "mixed-scale" })
                {
                    SampledSeries input = CreateInput(observationCount, signalKind);
                    TrailingTrendOptions options = new(windowLength);
                    TrendAnalyzer analyzer = new();
                    NumericContext context = CreateContext();
                    RollingTrendResult baseline = RunTrailing(analyzer, input, options, context);
                    VerifyTrailing(input, options, baseline, context);
                    WriteMeasurement(
                        signalKind,
                        observationCount,
                        "trailing",
                        windowLength,
                        baseline.OutputCount,
                        baseline.EstimatedWorkUnits,
                        baseline.EstimatedAdditionalMemoryBytes,
                        () => RunTrailing(analyzer, input, options, context));
                }
            }
        }
    }

    internal static void RunAllocationInvestigationCase(bool reverseCases = false)
    {
        Console.WriteLine("TensorSpace focused trailing-trend allocation investigation: N=10,000, w=100");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={GetCpuDescription()}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={WarmupCount}; measured iterations={MeasuredCount}; case_order={(reverseCases ? "reversed" : "forward")}; ordinary/mixed deterministic input seeds are count-derived");
        Console.WriteLine("kind,input_count,operation,window,output_count,median_ms,throughput_per_second,median_allocated_bytes_per_call,work_estimate,approved_memory_estimate_bytes,numerical_validation");

        string[] signalKinds = reverseCases
            ? ["mixed-scale", "ordinary-scale"]
            : ["ordinary-scale", "mixed-scale"];
        foreach (string signalKind in signalKinds)
        {
            const int observationCount = 10_000;
            const int windowLength = 100;
            SampledSeries input = CreateInput(observationCount, signalKind);
            TrailingTrendOptions options = new(windowLength);
            TrendAnalyzer analyzer = new();
            NumericContext context = CreateContext();
            RollingTrendResult baseline = RunTrailing(analyzer, input, options, context);
            VerifyTrailing(input, options, baseline, context);
            WriteMeasurement(
                signalKind,
                observationCount,
                "trailing",
                windowLength,
                baseline.OutputCount,
                baseline.EstimatedWorkUnits,
                baseline.EstimatedAdditionalMemoryBytes,
                () => RunTrailing(analyzer, input, options, context));
        }
    }

    internal static void RunAllocationProfileOnce()
    {
        const int observationCount = 10_000;
        const int windowLength = 100;
        SampledSeries input = CreateInput(observationCount, "ordinary-scale");
        TrailingTrendOptions options = new(windowLength);
        TrendAnalyzer analyzer = new();
        NumericContext context = CreateContext();
        RollingTrendResult warmup = RunTrailing(analyzer, input, options, context);
        GC.KeepAlive(warmup);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        Stopwatch stopwatch = Stopwatch.StartNew();
        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(input, options, context);
        stopwatch.Stop();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Focused trailing trend failed: {result.ErrorCode}: {result.ErrorMessage}");
        }

        VerifyTrailing(input, options, result.Value, context);
        Console.WriteLine($"Single measured trailing trend call after one warmup: N={observationCount}, w={windowLength}, outputs={result.Value.OutputCount}, elapsed_ms={stopwatch.Elapsed.TotalMilliseconds:F3}, allocated_bytes={allocatedBytes}, estimated_additional_memory_bytes={result.Value.EstimatedAdditionalMemoryBytes}, work_estimate={result.Value.EstimatedWorkUnits}; correctness=representative outputs match standalone T2 outside the measured allocation interval");
    }

    private static NumericContext CreateContext() => new(budget: new NumericBudget(
        maxIterations: int.MaxValue,
        maxMemoryMegabytes: MemoryBudgetMegabytes,
        maxWallClockTime: TimeSpan.FromMinutes(15)));

    private static SampledSeries CreateInput(int count, string signalKind)
    {
        double[] values = signalKind == "ordinary-scale"
            ? CreateOrdinaryValues(count)
            : CreateMixedScaleValues(count);
        return new SampledSeries(values, TimeAxis.CreateUniform(count, 0.25d, "s"), "unitless");
    }

    private static double[] CreateOrdinaryValues(int count)
    {
        double[] values = new double[count];
        ulong state = 0x9e37_79b9_7f4a_7c15UL ^ (uint)count;
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (int)(NextRandom(ref state) % 2_001) - 1_000;
        }

        return values;
    }

    private static double[] CreateMixedScaleValues(int count)
    {
        int[] exponents = [-8, -4, 0, 4, 8];
        double[] values = new double[count];
        ulong state = 0xd1b5_4a32_d192_ed03UL ^ (uint)count;
        for (int i = 0; i < values.Length; i++)
        {
            ulong random = NextRandom(ref state);
            double sign = (random & 1) == 0 ? 1d : -1d;
            int exponent = exponents[(int)((random >> 1) % (uint)exponents.Length)];
            double significand = 1d + ((random >> 16) & 0xffff) / 65_536d;
            values[i] = sign * Math.ScaleB(significand, exponent);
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

    private static LinearTrendResult RunGlobal(TrendAnalyzer analyzer, SampledSeries input, NumericContext context)
    {
        NumericResult<LinearTrendResult> result = analyzer.AnalyzeGlobal(input, context);
        return result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Global trend failed: {result.ErrorCode}: {result.ErrorMessage}");
    }

    private static RollingTrendResult RunTrailing(
        TrendAnalyzer analyzer,
        SampledSeries input,
        TrailingTrendOptions options,
        NumericContext context)
    {
        NumericResult<RollingTrendResult> result = analyzer.AnalyzeTrailing(input, options, context);
        return result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Trailing trend failed: {result.ErrorCode}: {result.ErrorMessage}");
    }

    private static void VerifyGlobal(SampledSeries input, LinearTrendResult result, NumericContext context)
    {
        HarmonicFitResult fit = new HarmonicRegressor().Fit(
            input,
            new HarmonicFitOptions(Array.Empty<double>(), includeLinearTrend: true),
            context).Value;
        if (result.ObservationCount != input.Count
            || result.CenteredIntercept != fit.InterceptAtCenter
            || result.RegressionSlopePerSample != fit.LinearTrendSlopePerSample
            || result.ResidualRootMeanSquare != fit.ResidualRootMeanSquare
            || result.EndpointNetChange != input[^1] - input[0]
            || !double.IsFinite(result.RegressionSlopePerInterval)
            || !result.CoefficientOfDetermination.TryGetValue(out double rSquared)
            || !double.IsFinite(rSquared))
        {
            throw new InvalidOperationException("Global trend numerical validation failed outside the timed region.");
        }
    }

    private static void VerifyTrailing(
        SampledSeries input,
        TrailingTrendOptions options,
        RollingTrendResult result,
        NumericContext context)
    {
        int[] outputs = [0, result.OutputCount / 2, result.OutputCount - 1];
        foreach (int outputIndex in outputs.Distinct())
        {
            double[] values = new double[options.WindowLength];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = input[outputIndex + i];
            }

            SampledSeries window = new(values, TimeAxis.CreateUniform(values.Length, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit!), input.ValueUnit);
            HarmonicFitResult fit = new HarmonicRegressor().Fit(
                window,
                new HarmonicFitOptions(Array.Empty<double>(), includeLinearTrend: true),
                context).Value;
            TrendWindowSummary summary = result.Windows[outputIndex];
            if (summary.OutputIndex != outputIndex
                || summary.InputEndpointIndex != outputIndex + options.WindowLength - 1
                || summary.CenteredIntercept != fit.InterceptAtCenter
                || summary.RegressionSlopePerSample != fit.LinearTrendSlopePerSample
                || summary.ResidualRootMeanSquare != fit.ResidualRootMeanSquare
                || !summary.CoefficientOfDetermination.TryGetValue(out double rSquared)
                || !double.IsFinite(rSquared))
            {
                throw new InvalidOperationException($"Trailing trend numerical validation failed outside the timed region at output {outputIndex}.");
            }
        }
    }

    private static void WriteMeasurement(
        string signalKind,
        int observationCount,
        string operation,
        int windowLength,
        int outputCount,
        long workEstimate,
        long memoryEstimate,
        Func<object> measure)
    {
        (double medianMilliseconds, long medianAllocatedBytes) = Measure(measure);
        double throughput = outputCount / (medianMilliseconds / 1_000d);
        Console.WriteLine(string.Join(",",
            signalKind,
            observationCount,
            operation,
            windowLength,
            outputCount,
            medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
            throughput.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
            medianAllocatedBytes,
            workEstimate,
            memoryEstimate,
            "successful finite metrics; representative fit outputs match standalone T2 outside timed region"));
    }

    private static (double MedianMilliseconds, long MedianAllocatedBytes) Measure(Func<object> operation)
    {
        for (int i = 0; i < WarmupCount; i++)
        {
            GC.KeepAlive(operation());
        }

        double[] elapsedMilliseconds = new double[MeasuredCount];
        long[] allocatedBytes = new long[MeasuredCount];
        for (int i = 0; i < MeasuredCount; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch stopwatch = Stopwatch.StartNew();
            object result = operation();
            stopwatch.Stop();
            allocatedBytes[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            elapsedMilliseconds[i] = stopwatch.Elapsed.TotalMilliseconds;
            GC.KeepAlive(result);
        }

        Array.Sort(elapsedMilliseconds);
        Array.Sort(allocatedBytes);
        return (elapsedMilliseconds[MeasuredCount / 2], allocatedBytes[MeasuredCount / 2]);
    }

    private static string GetCpuDescription()
    {
        string? processorIdentifier = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        return string.IsNullOrWhiteSpace(processorIdentifier) ? "not reported by runtime" : processorIdentifier;
    }
}
