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
