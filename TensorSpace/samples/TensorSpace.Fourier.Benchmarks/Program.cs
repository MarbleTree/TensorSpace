using System.Diagnostics;
using System.Runtime.InteropServices;

const int warmupCount = 3;
const int measuredCount = 7;
const int maxIterations = int.MaxValue;
const int memoryBudgetMegabytes = 512;

if (args.Contains("--help", StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine("usage: dotnet run --project TensorSpace.Fourier.Benchmarks -c Release [--reverse-cases]");
    Console.WriteLine("       prints the T6.4 Release-mode Fourier benchmark table on stdout; the raw output");
    Console.WriteLine("       is committed as TensorSpace/scripts/t6-4-fourier-benchmark-output.txt.");
    return;
}

Console.WriteLine("TensorSpace Fourier benchmark (T6.4)");
Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}");
Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={warmupCount}; measured iterations={measuredCount}");
Console.WriteLine($"CPU={GetCpuDescription()}");
Console.WriteLine($"budget MaxIterations={maxIterations}, MaxMemoryMegabytes={memoryBudgetMegabytes}, MaxWallClockTime=00:02:00");
Console.WriteLine("The benchmark is reproducible evidence, not a CI gate: no elapsed time and no allocation");
Console.WriteLine("count is asserted by any test, and no machine-dependent timing threshold exists.");
Console.WriteLine("documented_work_estimate and documented_memory_estimate_bytes are the accepted preflight");
Console.WriteLine("estimates for that operation (logical work units; operation-owned additional-memory allowance)");
Console.WriteLine("and are reported beside, never substituted for, the measured allocation.");
Console.WriteLine("median_allocated_bytes is GC.GetAllocatedBytesForCurrentThread() around the operation: it");
Console.WriteLine("counts managed allocations on the calling thread only, so vendor per-thread temporaries");
Console.WriteLine("allocated on other threads are outside the counted scope, and the window includes the");
Console.WriteLine("closure indirection of the measured operation while the harness arrays are outside it.");
Console.WriteLine("estimate_minus_measured_difference_bytes is informational only: cumulative calling-thread");
Console.WriteLine("allocation and an operation-owned additional-memory allowance are different quantities, so");
Console.WriteLine("a negative difference does not mean the preflight estimate was exceeded.");
Console.WriteLine();

TensorSpace.Fourier.Benchmarks.FourierBenchmark.Run(args.Contains("--reverse-cases", StringComparer.OrdinalIgnoreCase),
    warmupCount, measuredCount, maxIterations, memoryBudgetMegabytes, TimeSpan.FromMinutes(2));

static string GetCpuDescription()
{
    string? processorIdentifier = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
    if (!string.IsNullOrWhiteSpace(processorIdentifier))
    {
        return processorIdentifier!;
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
