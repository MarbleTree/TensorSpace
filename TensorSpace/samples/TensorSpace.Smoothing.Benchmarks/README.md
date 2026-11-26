# Trailing-SMA benchmark harness

This standalone Release console benchmark uses the existing public identity, trailing-SMA, descriptive-statistics, and backward-difference APIs. It compares exact SMA with a simple floating-point rolling-sum baseline for performance context only; the baseline is approximate and is not treated as numerically equivalent. A `--differential-only` command-line option runs the focused difference matrix without the existing SMA/statistics cases. No benchmark or production package dependency is added.

The deterministic matrix is:

| Input count | Windows |
|---:|---|
| 1,000 | 2, 3, 5 |
| 10,000 | 2, 5, 20, 100 |
| 100,000 | 2, 5, 100, 1,000 |
| 1,000,000 | 2, 5, 100, 1,000 |

Each input count runs an ordinary integer-valued signal and a mixed-scale finite signal. Identity is measured once per count and signal. Every exact-SMA ordinary-signal result is checked against an independent `long` integer-window sum at first, middle, and last output indices; these bounded integer sums are exactly representable in binary64 before correctly rounded division. Mixed-scale outputs and residuals are checked for finiteness. All paths check shape and report correctness status. Resource budgets are explicitly set to `int.MaxValue` work units, 128 MiB estimated additional memory, and five minutes per operation.

The harness performs 3 warm-ups and 7 measured iterations. It reports the median elapsed milliseconds, output throughput, and median bytes allocated on the current thread. Garbage collection is requested between measured iterations but excluded from the operation timing/allocation scope. The measurement includes public API validation, diagnostics, output allocation, and immutable `SampledSeries` copies; it excludes input generation/storage and process-wide/GC overhead. It reports OS, architecture, processor count, available CPU identifier, runtime, and Release configuration. The explicit work/memory budget columns apply to identity and exact SMA; the floating baseline has no budget mechanism and reports `n/a`. Run `dotnet --version` separately to record the SDK version.

Run the complete matrix from the repository root:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release
```

```bash
dotnet run --project TensorSpace/samples/TensorSpace.Smoothing.Benchmarks/TensorSpace.Smoothing.Benchmarks.csproj -c Release
```

There are no arbitrary performance pass/fail thresholds. Compare results only with matching measurement scope and environment; the T4.2 figures in `docs/T4-NUMERICAL-SPEC.md` used sinusoid mixtures and are historical machine-specific measurements.

The differential-only matrix uses ordinary integer and mixed-scale finite data at all four input counts. It times all four operations with three warm-ups and five measured iterations; divided operations use both a power-of-two interval (`h=1`) and non-power-of-two interval (`h=0.3`). It validates output shape/causal diagnostics/finiteness and exact first/middle/last values against a test-harness-only BigInteger rational reference outside the timed region. The report includes estimated operation-owned memory and cumulative per-thread allocation; cumulative allocation is not peak-live memory. Run from the repository root with:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release -- --differential-only
```

The T5.3 trend matrix has a separate `--trends-only` mode. It measures global trends at N=1,000, 10,000 and 100,000, and trailing trends at (N,w)=(1,000,2/5/20/100) and (10,000,5/20/100), for both deterministic ordinary-scale and mixed-scale finite signals. Each case uses three warm-ups and seven measurements and reports median time, observation/window throughput, median per-call managed allocation, logical work and the approved additional-memory estimate. Global and representative first/middle/last rolling-window outputs are cross-checked against the public T2 fit outside the timed region. The benchmark reports measurements only; it has no performance threshold. Run from the repository root with:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release -- --trends-only
```

T5.4 observed local extrema have a separate `--turning-points-only` mode. The deterministic matrix covers N=1,000, 10,000, 100,000, and 1,000,000 with monotone, constant, alternating (maximum event density), repeated-plateau, and mixed-exponent finite signals. Each case uses three warm-ups and seven timed calls and reports median elapsed time, observations/second, cumulative per-call managed allocation, preflight and realized logical work, and the source-estimated additional-memory budget. A candidate-enumeration reference checks complete event sequences outside the timed region. The benchmark's expected/reference allocations are harness-owned and excluded from per-call detector allocation measurements; reported managed allocation is cumulative allocation, not peak-live memory. It reports environment/runtime/configuration and CPU metadata and imposes no performance threshold. Run from the repository root with:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release -- --turning-points-only
```

T5.5 spectrum/residual description benchmarks run separately from FFT construction and T2 fitting with `--descriptions-only`. The Release matrix uses 2,000, 10,000, 100,000, and 1,000,000 input observations (1,001 through 500,001 returned bins), ordinary and mixed-exponent PSD/residual inputs, metadata-only, dominant-only, total-only, centroid-only, relative-band B1/B8, and all-metric B1/B8 requests. Direct residual cases include RMS, selected statistics, energy-only, and statistics-plus-energy; the fit RMS adapter is measured separately after its fit has been prepared. Each case uses 3 warmups and 7 measured repetitions. Test-side Parseval/direct-square/exact supplied-bin references run outside the timed interval. The matrix reports median elapsed time, throughput, cumulative managed allocations, estimated work and memory. Cumulative allocation is not peak-live memory; no speed threshold or approximate numerical mode is used.

Recorded environment: Windows 10.0.26300 x64, 16 processors, Intel64 Family 6 Model 186, .NET runtime 10.0.15, Release; 3 warm-ups and 7 measurements. The full size matrix is 1,001, 5,001, 50,001, and 500,001 returned bins for spectral cases, and N=1,000 through 1,000,000 for residuals. Below are the N=1,000,000 / K=500,001 results from a complete run. Throughput is bins/second for spectra and observations/second for residuals. Timing variation between ordinary and mixed-exponent inputs (and runs) is reported, not interpreted as a numerical mode or speed guarantee.

| Spectrum selection | Median ms ordinary/mixed | Throughput bins/s ordinary/mixed | Cumulative bytes/call | Work | Estimated memory bytes |
|---|---:|---:|---:|---:|---:|
| Metadata-only | 39.041 / 12.429 | 12,807,173 / 40,227,607 | 1,072 | 500,005 | 6,236 |
| Dominant-only | 62.548 / 22.959 | 7,993,851 / 21,778,090 | 1,072 | 1,000,006 | 6,236 |
| Total-only | 142.040 / 41.583 | 3,520,142 / 12,024,082 | 1,400 | 1,000,006 | 6,556 |
| Centroid-only | 155.107 / 47.940 | 3,223,598 / 10,429,768 | 1,960 | 1,000,006 | 7,092 |
| Relative band B1 | 226.396 / 71.302 | 2,208,527 / 7,012,391 | 1,848 | 1,500,009 | 6,940 |
| Relative band B8 | 931.886 / 274.006 | 536,547 / 1,824,781 | 2,296 | 5,000,030 | 7,388 |
| All metrics B1 | 97.493 / 98.112 | 5,128,568 / 5,096,216 | 2,408 | 2,500,011 | 7,476 |
| All metrics B8 | 298.991 / 302.653 | 1,672,296 / 1,652,060 | 2,856 | 6,000,032 | 7,924 |

The B1/B8 work and timing comparison makes the O(BK) band term visible. Direct residual results:

| Residual selection | Median ms ordinary/mixed | Throughput observations/s ordinary/mixed | Cumulative bytes/call | Work | Estimated memory bytes |
|---|---:|---:|---:|---:|---:|
| RMS | 50.285 / 50.533 | 19,886,607 / 19,789,088 | 3,056 | 2,000,003 | 6,618 |
| Selected statistics | 87.921 / 90.004 | 11,373,782 / 11,110,580 | 3,384 | 2,000,003 | 7,162 |
| Energy-only | 48.485 / 49.866 | 20,625,063 / 20,053,744 | 2,496 | 2,000,004 | 6,898 |
| Statistics plus energy | 118.297 / 120.398 | 8,453,293 / 8,305,765 | 3,944 | 3,000,004 | 8,514 |

The fit-RMS adapter, measured separately with fitting excluded, took 80.688 ms (12,393,401 observations/s; 2,712 B cumulative allocation; 2,000,004 estimated work; 6,362 estimated memory bytes). No benchmark size was impractical. Input/FFT/fit setup, correctness checks and independent expected references are excluded from timed description calls. All allocation measurements are cumulative managed allocations, not peak-live memory; resource formulas are estimates, not process caps or universal allocation guarantees.

**F30 — timing variability carried to T5.6:** for the ordinary-scale K=500,001 case, relative-only B8 measured 931.886 ms while All metrics B8 measured 298.991 ms. No cause has been established. T5.6 should investigate with matched Release conditions, varied case ordering, sufficient warmup and reproducible repetitions; record SDK/runtime, environment, medians, allocations and independent correctness. Do not attribute this difference to JIT, host load, thermal state or numerical implementation without evidence.

**F31 — larger returned-bin benchmark carried to T5.6:** this T5.5 matrix reached K=500,001 returned one-sided bins from N=1,000,000 input observations. Where practical, target approximately K=1,000,000 returned bins in T5.6 (about N=2,000,000 for even-length real input, since K=N/2+1). Keep N (input observations) distinct from K (returned bins), and document any practical size, runtime or resource limitation. Preserve the exact arithmetic, resource formulas and cancellation/time contracts; no approximate mode or speed threshold is authorized.
