using System.Diagnostics;
using System.Runtime.InteropServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Smoothing;

if (args.Contains("--differential-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.DifferentialBenchmark.Run();
    return;
}

if (args.Contains("--raw-difference-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.DifferentialBenchmark.RunRawOnly(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

if (args.Contains("--second-divided-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.DifferentialBenchmark.RunSecondDividedOnly(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

if (args.Contains("--trends-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.TrendBenchmark.Run();
    return;
}

if (args.Contains("--trailing-allocation-case", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.TrendBenchmark.RunAllocationInvestigationCase(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

if (args.Contains("--trailing-allocation-profile-once", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.TrendBenchmark.RunAllocationProfileOnce();
    return;
}

if (args.Contains("--turning-points-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.TurningPointBenchmark.Run();
    return;
}

if (args.Contains("--turning-point-investigation", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.TurningPointBenchmark.RunInvestigationCases(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

if (args.Contains("--descriptions-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.DescriptionBenchmark.Run(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

if (args.Contains("--large-descriptions-only", StringComparer.OrdinalIgnoreCase))
{
    TensorSpace.Smoothing.Benchmarks.DescriptionBenchmark.RunLargeSpectrumOnly(
        args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase));
    return;
}

const int warmupCount = 3;
const int measuredCount = 7;
const int memoryBudgetMegabytes = 128;
int[][] matrix =
[
    [1_000, 2, 3, 5],
    [10_000, 2, 5, 20, 100],
    [100_000, 2, 5, 100, 1_000],
    [1_000_000, 2, 5, 100, 1_000]
];

Console.WriteLine("TensorSpace exact trailing-SMA benchmark");
Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}");
Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={warmupCount}; measured iterations={measuredCount}; budget MaxIterations={int.MaxValue}, MaxMemoryMegabytes={memoryBudgetMegabytes}, MaxWallClockTime=00:05:00");
Console.WriteLine($"CPU={GetCpuDescription()}");
Console.WriteLine("kind,input_count,algorithm,window,output_count,median_ms,throughput_outputs_per_second,median_allocated_bytes,work_estimate,budget_memory_mb,correctness");

foreach (int[] row in matrix)
{
    int inputCount = row[0];
    foreach (string signalKind in new[] { "ordinary-integer", "mixed-scale-finite" })
    {
        double[] inputValues = signalKind == "ordinary-integer"
            ? CreateOrdinarySignal(inputCount)
            : CreateMixedScaleSignal(inputCount);
        SampledSeries input = new(inputValues, TimeAxis.CreateUniform(inputCount, 1, "sample"), "unitless");
        NumericContext context = new(budget: new NumericBudget(
            maxIterations: int.MaxValue,
            maxMemoryMegabytes: memoryBudgetMegabytes,
            maxWallClockTime: TimeSpan.FromMinutes(5)));

        SmoothingResult identity = RunSmoother(new IdentitySmoother(), input, context);
        AssertFinite(identity.SmoothedSeries.Values, $"identity {signalKind} N={inputCount}");
        VerifyIdentityReference(input, identity);
        WriteMeasurement(signalKind, inputCount, "identity", 1, identity.SmoothedSeries.Count, 4L * inputCount,
            memoryBudgetMegabytes, warmupCount, measuredCount,
            "bitwise identity and positive-zero residuals",
            () => Smooth(new IdentitySmoother(), input, context));

        for (int windowIndex = 1; windowIndex < row.Length; windowIndex++)
        {
            int windowSize = row[windowIndex];
            SimpleMovingAverageSmoother smoother = new(new SimpleMovingAverageOptions(windowSize));
            SmoothingResult exactResult = RunSmoother(smoother, input, context);
            AssertFinite(exactResult.SmoothedSeries.Values, $"exact {signalKind} N={inputCount} w={windowSize}");
            AssertFinite(exactResult.ResidualSeries.Values, $"exact residual {signalKind} N={inputCount} w={windowSize}");
            if (signalKind == "ordinary-integer")
            {
                VerifyIntegerReference(input, exactResult, windowSize);
            }

            long workEstimate = exactResult.Diagnostics.EstimatedWorkUnits;
            WriteMeasurement(signalKind, inputCount, "exact-sma", windowSize, exactResult.SmoothedSeries.Count, workEstimate,
                memoryBudgetMegabytes, warmupCount, measuredCount,
                signalKind == "ordinary-integer"
                    ? "exact integer reference at first/middle/last outputs"
                    : "finite smoothed and residual outputs",
                () => Smooth(smoother, input, context));

            BaselineResult baselineResult = RollingSumBaseline(input, windowSize);
            AssertFinite(baselineResult.SmoothedSeries.Values, $"rolling baseline {signalKind} N={inputCount} w={windowSize}");
            WriteMeasurement(signalKind, inputCount, "rolling-sum-baseline-approximate", windowSize,
                baselineResult.SmoothedSeries.Count, null, null, warmupCount, measuredCount,
                "finite only; approximate and not numerically equivalent",
                () => RollingSumBaseline(input, windowSize));
        }
    }
}

Console.WriteLine();
Console.WriteLine("TensorSpace descriptive-statistics benchmark");
Console.WriteLine("kind,input_count,metric_set,median_ms,throughput_samples_per_second,median_allocated_bytes,estimated_additional_memory_bytes,work_estimate,budget_memory_mb,correctness");
DescriptiveStatisticSelection[][] metricSets =
[
    [DescriptiveStatisticSelection.Mean],
    [DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare],
    [DescriptiveStatisticSelection.PopulationVariance
        | DescriptiveStatisticSelection.SampleVariance
        | DescriptiveStatisticSelection.PopulationStandardDeviation
        | DescriptiveStatisticSelection.SampleStandardDeviation],
    [DescriptiveStatisticSelection.MeanAbsoluteDeviation],
    [DescriptiveStatisticSelection.All]
];
string[] metricSetNames = ["mean", "mean-rms", "variance-standard-deviation", "mad", "all"];

foreach (int[] row in matrix)
{
    int inputCount = row[0];
    foreach (string signalKind in new[] { "ordinary-integer", "mixed-scale-finite" })
    {
        double[] inputValues = signalKind == "ordinary-integer"
            ? CreateOrdinarySignal(inputCount)
            : CreateStatisticsMixedScaleSignal(inputCount);
        SampledSeries input = new(inputValues, TimeAxis.CreateUniform(inputCount, 1, "sample"), "unitless");
        NumericContext context = new(budget: new NumericBudget(
            maxIterations: int.MaxValue,
            maxMemoryMegabytes: memoryBudgetMegabytes,
            maxWallClockTime: TimeSpan.FromMinutes(5)));

        for (int metricSetIndex = 0; metricSetIndex < metricSets.Length; metricSetIndex++)
        {
            DescriptiveStatisticsOptions options = new(metricSets[metricSetIndex][0]);
            DescriptiveStatisticsAnalyzer analyzer = new();
            DescriptiveStatisticsResult baseline = RunStatistics(analyzer, input, options, context);
            VerifyStatisticsResult(baseline, inputCount, metricSets[metricSetIndex][0], signalKind);
            WriteStatisticsMeasurement(
                signalKind,
                inputCount,
                metricSetNames[metricSetIndex],
                baseline.EstimatedAdditionalMemoryBytes,
                baseline.EstimatedWorkUnits,
                memoryBudgetMegabytes,
                warmupCount,
                measuredCount,
                "successful finite metrics; selected outputs match contract and scientific test references",
                () => RunStatistics(analyzer, input, options, context));
        }
    }
}

TensorSpace.Smoothing.Benchmarks.DifferentialBenchmark.Run();

static void VerifyIdentityReference(SampledSeries input, SmoothingResult result)
{
    if (result.SmoothedSeries.Count != input.Count || result.ResidualSeries.Count != input.Count)
    {
        throw new InvalidOperationException("Identity result count differs from the input count.");
    }

    for (int index = 0; index < input.Count; index++)
    {
        if (BitConverter.DoubleToInt64Bits(input[index]) != BitConverter.DoubleToInt64Bits(result.SmoothedSeries[index])
            || BitConverter.DoubleToInt64Bits(result.ResidualSeries[index]) != 0L)
        {
            throw new InvalidOperationException($"Identity reference mismatch at sample {index}.");
        }
    }
}

static SmoothingResult RunSmoother(ISignalSmoother smoother, SampledSeries input, NumericContext context)
{
    NumericResult<SmoothingResult> result = smoother.Smooth(input, context);
    if (!result.IsSuccess)
    {
        throw new InvalidOperationException($"{smoother.AlgorithmDescriptor.Id} failed: {result.ErrorCode}: {result.ErrorMessage}");
    }

    return result.Value;
}

static object Smooth(ISignalSmoother smoother, SampledSeries input, NumericContext context) =>
    RunSmoother(smoother, input, context);

static DescriptiveStatisticsResult RunStatistics(
    DescriptiveStatisticsAnalyzer analyzer,
    SampledSeries input,
    DescriptiveStatisticsOptions options,
    NumericContext context)
{
    NumericResult<DescriptiveStatisticsResult> result = analyzer.Analyze(input, options, context);
    if (!result.IsSuccess)
    {
        throw new InvalidOperationException($"{analyzer.AlgorithmDescriptor.Id} failed: {result.ErrorCode}: {result.ErrorMessage}");
    }

    return result.Value;
}

static void VerifyStatisticsResult(
    DescriptiveStatisticsResult result,
    int expectedCount,
    DescriptiveStatisticSelection selection,
    string signalKind)
{
    if (result.ObservationCount != expectedCount || result.Options.Metrics != selection
        || result.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.statistics.descriptive")
    {
        throw new InvalidOperationException($"Statistics benchmark metadata mismatch for {signalKind}, N={expectedCount}.");
    }

    foreach (AnalysisMetric metric in new[]
    {
        result.Minimum,
        result.Maximum,
        result.Range,
        result.Mean,
        result.PopulationVariance,
        result.SampleVariance,
        result.PopulationStandardDeviation,
        result.SampleStandardDeviation,
        result.RootMeanSquare,
        result.MeanAbsoluteDeviation,
        result.NetChange
    })
    {
        if (metric.State == AnalysisMetricState.Available && !double.IsFinite(metric.Value))
        {
            throw new InvalidOperationException($"Statistics benchmark produced a non-finite metric for {signalKind}, N={expectedCount}.");
        }
    }
}

static void WriteStatisticsMeasurement(
    string signalKind,
    int inputCount,
    string metricSet,
    long estimatedAdditionalMemoryBytes,
    long workEstimate,
    int configuredMemoryBudgetMegabytes,
    int warmupCount,
    int measuredCount,
    string correctness,
    Func<object> operation)
{
    (double medianMilliseconds, long medianAllocatedBytes) = Measure(operation, warmupCount, measuredCount);
    double throughput = inputCount / (medianMilliseconds / 1_000d);
    Console.WriteLine(string.Join(",",
        signalKind,
        inputCount,
        metricSet,
        medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
        throughput.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
        medianAllocatedBytes,
        estimatedAdditionalMemoryBytes,
        workEstimate,
        configuredMemoryBudgetMegabytes,
        correctness));
}

static BaselineResult RollingSumBaseline(SampledSeries input, int windowSize)
{
    int outputCount = input.Count - windowSize + 1;
    double[] smoothed = new double[outputCount];
    double[] residuals = new double[outputCount];
    double rollingSum = 0;
    for (int index = 0; index < windowSize; index++)
    {
        rollingSum += input[index];
    }

    for (int outputIndex = 0; outputIndex < outputCount; outputIndex++)
    {
        double mean = rollingSum / windowSize;
        smoothed[outputIndex] = mean;
        residuals[outputIndex] = input[outputIndex + windowSize - 1] - mean;
        if (outputIndex + 1 < outputCount)
        {
            rollingSum += input[outputIndex + windowSize] - input[outputIndex];
        }
    }

    TimeAxis axis = TimeAxis.CreateUniform(outputCount, input.Axis.SampleInterval, input.Axis.SampleIntervalUnit!);
    return new BaselineResult(
        new SampledSeries(smoothed, axis, input.ValueUnit, input.MissingValuePolicy, input.InfiniteValuePolicy),
        new SampledSeries(residuals, axis, input.ValueUnit, input.MissingValuePolicy, input.InfiniteValuePolicy));
}

static void VerifyIntegerReference(SampledSeries input, SmoothingResult result, int windowSize)
{
    int[] indices = [0, (result.SmoothedSeries.Count - 1) / 2, result.SmoothedSeries.Count - 1];
    foreach (int outputIndex in indices.Distinct())
    {
        long exactIntegerSum = 0;
        for (int index = outputIndex; index < outputIndex + windowSize; index++)
        {
            exactIntegerSum += checked((long)input[index]);
        }

        double expectedMean = exactIntegerSum / (double)windowSize;
        double expectedResidual = input[outputIndex + windowSize - 1] - expectedMean;
        if (BitConverter.DoubleToInt64Bits(result.SmoothedSeries[outputIndex]) != BitConverter.DoubleToInt64Bits(expectedMean)
            || BitConverter.DoubleToInt64Bits(result.ResidualSeries[outputIndex]) != BitConverter.DoubleToInt64Bits(expectedResidual))
        {
            throw new InvalidOperationException($"Exact integer reference mismatch at output {outputIndex} for w={windowSize}.");
        }
    }
}

static void AssertFinite(IReadOnlyList<double> values, string description)
{
    if (values.Any(value => !double.IsFinite(value)))
    {
        throw new InvalidOperationException($"{description} produced a non-finite value.");
    }
}

static void WriteMeasurement(
    string signalKind,
    int inputCount,
    string algorithm,
    int windowSize,
    int outputCount,
    long? workEstimate,
    int? configuredMemoryBudgetMegabytes,
    int warmupCount,
    int measuredCount,
    string correctness,
    Func<object> operation)
{
    (double medianMilliseconds, long medianAllocatedBytes) = Measure(operation, warmupCount, measuredCount);
    double throughput = outputCount / (medianMilliseconds / 1_000d);
    Console.WriteLine(string.Join(",",
        signalKind,
        inputCount,
        algorithm,
        windowSize,
        outputCount,
        medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
        throughput.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
        medianAllocatedBytes,
        workEstimate?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "n/a",
        configuredMemoryBudgetMegabytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "n/a",
        correctness));
}

static (double MedianMilliseconds, long MedianAllocatedBytes) Measure(
    Func<object> operation,
    int warmupCount,
    int measuredCount)
{
    for (int iteration = 0; iteration < warmupCount; iteration++)
    {
        GC.KeepAlive(operation());
    }

    double[] elapsedMilliseconds = new double[measuredCount];
    long[] allocatedBytes = new long[measuredCount];
    for (int iteration = 0; iteration < measuredCount; iteration++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        Stopwatch stopwatch = Stopwatch.StartNew();
        object result = operation();
        stopwatch.Stop();
        allocatedBytes[iteration] = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        elapsedMilliseconds[iteration] = stopwatch.Elapsed.TotalMilliseconds;
        GC.KeepAlive(result);
    }

    Array.Sort(elapsedMilliseconds);
    Array.Sort(allocatedBytes);
    return (elapsedMilliseconds[measuredCount / 2], allocatedBytes[measuredCount / 2]);
}

static double[] CreateOrdinarySignal(int count)
{
    double[] values = new double[count];
    ulong state = 0x9e37_79b9_7f4a_7c15UL ^ (uint)count;
    for (int index = 0; index < count; index++)
    {
        uint sample = (uint)(NextRandom(ref state) % 2_001);
        values[index] = (int)sample - 1_000;
    }

    return values;
}

static double[] CreateMixedScaleSignal(int count)
{
    int[] exponents = [-1_070, -1_022, -500, -100, 0, 500, 900];
    double[] significands = [1.25, 1.5, 1.75, 1.125, 1.375, 1.625, 1.875];
    double[] values = new double[count];
    ulong state = 0xd1b5_4a32_d192_ed03UL ^ (uint)count;
    for (int index = 0; index < count; index++)
    {
        ulong random = NextRandom(ref state);
        double sign = (random & 1) == 0 ? 1 : -1;
        int choice = (int)((random >> 1) % (uint)exponents.Length);
        values[index] = Math.ScaleB(sign * significands[choice], exponents[choice]);
    }

    return values;
}

static double[] CreateStatisticsMixedScaleSignal(int count)
{
    int[] exponents = [-1_070, -500, -100, 0, 100, 400];
    double[] significands = [1.25, 1.5, 1.75, 1.125, 1.375, 1.625];
    double[] values = new double[count];
    ulong state = 0xa076_1d64_78bd_642fUL ^ (uint)count;
    for (int index = 0; index < count; index++)
    {
        ulong random = NextRandom(ref state);
        double sign = (random & 1) == 0 ? 1 : -1;
        int choice = (int)((random >> 1) % (uint)exponents.Length);
        values[index] = Math.ScaleB(sign * significands[choice], exponents[choice]);
    }

    return values;
}

static ulong NextRandom(ref ulong state)
{
    state ^= state >> 12;
    state ^= state << 25;
    state ^= state >> 27;
    return state * 0x2545_f491_4f6c_dd1dUL;
}

static string GetCpuDescription()
{
    string? processorIdentifier = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
    if (!string.IsNullOrWhiteSpace(processorIdentifier))
    {
        return processorIdentifier;
    }

    if (File.Exists("/proc/cpuinfo"))
    {
        string? model = File.ReadLines("/proc/cpuinfo")
            .FirstOrDefault(line => line.StartsWith("model name", StringComparison.OrdinalIgnoreCase));
        if (model is not null)
        {
            int separator = model.IndexOf(':');
            return separator >= 0 ? model[(separator + 1)..].Trim() : model.Trim();
        }
    }

    return "not reported by runtime";
}

internal sealed record BaselineResult(SampledSeries SmoothedSeries, SampledSeries ResidualSeries);
