# TensorSpace — Architecture

## Dependency structure
`TensorSpace.Core` <- `TensorSpace.SignalProcessing` and `TensorSpace.Optimization` <- `TensorSpace.Models` (only when a model genuinely needs both). Dependencies point toward smaller abstractions. Start with Core and SignalProcessing; create extra assemblies only when useful.

### Core
`SampledSeries` (read-only values + time axis + unit metadata), `TimeAxis` (monotonic timestamps or uniform sample interval), `NumericResult<T>` (value + diagnostics + warnings), `AlgorithmDescriptor`, `NumericContext` (seed, cancellation, tolerance, budget). Reject NaN/Infinity by default or expose an explicit missing-value policy.

### Signal processing
Independent transforms, FFT-based spectral estimates, harmonic regression and evaluation, descriptive analysis, differences, trends, observed extrema, spectral descriptions, and residual descriptions. Sampling intervals must be explicit; trading-day series are not automatically physical-time uniform.

### Independent capability boundary (owner-confirmed)
TensorSpace exposes mathematical capabilities independently; applications choose whether and how to compose them. There is no prescribed analysis methodology, mandatory smoothing/FFT/fitting/trend/turning-point/forecast pipeline, or finance-specific interpretation. Actual mathematical prerequisites remain explicit (for example, spectral description consumes an existing spectrum). Scientific consumers show optional compositions, not a production orchestrator. Preserve original observations, input immutability, explicit coordinate mappings, and declared units.

### Optimization
Bounded least squares / nonlinear optimization behind interfaces, convergence status, iterations, residuals, parameter bounds, deterministic initial guesses where possible.

### Models
Accepted T3.0–T3.4 keeps harmonic snapshots and explicit evaluation in the existing SignalProcessing assembly, with an optional JSON adapter in its own assembly; no general Models assembly or universal plugin interface is approved. Evaluation uses caller-supplied sample-index coordinates. Out-of-training-range evaluation requires explicit opt-in and is mathematical extrapolation, not a validated forecast. Application-specific forecast adapters remain outside TensorSpace.

### Smoothing (T4)
T4 implements identity and configurable trailing SMA in `TensorSpace.SignalProcessing.Smoothing`, reusing Core series, result, context, budget, and descriptor contracts. Output warm-up and input-index mapping remain explicit in SignalProcessing results because uniform `TimeAxis` has no origin. The public algorithms are exact, causal, complete-window transformations; no additional smoothing method, pipeline framework, assembly, or production dependency is introduced. T4.4 hardening preserves the reviewed APIs and T3 serialization schema.

### Descriptive analysis (T5.0–T5.5 accepted; T5.6 in progress)
T5.5 refinement `79473d3b328c59ef9294208c73ae2dfc918a5b99`, based on accepted baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`, was independently accepted. The reviewer approved the existing SignalProcessing boundary and named namespaces, immutable result contracts, exact fixed-width arithmetic and capacity bounds, T2 RMS reuse, direct residual-energy calculation, F11/F26–F29, and version-1 work/memory estimates. T5.6 begins from owner-accepted baseline `6fe61ca5b1129cc3b4242dc061cf1d8dccaac622`; closure and independent acceptance remain pending. See `T5-ARCHITECTURE.md`, the T5 contracts/spec/plan documents, and the T5.6 validation report when completed.

## Execution
Thread-safe stateless algorithms; immutable inputs/outputs; async reserved for I/O and orchestration; CPU-intensive calculations may execute synchronously on worker threads; `CancellationToken` at application boundary; bounded CPU/memory/time; no global mutable registries.

## Performance
Profile before optimizing; use pooled buffers only internally; maintain a simple reference implementation for numerical verification; consider SIMD after correctness gates.

## Package strategy
Private source repository; internal project reference for first integration, later versioned NuGet packages with SemVer and compatibility tests. T3.3 implemented the optional `TensorSpace.Serialization.Json` adapter separate from Core and SignalProcessing; numerical assemblies remain serializer-free. No circular references.
