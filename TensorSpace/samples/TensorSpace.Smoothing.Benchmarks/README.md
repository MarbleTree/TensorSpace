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

F14's raw divisor-one converter comparison uses `--raw-difference-only`: N=100,000/1,000,000, ordinary/mixed deterministic input, first/second raw differences, 3 warm-ups/7 measurements, and exact BigInteger first/middle/last checks outside timing. `--reverse-cases` reverses the cases for sensitivity. Before/after medians, identical allocations/work/memory diagnostics, and the exact literal fixture coverage are recorded in `docs/T5.6-VALIDATION-AND-HARDENING.md`.

F12's focused second-divided-difference comparison uses `--second-divided-only`, deterministic ordinary/mixed-scale inputs, N=100,000 and 1,000,000, h=1 and 0.3, three warmups, seven measured repetitions, and an independent BigInteger first/middle/last correctness check outside timing. `--reverse-cases` reverses the case order for sensitivity checks. The output separates N, K=N-2, cumulative allocation, estimated operation memory, and work. No peak-live memory is inferred.

F31's large description selection mode uses `--large-descriptions-only`: N=2,000,000 and K=1,000,001 for even-length one-sided spectra. It measures metadata-only, dominant-only, total-only, centroid-only, relative-band B1/B8, and all-metric B1/B8 on ordinary data, plus relative-band/all-metric B8 on mixed-exponent data. T1 FFT construction is performed once per signal before the description calls and is excluded from description timing. Independent Parseval and supplied-bin checks run outside timing. Add `--reverse-cases` to reverse selections for a second order. The ordinary `--descriptions-only --reverse-cases` mode likewise varies F30 case order. Runtime and resource practicality are reported rather than enforced as a threshold.

The T5.3 trend matrix has a separate `--trends-only` mode. It measures global trends at N=1,000, 10,000 and 100,000, and trailing trends at (N,w)=(1,000,2/5/20/100) and (10,000,5/20/100), for both deterministic ordinary-scale and mixed-scale finite signals. Each case uses three warm-ups and seven measurements and reports median time, observation/window throughput, median per-call managed allocation, logical work and the approved additional-memory estimate. Global and representative first/middle/last rolling-window outputs are cross-checked against the public T2 fit outside the timed region. The benchmark reports measurements only; it has no performance threshold. Run from the repository root with:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release -- --trends-only
```

For focused allocation profiling without unrelated trend cases, use `--trailing-allocation-case` (N=10,000, w=100; ordinary and mixed-scale). It uses the same three warmups/seven measurements and independent representative-window T2 checks. `--reverse-cases` reverses ordinary/mixed order for sensitivity checks. Managed allocations per call are cumulative allocation observations; they must not be equated with the operation-owned estimated-memory formula or measured peak-live memory. T5.6 matched baseline/candidate measurements and sampled stack evidence are recorded in `docs/T5.6-VALIDATION-AND-HARDENING.md`.

For allocation-stack profiling of a single operation without benchmark-loop amplification, use `--trailing-allocation-profile-once` (ordinary N=10,000, w=100). It performs one warmup, measures one operation, and reports elapsed time and the call's cumulative managed allocation separately from its approved operation-owned estimate. Capture it with `dotnet-trace collect --profile gc-verbose`; representative T2 correctness checks run outside the measured allocation interval. On the recorded Windows/.NET 10.0.15 environment, the safe no-hook phase-label optimization reduced matched cumulative allocation by about 56% while preserving the 2,238,818-byte engineering estimate and 30,049,634 work estimate. These are measurements, not a threshold or peak-live claim.

T5.4 observed local extrema have a separate `--turning-points-only` mode. The deterministic matrix covers N=1,000, 10,000, 100,000, and 1,000,000 with monotone, constant, alternating (maximum event density), repeated-plateau, and mixed-exponent finite signals. Each case uses three warm-ups and seven timed calls and reports median elapsed time, observations/second, cumulative per-call managed allocation, preflight and realized logical work, and the source-estimated additional-memory budget. A candidate-enumeration reference checks complete event sequences outside the timed region. The benchmark's expected/reference allocations are harness-owned and excluded from per-call detector allocation measurements; reported managed allocation is cumulative allocation, not peak-live memory. It reports environment/runtime/configuration and CPU metadata and imposes no performance threshold. Run from the repository root with:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Smoothing.Benchmarks\TensorSpace.Smoothing.Benchmarks.csproj -c Release -- --turning-points-only
```

F23's isolated N=1,000,000 monotone/constant comparison is available as `--turning-point-investigation`, with the same warmups, measured repetitions, correctness comparison, and resource metadata. `--reverse-cases` reverses pattern order. The T5.6 consolidation removes only the duplicate plateau-start checkpoint already preceded by a run-start checkpoint; 256-observation checks inside long plateaus and final atomic publication remain. Matched forward/reversed evidence and CPU-profile limitations are recorded in `docs/T5.6-VALIDATION-AND-HARDENING.md`.

T5.5 spectrum/residual description benchmarks run separately from FFT construction and T2 fitting with `--descriptions-only`. The Release matrix uses 2,000, 10,000, 100,000, and 1,000,000 input observations (1,001 through 500,001 returned bins), ordinary and mixed-exponent PSD/residual inputs, metadata-only, dominant-only, total-only, centroid-only, relative-band B1/B8, and all-metric B1/B8 requests. Direct residual cases include RMS, selected statistics, energy-only, and statistics-plus-energy; the fit RMS adapter is measured separately after its fit has been prepared. Each case uses 3 warmups and 7 measured repetitions. Test-side Parseval/direct-square/exact supplied-bin references run outside the timed interval. The matrix reports median elapsed time, throughput, cumulative managed allocations, estimated work and memory. Cumulative allocation is not peak-live memory; no speed threshold or approximate numerical mode is used.

Recorded environment: Windows 10.0.26300 x64, 16 processors, Intel64 Family 6 Model 186, SDK 11.0.100, .NET runtime 10.0.15, Release; 3 warm-ups and 7 measurements. The full size matrix is 1,001, 5,001, 50,001, and 500,001 returned bins for spectral cases, and N=1,000 through 1,000,000 for residuals. Below are the N=1,000,000 / K=500,001 results from a complete run. Throughput is bins/second for spectra and observations/second for residuals. Timing variation between ordinary and mixed-exponent inputs (and runs) is reported, not interpreted as a numerical mode or speed guarantee.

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

**F30 — T5.6 investigation:** the historical ordinary-scale K=500,001 inversion (Relative-B8 931.886 ms vs All metrics B8 298.991 ms) did not reproduce. In the complete reversed-order Release run, ordinary Relative-B8/All-B8 measured 272.067/298.320 ms and mixed-exponent measured 272.774/300.466 ms; the prior complete run was 267.705/302.688 ms ordinary and 1,032.654/1,113.870 ms mixed. Each used 3 warm-ups/7 repetitions, and correctness was checked outside timing. No cause is established for the historical result; do not attribute it to JIT, host load, thermal state, processor frequency or arithmetic without evidence. See `docs/T5.6-VALIDATION-AND-HARDENING.md` for the recorded environment and protocol.

**F31 — T5.6 result:** the focused large-description run completed at N=2,000,000/K=1,000,001 with 3 warm-ups/7 measurements, including metadata, dominant, total, centroid, relative B1/B8, all B1/B8, and selected mixed-exponent B8 cases. Timed descriptions excluded FFT setup and were independently checked outside timing. Detailed medians, allocations, work and estimated memory appear in `docs/T5.6-VALIDATION-AND-HARDENING.md`. No practical runtime/resource limit or performance threshold was established.
