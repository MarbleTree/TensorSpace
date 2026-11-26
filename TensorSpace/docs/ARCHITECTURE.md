# TensorSpace — Architecture

## Dependency structure
`TensorSpace.Core` <- `TensorSpace.SignalProcessing` and `TensorSpace.Optimization` <- `TensorSpace.Models` (only when a model genuinely needs both). Dependencies point toward smaller abstractions. Start with Core and SignalProcessing; create extra assemblies only when useful.

### Core
`SampledSeries` (read-only values + time axis + unit metadata), `TimeAxis` (monotonic timestamps or uniform sample interval), `NumericResult<T>` (value + diagnostics + warnings), `AlgorithmDescriptor`, `NumericContext` (seed, cancellation, tolerance, budget). Reject NaN/Infinity by default or expose an explicit missing-value policy.

### Signal processing
Detrending, normalization, windowing, FFT-based spectral estimate, candidate peak selection, harmonic reconstruction, diagnostics, and immutable end-to-end pipeline results. Sampling intervals must be explicit; trading-day series are not automatically physical-time uniform.

### Optimization
Bounded least squares / nonlinear optimization behind interfaces, convergence status, iterations, residuals, parameter bounds, deterministic initial guesses where possible.

### Models
Accepted T3.0–T3.4 keeps harmonic snapshots and explicit evaluation in the existing SignalProcessing assembly, with an optional JSON adapter in its own assembly; no general Models assembly or universal plugin interface is approved. Evaluation uses caller-supplied sample-index coordinates. Out-of-training-range evaluation requires explicit opt-in and is mathematical extrapolation, not a validated forecast. Application-specific forecast adapters remain outside TensorSpace.

### Smoothing (T4)
T4 implements identity and configurable trailing SMA in `TensorSpace.SignalProcessing.Smoothing`, reusing Core series, result, context, budget, and descriptor contracts. Output warm-up and input-index mapping remain explicit in SignalProcessing results because uniform `TimeAxis` has no origin. The public algorithms are exact, causal, complete-window transformations; no additional smoothing method, pipeline framework, assembly, or production dependency is introduced. T4.4 hardening preserves the reviewed APIs and T3 serialization schema.

### Descriptive analysis (T5.0–T5.4 accepted; T5.5 authorized/in progress)
T5.3 implementation SHA `76646c00fa4ff68ca2d16427d164cea6375b4712`, authorized from baseline `d92355ed07af69575a8c0b6812bd344d2e19df0b`, is accepted and closed following external independent review and exact-SHA hosted run #52; both platforms passed 517 tests and all package/consumer checks. T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb` is accepted and closed following external independent review and exact-SHA run [#55](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042): Windows job [140050623496](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042/job/140050623496) and Ubuntu job [140050623898](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042/job/140050623898) each passed Release build, 534 tests and package/consumer checks. T5.5 is authorized from baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245` and is in implementation; its F11, exact-arithmetic, and resource-estimate refinements await independent approval. T5.6 remains gated. F23–F24 are nonblocking T5.6 findings; F25 is clarified in the public contract documentation. See `T5-ARCHITECTURE.md` and the T5 contracts/spec/plan documents.

## Execution
Thread-safe stateless algorithms; immutable inputs/outputs; async reserved for I/O and orchestration; CPU-intensive calculations may execute synchronously on worker threads; `CancellationToken` at application boundary; bounded CPU/memory/time; no global mutable registries.

## Performance
Profile before optimizing; use pooled buffers only internally; maintain a simple reference implementation for numerical verification; consider SIMD after correctness gates.

## Package strategy
Private source repository; internal project reference for first integration, later versioned NuGet packages with SemVer and compatibility tests. T3.3 implemented the optional `TensorSpace.Serialization.Json` adapter separate from Core and SignalProcessing; numerical assemblies remain serializer-free. No circular references.
