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
T3.0 proposes immutable harmonic model snapshots and explicit evaluation in the existing SignalProcessing assembly; no general Models assembly or universal plugin interface is approved. Evaluation uses caller-supplied sample-index coordinates. Out-of-training-range evaluation requires explicit opt-in and is mathematical extrapolation, not a validated forecast. Application-specific forecast adapters remain outside TensorSpace.

## Execution
Thread-safe stateless algorithms; immutable inputs/outputs; async reserved for I/O and orchestration; CPU-intensive calculations may execute synchronously on worker threads; `CancellationToken` at application boundary; bounded CPU/memory/time; no global mutable registries.

## Performance
Profile before optimizing; use pooled buffers only internally; maintain a simple reference implementation for numerical verification; consider SIMD after correctness gates.

## Package strategy
Private source repository; internal project reference for first integration, later versioned NuGet packages with SemVer and compatibility tests. T3.0 proposes an optional serializer adapter separate from Core and SignalProcessing. No circular references.
