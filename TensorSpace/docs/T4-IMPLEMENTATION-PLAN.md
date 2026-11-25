# T4 Smoothing — Implementation Plan

**Status:** T4.0 passed independent architecture review. T4.1 contracts and identity are implemented and full Release validation passed on Windows and Linux; independent implementation review remains. T4.2 is not authorized.

## T4.0 — Architecture and numerical design (current)

- Review Core data/result/context/budget/descriptor contracts, preprocessing transformations, FFT/spectral contracts, harmonic fit/result contracts, architecture/roadmap/ADRs/migration history.
- Deliver the five T4 design documents and four proposed ADRs; update architecture, roadmap, and migration history without changing existing contracts or algorithms.
- Propose a trailing endpoint-aligned output and residual, explicit input-index offset, finite/uniform input policy, stable IDs/errors, and exact-accumulator numerical direction.
- T4.0 passed independent architecture review and T4.1 is authorized. Review decisions are captured in the accepted ADRs and architecture document.

**Acceptance gate:** independent architecture review approved T4.0 and authorized T4.1. ADR-T4-001 through ADR-T4-003 are accepted; ADR-T4-004 is accepted as the T4.2 prototype strategy subject to correctness/performance validation.

## T4.1 — Common contracts and identity (implemented; cross-platform validation passed)

Implemented approved `ISignalSmoother`, `IdentitySmoother`, immutable `SmoothingResult`/`SmoothingDiagnostics`, and `SmoothingErrorCodes` in `TensorSpace.SignalProcessing.Smoothing`. Identity shares the immutable input, returns positive-zero residuals, offset 0, and preserves finite input bits/axis/value units. Its identity-specific estimates are version 1: work `4*N`, additional memory `16*N+256` bytes. Focused tests cover exact-bit identity, metadata/ownership, invalid inputs, budgets, cancellation, and time checks. SMA remains out of scope.

## T4.2 — Trailing Simple Moving Average

Implement immutable positive-window `SimpleMovingAverageOptions` and configurable trailing SMA; no separate SMA-2/3/5 algorithms. Validate finite uniform input, exact output count/alignment, and all-or-nothing residual/result. Prototype the accepted numerical method first. For the proposed exact fixed-limb rolling accumulator, derive capacity from binary64 representation and maximum supported count; prove no accumulator overflow, implement ties-to-even rational mean rounding (including subnormals), and test against an independent oracle. Do not ship until numerical review accepts measured results and worst-case errors. Finalize versioned operation estimates and cancellation/time checkpoints before output allocations.

## T4.3 — Integration and scientific validation

Use only public smoothing results in FFT/harmonic integration tests. Confirm transformed data use local output indices, unchanged interval, shortened-record frequency resolution, and explicit mapping back to original endpoint indices. Validate frequency response, attenuation/nulls, phase against the full complex response including positive and negative lobes (no phase assertion at nulls), endpoint effects, and causal prefix invariance. Do not alter FFT or harmonic contracts or automatically compensate/undo smoothing.

## T4.4 — Final hardening and release gate

Review API/error/version compatibility, immutable ownership, extreme values, residual overflow, cancellation/time/budget boundaries, package metadata/dependency graph, docs, and all regressions. Run clean external NuGet consumer validation and full Release builds/tests on Windows and Linux; report exact evidence and limitations. Only then consider a release gate; this plan grants no implementation approval in advance.

## Accepted identifiers, errors, and identity execution estimates

Stable IDs proposed in `T4-SMOOTHING-CONTRACTS.md`; `AlgorithmDescriptor.Version` begins `1.0`, options/output schema `1.0`, capability `Transform`. New errors use the `smoothing.*` namespace: invalid axis, nonfinite input, window exceeds input, cancellation, budget exceeded, time exceeded, numerical failure. Window <=0 is rejected by immutable options construction.

Identity work estimate version 1 is `4*N` sample visits (input validation, residual zero-fill, immutable-array copy, and `SampledSeries` finite-value validation), with saturating wide arithmetic. The exact superaccumulator target for SMA performs a fixed number of limb operations per add/remove; `MaxIterations` remains a coarse operation work bound, not a CPU instruction cap. T4.2 must derive its actual estimate before release.

Identity additional-memory estimate version 1 is `16*N + 256` bytes (temporary residual and immutable residual storage plus fixed result/diagnostic overhead). SMA's estimate remains `4*outputCount*sizeof(double) + fixed overhead + bounded accumulator scratch` as a planning hypothesis; T4.2 must measure/account for actual `SampledSeries` ownership and finalize/version the estimate. Both exclude input and runtime/GC allocations and are not process-wide caps. Estimates use saturating wide arithmetic and equality is accepted.

Cancellation/time checks are planned at initial validation, each sample-validation/update/output/residual loop iteration, between phases, before result/series construction, and immediately before success. Synchronous allocation or CLR operations are not preemptible. A failure at any checkpoint returns no `SmoothingResult`.

## Approved review decisions and remaining T4.2 gates

- Endpoint labeling and endpoint-aligned residuals are accepted; the mapping and valid range remain in SignalProcessing diagnostics, with Core `TimeAxis` unchanged.
- All T4 transforms require finite values on uniform axes, independent of permissive series/context policies.
- Stable IDs/errors and identity metadata are accepted. Identity estimates are version-1 `4*N` work units and `16*N+256` additional bytes.
- The T4.2 exact superaccumulator/rounding prototype is accepted as a direction, subject to independently verified capacity/update invariants, correct rounding, representative benchmarks, and final SMA budget estimates.
- T4.3 phase tests must compare the full complex response, include positive/negative lobes, and omit assertions at nulls.
- T4.1 cross-platform CI passed; independent implementation review is still required. T4.2 remains blocked until that review explicitly authorizes it.

## Compatibility and stop condition

All additions are additive inside the existing SignalProcessing assembly. No Core type, current transformation, FFT, harmonic fit/model, serialization format, assembly reference, or package boundary changes. If alignment needs an origin field on `TimeAxis`, that is a separate breaking Core proposal and blocks T4 rather than being added silently. Stop after T4.1 and await independent implementation review; do not start T4.2 until explicitly authorized.
