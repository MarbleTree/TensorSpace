using System.Diagnostics;
using System.Runtime.InteropServices;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Analysis;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Spectral;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;

namespace TensorSpace.Smoothing.Benchmarks;

internal static class DescriptionBenchmark
{
    private const int WarmupCount = 3;
    private const int MeasuredCount = 7;
    private const int MemoryBudgetMegabytes = 512;
    private static readonly int[] Sizes = [1_000, 10_000, 100_000, 1_000_000];
    private static readonly int[] SpectrumSizes = [2_000, 10_000, 100_000, 1_000_000];

    internal static void Run(bool reverseCases = false)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        Console.WriteLine("TensorSpace T5.5 spectrum/residual description benchmarks (FFT and fitting excluded from timed calls)");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unavailable"}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration={configuration}; warmups={WarmupCount}; measured iterations={MeasuredCount}; memory budget={MemoryBudgetMegabytes} MiB; time budget=00:30:00");
        Console.WriteLine("spectrum,signal,input_observations,returned_bins,selection,bands,median_ms,bins_per_second,median_allocated_bytes,estimated_work,estimated_memory_bytes,correctness");
        RunSpectrumBenchmarks(reverseCases);
        Console.WriteLine("residual,signal,observations,selection,energy,median_ms,observations_per_second,median_allocated_bytes,estimated_work,estimated_memory_bytes,correctness");
        RunDirectResidualBenchmarks();
        RunFitAdapterBenchmarks();
    }

    internal static void RunLargeSpectrumOnly(bool reverseCases = false)
    {
        const int observationCount = 2_000_000;
        (string Signal, string Name, SpectrumMetricSelection Metrics, int BandCount)[] cases =
        [
            ("ordinary", "metadata-only", SpectrumMetricSelection.None, 0),
            ("ordinary", "dominant-only", SpectrumMetricSelection.DominantFrequency | SpectrumMetricSelection.DominantPeriod, 0),
            ("ordinary", "total-only", SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare, 0),
            ("ordinary", "centroid-only", SpectrumMetricSelection.SpectralCentroid, 0),
            ("ordinary", "relative-band-B1", SpectrumMetricSelection.RelativeBandPower, 1),
            ("ordinary", "relative-band-B8", SpectrumMetricSelection.RelativeBandPower, 8),
            ("ordinary", "all-B1", SpectrumMetricSelection.All, 1),
            ("ordinary", "all-B8", SpectrumMetricSelection.All, 8),
            ("mixed-exponent", "relative-band-B8", SpectrumMetricSelection.RelativeBandPower, 8),
            ("mixed-exponent", "all-B8", SpectrumMetricSelection.All, 8)
        ];
        if (reverseCases)
        {
            Array.Reverse(cases);
        }

        Console.WriteLine("TensorSpace T5.6 large spectral-description benchmark (FFT construction excluded from timed calls)");
        Console.WriteLine($"OS={RuntimeInformation.OSDescription}; architecture={RuntimeInformation.ProcessArchitecture}; processors={Environment.ProcessorCount}; CPU={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unavailable"}");
        Console.WriteLine($"Runtime={RuntimeInformation.FrameworkDescription}; configuration=Release; warmups={WarmupCount}; measured iterations={MeasuredCount}; input_observations={observationCount}; expected_returned_bins={observationCount / 2 + 1}; memory budget={MemoryBudgetMegabytes} MiB; case_order={(reverseCases ? "reversed" : "listed")}");
        Console.WriteLine("spectrum,signal,input_observations,returned_bins,selection,bands,median_ms,bins_per_second,median_allocated_bytes,estimated_work,estimated_memory_bytes,correctness");

        Dictionary<string, (SampledSeries Input, SpectrumResult Spectrum)> prepared = new(StringComparer.Ordinal);
        foreach (string signalKind in cases.Select(item => item.Signal).Distinct(StringComparer.Ordinal))
        {
            SampledSeries input = CreateSignal(observationCount, signalKind);
            NumericContext context = CreateContext();
            SpectrumResult spectrum = Require(new SpectralEstimator().Estimate(
                input,
                WindowFunction.Create(observationCount, WindowType.Rectangular),
                context), $"T1 estimate {signalKind} N={observationCount}");
            VerifySpectrumReference(input, spectrum, signalKind, observationCount);
            prepared.Add(signalKind, (input, spectrum));
        }

        foreach ((string signalKind, string name, SpectrumMetricSelection metrics, int bandCount) in cases)
        {
            (SampledSeries input, SpectrumResult spectrum) = prepared[signalKind];
            NumericContext context = CreateContext();
            FrequencyBand[] bands = CreateBands(spectrum.Bins[^1].Frequency, bandCount);
            SpectrumDescriptionOptions options = new(metrics, bands);
            SpectrumDescriber describer = new();
            SpectrumDescription baseline = Require(
                describer.Describe(spectrum, "unit", options, context),
                $"{name} {signalKind} N={observationCount}");
            VerifySpectrumDescription(spectrum, baseline, metrics, bands.Length);
            Measurement measurement = Measure(
                () => Require(describer.Describe(spectrum, "unit", options, context), name),
                result => VerifySpectrumDescription(spectrum, result, metrics, bands.Length));
            double throughput = spectrum.Bins.Length / (measurement.MedianMilliseconds / 1_000d);
            Console.WriteLine(string.Join(",",
                "description",
                signalKind,
                observationCount,
                spectrum.Bins.Length,
                name,
                bandCount,
                Format(measurement.MedianMilliseconds),
                Format(throughput),
                measurement.MedianAllocatedBytes,
                baseline.Diagnostics.EstimatedWorkUnits,
                baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                "independent time-domain Parseval and supplied-bin checks"));
        }
    }

    private static void RunSpectrumBenchmarks(bool reverseCases)
    {
        (string Name, SpectrumMetricSelection Metrics, int BandCount)[] selections =
        [
            ("metadata-only", SpectrumMetricSelection.None, 0),
            ("dominant-only", SpectrumMetricSelection.DominantFrequency | SpectrumMetricSelection.DominantPeriod, 0),
            ("total-only", SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare, 0),
            ("centroid-only", SpectrumMetricSelection.SpectralCentroid, 0),
            ("relative-band-B1", SpectrumMetricSelection.RelativeBandPower, 1),
            ("relative-band-B8", SpectrumMetricSelection.RelativeBandPower, 8),
            ("all-B1", SpectrumMetricSelection.All, 1),
            ("all-B8", SpectrumMetricSelection.All, 8),
        ];
        if (reverseCases)
        {
            Array.Reverse(selections);
        }

        foreach (int count in SpectrumSizes)
        {
            foreach (string signalKind in new[] { "ordinary", "mixed-exponent" })
            {
                SampledSeries input = CreateSignal(count, signalKind);
                NumericContext context = CreateContext();
                SpectrumResult spectrum = Require(new SpectralEstimator().Estimate(
                    input,
                    WindowFunction.Create(count, WindowType.Rectangular),
                    context), $"T1 estimate {signalKind} N={count}");
                VerifySpectrumReference(input, spectrum, signalKind, count);
                double finalFrequency = spectrum.Bins[^1].Frequency;

                foreach ((string name, SpectrumMetricSelection metrics, int bandCount) in selections)
                {
                    FrequencyBand[] bands = CreateBands(finalFrequency, bandCount);
                    SpectrumDescriptionOptions options = new(metrics, bands);
                    SpectrumDescriber describer = new();
                    SpectrumDescription baseline = Require(describer.Describe(spectrum, "unit", options, context), name);
                    VerifySpectrumDescription(spectrum, baseline, metrics, bands.Length);
                    Measurement measurement = Measure(
                        () => Require(describer.Describe(spectrum, "unit", options, context), name),
                        result => VerifySpectrumDescription(spectrum, result, metrics, bands.Length));
                    double throughput = spectrum.Bins.Length / (measurement.MedianMilliseconds / 1_000d);
                    Console.WriteLine(string.Join(",",
                        "description",
                        signalKind,
                        count,
                        spectrum.Bins.Length,
                        name,
                        bandCount,
                        Format(measurement.MedianMilliseconds),
                        Format(throughput),
                        measurement.MedianAllocatedBytes,
                        baseline.Diagnostics.EstimatedWorkUnits,
                        baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                        "independent time-domain Parseval and supplied-bin checks"));
                }
            }
        }
    }

    private static void RunDirectResidualBenchmarks()
    {
        (string Name, DescriptiveStatisticSelection Selection, bool IncludeEnergy)[] selections =
        [
            ("rms", DescriptiveStatisticSelection.RootMeanSquare, false),
            ("selected-statistics", DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare, false),
            ("energy-only", DescriptiveStatisticSelection.None, true),
            ("statistics-plus-energy", DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare, true),
        ];

        foreach (int count in Sizes)
        {
            foreach (string signalKind in new[] { "ordinary", "mixed-exponent" })
            {
                double[] values = CreateValues(count, signalKind);
                SampledSeries residuals = new(values, TimeAxis.CreateUniform(count, 0.25, "s"), "unit");
                NumericContext context = CreateContext();
                foreach ((string name, DescriptiveStatisticSelection selection, bool includeEnergy) in selections)
                {
                    ResidualDescriptionOptions options = new(new DescriptiveStatisticsOptions(selection), includeEnergy);
                    ResidualDescriber describer = new();
                    ResidualDescription baseline = Require(describer.Describe(residuals, options, context), name);
                    VerifyDirectResidualReference(values, baseline, selection, includeEnergy);
                    Measurement measurement = Measure(
                        () => Require(describer.Describe(residuals, options, context), name),
                        result => VerifyDirectResidualReference(values, result, selection, includeEnergy));
                    double throughput = count / (measurement.MedianMilliseconds / 1_000d);
                    Console.WriteLine(string.Join(",",
                        "direct",
                        signalKind,
                        count,
                        name,
                        includeEnergy,
                        Format(measurement.MedianMilliseconds),
                        Format(throughput),
                        measurement.MedianAllocatedBytes,
                        baseline.Diagnostics.EstimatedWorkUnits,
                        baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                        "independent direct-square and statistic checks"));
                }
            }
        }
    }

    private static void RunFitAdapterBenchmarks()
    {
        Console.WriteLine("residual,signal,observations,selection,energy,median_ms,observations_per_second,median_allocated_bytes,estimated_work,estimated_memory_bytes,correctness");
        foreach (int count in Sizes)
        {
            SampledSeries source = CreateSignal(count, "ordinary");
            NumericContext context = CreateContext();
            HarmonicFitResult fit = Require(new HarmonicRegressor().Fit(
                source,
                new HarmonicFitOptions([]),
                context), $"fit adapter setup N={count}");
            ResidualDescriptionOptions options = new(
                new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare));
            ResidualDescriber describer = new();
            ResidualDescription baseline = Require(describer.Describe(fit, options, context), $"fit RMS adapter N={count}");
            VerifyFitRms(fit, baseline);
            Measurement measurement = Measure(
                () => Require(describer.Describe(fit, options, context), $"fit RMS adapter N={count}"),
                result => VerifyFitRms(fit, result));
            Console.WriteLine(string.Join(",",
                "fit-RMS-adapter",
                "ordinary",
                count,
                "mean+authoritative-rms",
                false,
                Format(measurement.MedianMilliseconds),
                Format(count / (measurement.MedianMilliseconds / 1_000d)),
                measurement.MedianAllocatedBytes,
                baseline.Diagnostics.EstimatedWorkUnits,
                baseline.Diagnostics.EstimatedAdditionalMemoryBytes,
                "bitwise authoritative T2 RMS reuse; fit excluded"));
        }
    }

    private static SampledSeries CreateSignal(int count, string signalKind)
    {
        return new SampledSeries(
            CreateValues(count, signalKind),
            TimeAxis.CreateUniform(count, 0.25, "s"),
            "unit");
    }

    private static double[] CreateValues(int count, string signalKind)
    {
        double[] values = new double[count];
        for (int index = 0; index < count; index++)
        {
            double phase = (2 * Math.PI * index) / count;
            double ordinary = 1.5 + Math.Cos(17 * phase) + (0.25 * Math.Cos(31 * phase));
            values[index] = signalKind == "ordinary"
                ? ordinary
                : ((index & 1) == 0 ? 1e100 * ordinary : 1e-100 * ordinary);
        }

        return values;
    }

    private static FrequencyBand[] CreateBands(double finalFrequency, int count)
    {
        FrequencyBand[] bands = new FrequencyBand[count];
        for (int index = 0; index < bands.Length; index++)
        {
            bands[index] = new FrequencyBand(0, finalFrequency);
        }

        return bands;
    }

    private static NumericContext CreateContext()
    {
        return new NumericContext(budget: new NumericBudget(
            int.MaxValue,
            MemoryBudgetMegabytes,
            TimeSpan.FromMinutes(30)));
    }

    private static void VerifySpectrumReference(
        SampledSeries input,
        SpectrumResult spectrum,
        string signalKind,
        int count)
    {
        double maxMagnitude = input.Values.Max(Math.Abs);
        double normalizedSquareSum = 0;
        for (int index = 0; index < input.Count; index++)
        {
            double normalized = input[index] / maxMagnitude;
            normalizedSquareSum += normalized * normalized;
        }

        double independentMeanSquare = (normalizedSquareSum / input.Count) * maxMagnitude * maxMagnitude;
        SpectrumDescription all = Require(new SpectrumDescriber().Describe(
            spectrum,
            "unit",
            new SpectrumDescriptionOptions(SpectrumMetricSelection.All,
                [new FrequencyBand(0, spectrum.Bins[^1].Frequency)]),
            CreateContext()), $"independent spectrum reference {signalKind} N={count}");
        double actual = all.TotalWindowEnergyNormalizedMeanSquare.Value;
        if (Math.Abs(actual - independentMeanSquare) > Math.Abs(independentMeanSquare) * 2e-12)
        {
            throw new InvalidOperationException($"Parseval reference mismatch for {signalKind}, N={count}: spectrum={actual:R}, samples={independentMeanSquare:R}.");
        }

        double maxPsd = spectrum.Bins.Max(bin => bin.OneSidedPowerSpectralDensity);
        double scaledPsdSum = 0;
        double scaledFrequencySum = 0;
        int dominantIndex = 0;
        for (int index = 0; index < spectrum.Bins.Length; index++)
        {
            SpectrumBin bin = spectrum.Bins[index];
            scaledPsdSum += bin.OneSidedPowerSpectralDensity / maxPsd;
            scaledFrequencySum += (bin.OneSidedPowerSpectralDensity / maxPsd) * bin.Frequency;
            if (bin.OneSidedPowerSpectralDensity > spectrum.Bins[dominantIndex].OneSidedPowerSpectralDensity)
            {
                dominantIndex = index;
            }
        }

        double independentCentroid = scaledFrequencySum / scaledPsdSum;
        if (Math.Abs(all.SpectralCentroid.Value - independentCentroid) > Math.Max(Math.Abs(independentCentroid), 1e-300) * 2e-12
            || all.DominantBinIndex != dominantIndex)
        {
            throw new InvalidOperationException($"Supplied-bin centroid/dominant reference mismatch for {signalKind}, N={count}.");
        }
    }

    private static void VerifySpectrumDescription(
        SpectrumResult spectrum,
        SpectrumDescription description,
        SpectrumMetricSelection metrics,
        int bandCount)
    {
        if (description.Options.Metrics != metrics || description.Diagnostics.BinCount != spectrum.Bins.Length
            || description.Bands.Length != bandCount)
        {
            throw new InvalidOperationException("Spectrum description benchmark result metadata mismatch.");
        }

        if ((metrics & SpectrumMetricSelection.TotalWindowEnergyNormalizedMeanSquare) != 0
            && description.TotalWindowEnergyNormalizedMeanSquare.State != AnalysisMetricState.Available)
        {
            throw new InvalidOperationException("Selected total mean-square was not available.");
        }

        if ((metrics & SpectrumMetricSelection.DominantFrequency) != 0
            && description.DominantFrequency.State != AnalysisMetricState.Available)
        {
            throw new InvalidOperationException("Selected dominant frequency was not available.");
        }

        if ((metrics & SpectrumMetricSelection.DominantPeriod) != 0
            && description.DominantPeriod.State == AnalysisMetricState.NotRequested)
        {
            throw new InvalidOperationException("Selected dominant period was not evaluated.");
        }

        if ((metrics & SpectrumMetricSelection.SpectralCentroid) != 0
            && description.SpectralCentroid.State != AnalysisMetricState.Available)
        {
            throw new InvalidOperationException("Selected spectral centroid was not available.");
        }
    }

    private static void VerifyDirectResidualReference(
        double[] values,
        ResidualDescription description,
        DescriptiveStatisticSelection selection,
        bool includeEnergy)
    {
        double squareSum = 0;
        double sum = 0;
        for (int index = 0; index < values.Length; index++)
        {
            sum += values[index];
            squareSum += values[index] * values[index];
        }

        if (description.Statistics.Options.Metrics != selection
            || (description.Energy.State == AnalysisMetricState.Available) != includeEnergy)
        {
            throw new InvalidOperationException("Residual description benchmark selection mismatch.");
        }

        if ((selection & DescriptiveStatisticSelection.RootMeanSquare) != 0
            && Math.Abs(description.Statistics.RootMeanSquare.Value - Math.Sqrt(squareSum / values.Length))
                > Math.Sqrt(squareSum / values.Length) * 2e-12)
        {
            throw new InvalidOperationException("Residual RMS differs from independent direct-square reference.");
        }

        if ((selection & DescriptiveStatisticSelection.Mean) != 0
            && Math.Abs(description.Statistics.Mean.Value - (sum / values.Length))
                > Math.Max(Math.Abs(sum / values.Length), 1e-300) * 2e-12)
        {
            throw new InvalidOperationException("Residual mean differs from independent direct-sum reference.");
        }

        if (includeEnergy && Math.Abs(description.Energy.Value - squareSum) > Math.Abs(squareSum) * 2e-12)
        {
            throw new InvalidOperationException("Residual energy differs from independent direct-square reference.");
        }
    }

    private static void VerifyFitRms(HarmonicFitResult fit, ResidualDescription description)
    {
        if (!description.Diagnostics.IsFromHarmonicFit
            || description.Statistics.RootMeanSquare.State != AnalysisMetricState.Available
            || BitConverter.DoubleToInt64Bits(description.Statistics.RootMeanSquare.Value)
                != BitConverter.DoubleToInt64Bits(fit.ResidualRootMeanSquare))
        {
            throw new InvalidOperationException("Fit RMS adapter did not preserve the authoritative T2 RMS bits.");
        }
    }

    private static Measurement Measure<T>(Func<T> operation, Action<T> verify)
    {
        for (int index = 0; index < WarmupCount; index++)
        {
            verify(operation());
        }

        double[] elapsed = new double[MeasuredCount];
        long[] allocations = new long[MeasuredCount];
        for (int index = 0; index < MeasuredCount; index++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long allocationStart = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch stopwatch = Stopwatch.StartNew();
            T result = operation();
            stopwatch.Stop();
            allocations[index] = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
            elapsed[index] = stopwatch.Elapsed.TotalMilliseconds;
            verify(result);
        }

        return new Measurement(Median(elapsed), Median(allocations));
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

    private static string Format(double value) => value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);

    private static T Require<T>(NumericResult<T> result, string operation)
    {
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"{operation} failed: {result.ErrorCode}: {result.ErrorMessage}");
        }

        return result.Value;
    }

    private readonly record struct Measurement(double MedianMilliseconds, long MedianAllocatedBytes);
}
