using System.Diagnostics;
using System.Runtime.InteropServices;

if (args.Contains("--help", StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine("usage: dotnet run --project TensorSpace.Fourier.NumericalDiagnostics -c Release");
    Console.WriteLine("       prints the T6.4-R2 Bluestein numerical-limitation probe on stdout; the raw output");
    Console.WriteLine("       is committed as TensorSpace/scripts/t6-4-r2-bluestein-probe-output.txt.");
    Console.WriteLine("       the probe is evidence, not a gate: a model overrun is reported and exit status stays 0;");
    Console.WriteLine("       a non-zero exit status means an execution failure (a failed NumericResult).");
    return 0;
}

Console.WriteLine("TensorSpace Fourier numerical diagnostic probe (T6.4-R2)");
Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}");
Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release");
Console.WriteLine($"CPU={GetCpuDescription()}");
Console.WriteLine("budget MaxIterations=int.MaxValue, MaxMemoryMegabytes=512, MaxWallClockTime=00:02:00");
Console.WriteLine("The probe re-measures the reported Bluestein counterexamples and exports the actual");
Console.WriteLine("binary64 input component bit patterns for independent reference evaluation.");
Console.WriteLine();

bool executionFailures = TensorSpace.Fourier.NumericalDiagnostics.BluesteinLimitationProbe.Run();
return executionFailures ? 1 : 0;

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
