# T4 Signal Smoothing — Architecture

**Status:** T0–T4 are accepted and complete. T4.3 was accepted before T4.4 after runs #31 and #34 passed on Windows/Linux. T4.4 passed final independent numerical, architectural, and release review. Correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed hosted run #38 on Windows/Linux, and documentation commit `8116a6004dc60425ae69b4043ba71c0fb40afabc` passed run #39 on Windows/Linux. All 405 tests, packages, scientific consumer, and isolated external package consumer passed; no compiler warnings/errors or prior Node deprecation warnings were reported. The reviewed final corrections changed only a test assertion, package metadata validation, CI action versions, and documentation; no production numerical behavior, assembly boundary, package dependency, or T3 schema changed. No blocking findings remain.

## Independent architecture review decisions

- Accepted ADR-T4-001 through ADR-T4-003: preserve Core `TimeAxis`, label trailing outputs at the window endpoint with explicit output-to-input mapping, define causal complete-window behavior, and reject nonfinite/timestamped inputs independent of permissive policies.
- Accepted ADR-T4-004 implemented in T4.2 using a fixed 34-limb exact accumulator and integer-rational ties-to-even conversion. Commit `6f816be0af597a5791940944530fed6dc37590dd` passed independent numerical and implementation review; T4.3 is authorized.
- T4.1 independent implementation approval authorized T4.2. T4.2 adds only immutable SMA options and the trailing SMA within the existing assembly; no Core contract change, assembly, dependency, registry, or pipeline is introduced.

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

## Implemented API shape

Keep the approved types in `TensorSpace.SignalProcessing.Smoothing`:

```csharp
public interface ISignalSmoother
{
	AlgorithmDescriptor AlgorithmDescriptor { get; }
	NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context);
}

public sealed class IdentitySmoother : ISignalSmoother { /* implemented */ }
public sealed class SimpleMovingAverageSmoother : ISignalSmoother { /* implemented */ }
public sealed record SimpleMovingAverageOptions { /* positive immutable WindowSize */ }
public sealed class SmoothingResult { /* immutable result */ }
public sealed class SmoothingDiagnostics { /* immutable diagnostics */ }
public static class SmoothingErrorCodes { /* stable codes */ }
```

T4.1 implements the common contracts and identity; T4.2 implements `SimpleMovingAverageOptions` and `SimpleMovingAverageSmoother`. Options are immutable and algorithm-specific; `WindowSize <= 0` is rejected at option construction. SMA-2, SMA-3, and SMA-5 are configurations, not separate algorithms. Identity has no universal options object. `ISignalSmoother` supports callers selecting among TensorSpace-provided implementations through their concrete algorithm types; it is not a plugin registry. Current `SmoothingDiagnostics` invariants are specialized for identity and complete trailing-window output, not generalized for hypothetical future algorithms.

`SmoothingResult` owns immutable `SmoothedSeries`, `ResidualSeries`, and `SmoothingDiagnostics`. Results are internally constructed only after successful full calculation. Identity may safely reuse the immutable input as its smoothed series; it still returns a zero-valued residual aligned to the output. SMA creates new series. The residual is the endpoint observation minus its corresponding smoothed output; it is not a full-length padded residual.

Diagnostics identify algorithm/version, input/output counts, window size (1 for identity-equivalent SMA; identity may report 1), first/last valid input indices, output-to-input offset, endpoint alignment convention, interval/unit, and versioned estimated work/additional memory. Do not add a generic provenance/registry abstraction.

## Coordinate and axis design

For input length `N` and window `w`, output `j` corresponds to the trailing window `x[j .. j+w-1]` and is labeled at its right endpoint `i=j+w-1`. The output axis is uniform with count `N-w+1` and exactly the input sample interval and interval unit; the output `SampledSeries` also retains the input value unit. No padding, partial windows, time resampling, or implicit shift is performed.

Because Core `TimeAxis` cannot store a start coordinate, the output axis alone must not be interpreted as preserving the original origin. Diagnostics carry `FirstValidInputIndex=w-1` and an explicit fixed offset `OutputToInputIndexOffset=w-1`; mapping is `inputIndex = outputIndex + offset`. Identity uses offset 0. The output's local index remains the natural coordinate for subsequent FFT/harmonic APIs; any conversion back to original input indices must apply the mapping explicitly. No change to Core `TimeAxis` is proposed. Timestamped axes are rejected for T4, rather than inventing a timestamp offset contract.

## Mathematical/behavioral outline

For `j=0..N-w`, `y[j]=(1/w) sum(r=0..w-1, x[j+r])`; valid original endpoint indices are `i=w-1..N-1`. The aligned residual is `r[j]=x[j+w-1]-y[j]`. `w=1` is value/coordinate identity; `w=N` yields exactly one output; `w>N` fails. These definitions are fully specified in `T4-SMOOTHING-CONTRACTS.md` and the numerical/frequency behavior in `T4-NUMERICAL-SPEC.md`.

The finite-input rule is unconditional. Uniform sampling is required. The result either contains both complete output and residual series or is a failure with no partial result.

## Identifiers and execution

Accepted stable IDs: `tensorspace.signal.identity` and `tensorspace.signal.smoothing.simple-moving-average.trailing`. Both implementation versions are `1.0.0`; option/output schemas are `1.0`. Descriptor capability is `Transform`; sampling assumption names finite uniformly sampled observations. IDs and descriptor strings are never inferred from CLR type names.

Reuse Core context/result/budget/descriptor contracts. SMA estimates version 1 work as `N + U + 8O` for `w>1`, where `O=N-w+1` and `U=w+2(O-1)` accumulator value updates; `w=1` is an exact bit-preserving copy with `8N` work units. These are versioned logical operation units, not equal-cost scalar operations or an instruction count. Each accumulator update or mean-conversion visit can inspect up to four fixed 34-limb passes (136 limb visits), with carry/borrow propagation and exact integer division/rounding. Additional memory is `32O+2048` bytes for temporary and immutable output storage plus bounded accumulator/conversion scratch and fixed overhead. Estimates are saturating and operation-owned, not process-wide guarantees. Budgets are checked before output allocation; equality is permitted. Cancellation and elapsed time are checked at sample/phase checkpoints. A cancellation token cannot interrupt an allocation or other synchronous runtime operation already in progress.

## Dependencies and compatibility

The dependency remains `TensorSpace.SignalProcessing -> TensorSpace.Core`; existing Math.NET dependency and package boundaries are unchanged. T4.1 adds only the identity/common result contracts. Existing Core, preprocessing, FFT, harmonic fitting, model, serialization, and packaging contracts remain unchanged. Downstream FFT/harmonic consumers use transformed local coordinates; consumers that need original-input positions must retain the smoother configuration and `OutputToInputIndexOffset` beside any persisted model. The harmonic snapshot continues to describe only the transformed series' local training count and center.

## T4.3 integration and scientific validation decisions

- Integration uses only public `ISignalSmoother`, `SpectralEstimator`, `HarmonicRegressor`, `HarmonicModelEvaluator`, and JSON adapter APIs. No generic pipeline or production numerical implementation change is needed.
- SMA response expectations come from `H(f)=exp(-i*pi*f*(w-1))*sin(pi*w*f)/(w*sin(pi*f))`; negative real response lobes include the additional pi phase change. Phase is not asserted at nulls. Harmonic regressions use coherent deterministic tones and output-local centered phase.
- FFT filtering effects are isolated against an equally long, endpoint-aligned original segment. Both estimations consequently use the same sample count, sample interval, frequency bins, and rectangular-window/leakage conditions. The separately tested shortened output still uses its own N-w+1 resolution; no same-bin assumption is made across different record lengths.
- Causality is checked by bitwise comparison of all shared complete outputs/residuals for a prefix, a longer record, and a record with changed future samples. This is a property of successful results; existing all-or-nothing validation, numerical failure, cancellation, and estimated resource-budget behavior may prevent publication.
- Version-1 SMA budgets and the exact accumulator are unchanged. Work units describe versioned logical algorithm operations, not equivalent scalar operations. Up to 136 64-bit limb visits can occur in an accumulator/conversion operation; T4.4 should review conservatism and compatibility before any separately versioned estimate change.

## T4.4 final hardening decisions

- Added direct binary64 bit-pattern fixtures derived from dyadic/rational arithmetic, independent of the BigInteger test oracle, while retaining the existing oracle and randomized tests. The production 34-limb accumulator and correctly rounded converter remain unchanged.
- Added coherent public-API FFT comparisons using equal-length endpoint-aligned original records, plus direct original-versus-smoothed harmonic fits transformed to a common original-coordinate phase reference. Residual harmonic amplitude and phase are checked against `1-H(f)`; phase is omitted at null/zero amplitude.
- Independent review verified and approved retaining work and memory estimate version 1. The benchmark reports cumulative per-call managed allocation, which is not peak additional live memory; Identity's measured cumulative allocation exceeded v1 by 656 bytes, while this does not establish that peak live memory exceeded the estimate. Identity v2 is deferred, not approved or implemented; no resource-budget formula or behavior changed.
- Added a standalone benchmark console and a package-only external consumer script. CI now runs the scientific example and clean package consumer on its Windows/Linux matrix. No package/dependency or public API change is introduced.

## Milestones and gate

- T4.0: architecture and numerical design — approved.
- T4.1: reviewed common contracts and identity — implemented and independently approved.
- T4.2: configurable trailing SMA and exact accumulator — independently reviewed and approved for T4.3.
- T4.3: FFT/harmonic integration, persistence, residual and coordinate validation, prefix invariance, and reproducible scientific consumer example — accepted before T4.4; runs #31 and #34 passed all 365 tests and package builds on Windows/Linux. Run #33's cancellation-test race was corrected by `9973d4b4531e60ead1ff0cf90146aa6c72829920` and verified by #34.
- T4.4: independent final hardening review passed. Correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed run #38; documentation commit `8116a6004dc60425ae69b4043ba71c0fb40afabc` passed run #39. Windows and Linux jobs for both runs passed Release restore/build, all 405 tests, packages, scientific and external consumers, with zero compiler warnings/errors and no prior Node deprecation warnings. All findings F1–F5 are resolved or formally deferred; no blocking findings remain. All version-1 resource estimates are retained, Identity v2 is deferred, and matched T4.2 benchmark comparison is optional. T0–T4 are accepted and complete.

No T4.5/T5 work, new smoothing algorithms, or Aetherion behavior is included.
