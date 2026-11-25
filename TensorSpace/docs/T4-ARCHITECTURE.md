# T4 Signal Smoothing — Architecture

**Status:** T4.0 passed independent architecture review; T4.1 foundation and identity are implemented and cross-platform validation is complete. Independent T4.1 implementation review remains. T4.2 SMA is not authorized.

## Independent architecture review decisions

- Accepted ADR-T4-001 through ADR-T4-003: preserve Core `TimeAxis`, label trailing outputs at the window endpoint with explicit output-to-input mapping, define causal complete-window behavior, and reject nonfinite/timestamped inputs independent of permissive policies.
- Accepted ADR-T4-004 as the intended T4.2 numerical prototype strategy. The proposed exact accumulator and correctly rounded conversion remain subject to independent correctness, invariant, benchmark, and release validation; T4.0 makes no accuracy/performance claim.
- T4.1 adds only common smoothing contracts and identity. No SMA/options implementation, Core contract change, assembly, dependency, registry, or pipeline is authorized here.

## Purpose and boundary

Add a general-purpose identity and trailing simple-moving-average transformation for finite, uniformly sampled `SampledSeries`. Keep implementation in `TensorSpace.SignalProcessing.Smoothing`, in the existing `TensorSpace.SignalProcessing` assembly. This is scientific signal processing, not a financial-market feature; there are no Aetherion references or application-specific dependencies.

T4.0 does not change Core contracts, existing preprocessing/FFT/harmonic algorithms, their public APIs, or assembly references. It does not introduce a universal options object, algorithm registry, plugin system, pipeline framework, or assembly. EMA, WMA, centered filters, Savitzky–Golay, Gaussian filters, LOESS, wavelets, and adaptive smoothing remain deferred.

## Existing infrastructure and fit

- `SampledSeries` copies values into immutable storage, carries a `TimeAxis`, value unit, and distinct missing/infinity policies. Construction can permit nonfinite values, so every smoother must independently require finite observations.
- `TimeAxis` has either strictly increasing timestamps or uniform interval/unit. A uniform axis stores no start coordinate or absolute origin. `CreateUniform(count, interval, unit)` is the available output-axis construction path.
- `NumericContext` supplies cancellation, wall-clock/work/memory budgets, and missing/infinity policies. Smoothing rejects nonfinite values regardless of permissive context/series policies; it does not impute.
- `NumericResult<T>` and `NumericWarning` supply explicit success/failure and warning contracts. Constructor misuse follows existing argument exception conventions; data/execution failures use stable `smoothing.*` codes.
- `AlgorithmDescriptor` provides ID/version/capability/sampling/options/output schema metadata. `SignalPreprocessor` supplies local precedents for uniform-axis validation, preflight estimates, per-sample cancellation/time checks, finite output checks, result ownership, and all-or-nothing publication.
- `MeanRemovalResult`/`LinearDetrendResult` and `HarmonicFitResult` show existing residual-result patterns. FFT requires uniform sampling and consumes local output sample order; harmonic fitting likewise uses sample-index coordinates. Neither Core axis nor these contracts currently represent an output's original input offset.

No existing API expresses smoothing warm-up, an output-to-input index map, or an endpoint-aligned transformation residual. These belong in SignalProcessing result metadata, not a breaking change to Core.

## Proposed API shape

Keep the approved types in `TensorSpace.SignalProcessing.Smoothing`:

```csharp
public interface ISignalSmoother
{
	AlgorithmDescriptor AlgorithmDescriptor { get; }
	NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context);
}

public sealed class IdentitySmoother : ISignalSmoother { /* proposed members */ }
public sealed class SimpleMovingAverageSmoother : ISignalSmoother { /* proposed members */ }
public sealed record SimpleMovingAverageOptions { /* validated immutable option */ }
public sealed class SmoothingResult { /* immutable result */ }
public sealed class SmoothingDiagnostics { /* immutable diagnostics */ }
public static class SmoothingErrorCodes { /* stable codes */ }
```

Only `ISignalSmoother`, `IdentitySmoother`, `SmoothingResult`, `SmoothingDiagnostics`, and `SmoothingErrorCodes` are implemented in T4.1. The SMA declarations remain a future proposal. `SimpleMovingAverageOptions` is intended to be immutable and algorithm-specific; `WindowSize <= 0` will be rejected at option construction. SMA-2, SMA-3, and SMA-5 are configurations, not separate algorithms. Identity has no universal options object. The interface exposes the approved `AlgorithmDescriptor` property and `NumericResult<SmoothingResult>` operation.

`SmoothingResult` owns immutable `SmoothedSeries`, `ResidualSeries`, and `SmoothingDiagnostics`. Results are internally constructed only after successful full calculation. Identity may safely reuse the immutable input as its smoothed series; it still returns a zero-valued residual aligned to the output. SMA creates new series. The residual is the endpoint observation minus its corresponding smoothed output; it is not a full-length padded residual.

Diagnostics identify algorithm/version, input/output counts, window size (1 for identity-equivalent SMA; identity may report 1), first/last valid input indices, output-to-input offset, endpoint alignment convention, interval/unit, and versioned estimated work/additional memory. Do not add a generic provenance/registry abstraction.

## Coordinate and axis design

For input length `N` and window `w`, output `j` corresponds to the trailing window `x[j .. j+w-1]` and is labeled at its right endpoint `i=j+w-1`. The output axis is uniform with count `N-w+1` and exactly the input sample interval and interval unit; the output `SampledSeries` also retains the input value unit. No padding, partial windows, time resampling, or implicit shift is performed.

Because Core `TimeAxis` cannot store a start coordinate, the output axis alone must not be interpreted as preserving the original origin. Diagnostics carry `FirstValidInputIndex=w-1` and an explicit fixed offset `OutputToInputIndexOffset=w-1`; mapping is `inputIndex = outputIndex + offset`. Identity uses offset 0. The output's local index remains the natural coordinate for subsequent FFT/harmonic APIs; any conversion back to original input indices must apply the mapping explicitly. No change to Core `TimeAxis` is proposed. Timestamped axes are rejected for T4, rather than inventing a timestamp offset contract.

## Mathematical/behavioral outline

For `j=0..N-w`, `y[j]=(1/w) sum(r=0..w-1, x[j+r])`; valid original endpoint indices are `i=w-1..N-1`. The aligned residual is `r[j]=x[j+w-1]-y[j]`. `w=1` is value/coordinate identity; `w=N` yields exactly one output; `w>N` fails. These definitions are fully specified in `T4-SMOOTHING-CONTRACTS.md` and the numerical/frequency behavior in `T4-NUMERICAL-SPEC.md`.

The finite-input rule is unconditional. Uniform sampling is required. The result either contains both complete output and residual series or is a failure with no partial result.

## Identifiers and execution

Accepted stable IDs: `tensorspace.signal.identity` and `tensorspace.signal.smoothing.simple-moving-average.trailing`. Identity implementation version is `1.0.0`; its option/output schemas are `1.0`. The initial SMA implementation will have its own reviewed descriptor version. Descriptor capability is `Transform`; sampling assumption names finite uniformly sampled observations. IDs and descriptor strings are never inferred from CLR type names.

Reuse Core context/result/budget/descriptor contracts. Each implementation validates axis and every sample, preflights a documented conservative work/memory estimate before output allocation, checks cancellation and elapsed time at sample/phase checkpoints, checks all calculated values for finiteness, and returns stable `smoothing.*` failures. Estimates are operation-owned additional-memory/work bounds, not process-wide guarantees. A cancellation token cannot interrupt an allocation/runtime call already in progress. Refer to the contracts, numerical spec, and implementation plan for proposed codes and estimates.

## Dependencies and compatibility

The dependency remains `TensorSpace.SignalProcessing -> TensorSpace.Core`; existing Math.NET dependency and package boundaries are unchanged. T4.1 adds only the identity/common result contracts. Existing Core, preprocessing, FFT, harmonic fitting, model, serialization, and packaging contracts remain unchanged. Downstream FFT/harmonic consumers see a shorter series once SMA is approved and must use output-local coordinates deliberately.

## Milestones and gate

- T4.0: architecture and numerical design — approved.
- T4.1: reviewed common contracts and identity — implemented; independent review required.
- T4.2: configurable trailing SMA, with accepted numerical strategy.
- T4.3: FFT/harmonic integration and scientific validation.
- T4.4: API/package hardening and release gate.

T4.2 is blocked until T4.1 passes independent implementation review. T4.2 numerical correctness/performance gates and review decisions are listed in `T4-IMPLEMENTATION-PLAN.md`.
