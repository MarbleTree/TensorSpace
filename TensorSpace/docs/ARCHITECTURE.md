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

### Descriptive analysis (T5.0 and T5.1 accepted)
T5.0 architecture and numerical design refinements and T5.1 descriptive statistics are accepted. T5.1 uses the independently approved memory estimate v1. Exact implementation SHA `722603ec1e3bc02292d2186f0315fe8a255eb3ee` passed hosted Windows/Linux run [#45](https://github.com/MarbleTree/TensorSpace/actions/runs/45704930114), including Release build/tests, package builds, and both consumers; run #46 for the validation documentation commit also concluded successfully. Independent implementation review accepted T5.1 with no blocking findings. Local Release, package, consumer, and benchmark validation also pass. The measured cumulative allocation discrepancy and its limitation as a peak-live proxy are recorded in the T5 specification. The design specifies selection-aware descriptive statistics, exact causal backward differences, global/trailing trends reusing T2 OLS, observed turning points, and descriptions over existing spectra, harmonic fits, and residuals. APIs remain within subnamespaces of the existing `TensorSpace.SignalProcessing` assembly; Core remains foundational, with no new project/dependency, pipeline framework, or finance interpretation. T1 normalization, T2 fit/reconstruction/residual contracts, T3 evaluation boundaries, and T4 smoothing alignment/resource formulas remain unchanged. Exact mean/rational central-moment arithmetic, metric availability, signed zero/underflow, and causal coordinate distinctions are specified in the T5 documents. T5.2 was separately authorized against baseline `391441ca92a83e8cd069ddfd3d76c2fcc4b75c18`, F3 was resolved in `3ef00e54762189adaadf6c2599c430eb4a35d7d0`, local full Release build/tests, package builds, and both T5.2 consumers pass; independent numerical/implementation review found a zero-spill TryShiftLeft boundary issue that was fixed and independently rechecked with no remaining issue; exact-SHA hosted Windows/Linux validation remains pending, and T5.3 is not authorized. See `T5-ARCHITECTURE.md` and the T5 contracts/spec/plan documents.

## Execution
Thread-safe stateless algorithms; immutable inputs/outputs; async reserved for I/O and orchestration; CPU-intensive calculations may execute synchronously on worker threads; `CancellationToken` at application boundary; bounded CPU/memory/time; no global mutable registries.

## Performance
Profile before optimizing; use pooled buffers only internally; maintain a simple reference implementation for numerical verification; consider SIMD after correctness gates.

## Package strategy
Private source repository; internal project reference for first integration, later versioned NuGet packages with SemVer and compatibility tests. T3.3 implemented the optional `TensorSpace.Serialization.Json` adapter separate from Core and SignalProcessing; numerical assemblies remain serializer-free. No circular references.
