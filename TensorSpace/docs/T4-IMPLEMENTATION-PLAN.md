# T4 Smoothing — Implementation Plan

**Status:** T4.0 passed independent architecture review. T4.1 implementation and validation commits passed independent review and authorized T4.2. T4.2 implementation and Windows benchmarks are complete; Windows/Linux Release CI run 29 passed. Independent numerical/implementation review remains; T4.3 is not authorized.

## T4.0 — Architecture and numerical design (current)

- Review Core data/result/context/budget/descriptor contracts, preprocessing transformations, FFT/spectral contracts, harmonic fit/result contracts, architecture/roadmap/ADRs/migration history.
- Deliver the five T4 design documents and four proposed ADRs; update architecture, roadmap, and migration history without changing existing contracts or algorithms.
- Propose a trailing endpoint-aligned output and residual, explicit input-index offset, finite/uniform input policy, stable IDs/errors, and exact-accumulator numerical direction.
- T4.0 passed independent architecture review and T4.1 is authorized. Review decisions are captured in the accepted ADRs and architecture document.

**Acceptance gate:** independent architecture review approved T4.0 and authorized T4.1. ADR-T4-001 through ADR-T4-003 are accepted; ADR-T4-004 is accepted as the T4.2 prototype strategy subject to correctness/performance validation.

## T4.1 — Common contracts and identity (implemented; cross-platform validation passed)

Implemented approved `ISignalSmoother`, `IdentitySmoother`, immutable `SmoothingResult`/`SmoothingDiagnostics`, and `SmoothingErrorCodes` in `TensorSpace.SignalProcessing.Smoothing`. Identity shares the immutable input, returns positive-zero residuals, offset 0, and preserves finite input bits/axis/value units. Its identity-specific estimates are version 1: work `4*N`, additional memory `16*N+256` bytes. The implementation and validation commits passed independent implementation review; T4.2 is authorized.

## T4.2 — Trailing Simple Moving Average

Implemented immutable positive-window `SimpleMovingAverageOptions` and one configurable trailing-SMA algorithm, descriptor version `1.0.0`, options/output schema `1.0`, and alignment identifier `trailing-window-endpoint`. No separate SMA-2/3/5 algorithms are added. The private 34-limb accumulator and integer-rational ties-to-even converter use no production BigInteger dependency. Capacity and update-order proofs, independent oracle tests, versioned resource formulas, and Windows benchmarks are recorded in the T4 numerical spec. Correct-rounding tests pass bitwise; Windows/Linux Release CI run 29 passed on the implementation commit. Independent numerical/implementation review remains mandatory.

## T4.3 — Integration and scientific validation

Use only public smoothing results in FFT/harmonic integration tests. Confirm transformed data use local output indices, unchanged interval, shortened-record frequency resolution, and explicit mapping back to original endpoint indices. Validate frequency response, attenuation/nulls, phase against the full complex response including positive and negative lobes (no phase assertion at nulls), endpoint effects, and causal prefix invariance. Do not alter FFT or harmonic contracts or automatically compensate/undo smoothing.

## T4.4 — Final hardening and release gate

Review API/error/version compatibility, immutable ownership, extreme values, residual overflow, cancellation/time/budget boundaries, package metadata/dependency graph, docs, and all regressions. Run clean external NuGet consumer validation and full Release builds/tests on Windows and Linux; report exact evidence and limitations. Only then consider a release gate; this plan grants no implementation approval in advance.

## Accepted identifiers, errors, and identity execution estimates

Stable IDs and versions are accepted in `T4-SMOOTHING-CONTRACTS.md`: identity and SMA descriptors are version `1.0.0`, options/output schema `1.0`, capability `Transform`. Errors use the stable `smoothing.*` codes; nonpositive windows throw during immutable option construction.

Identity work estimate version 1 is `4*N` sample visits (input validation, residual zero-fill, immutable-array copy, and `SampledSeries` finite-value validation), with saturating wide arithmetic. SMA work estimate version 1 is `8*N` for window size 1; for larger windows it is `N+U+8*O`, where `O=N-w+1` and `U=w+2*(O-1)`. It accounts for validation, accumulator value updates, mean conversions, residual/output writes, and immutable-series copies/validation. Each update or conversion visit can inspect up to four fixed 34-limb passes (136 limb visits); `MaxIterations` is a coarse deterministic visit bound, not a CPU-instruction cap.

Identity additional-memory estimate version 1 is `16*N + 256` bytes (temporary residual and immutable residual storage plus fixed result/diagnostic overhead). SMA additional-memory estimate version 1 is `32*O+2048` bytes, including two temporary buffers, two immutable output copies, accumulator/conversion scratch, and fixed result/axis overhead. Both exclude input and runtime/GC overhead and are not process-wide caps. Estimates use saturating wide arithmetic and equality is accepted.

Cancellation/time checks are planned at initial validation, each sample-validation/update/output/residual loop iteration, between phases, before result/series construction, and immediately before success. Synchronous allocation or CLR operations are not preemptible. A failure at any checkpoint returns no `SmoothingResult`.

## Approved review decisions and remaining T4.2 gates

- Endpoint labeling and endpoint-aligned residuals are accepted; the mapping and valid range remain in SignalProcessing diagnostics, with Core `TimeAxis` unchanged.
- All T4 transforms require finite values on uniform axes, independent of permissive series/context policies.
- Stable IDs/errors and identity metadata are accepted. Identity estimates are version-1 `4*N` work units and `16*N+256` additional bytes.
- The T4.2 exact 34-limb superaccumulator and integer-rational ties-to-even converter are implemented. The capacity/update proof, independent oracle evidence, representative Windows benchmarks, and version-1 SMA budgets are recorded in the numerical specification; independent numerical and implementation review remain required.
- T4.3 phase tests must compare the full complex response, include positive/negative lobes, and omit assertions at nulls.
- T4.1 independent review approved the implementation/validation commits and authorized T4.2. T4.2 passed full Windows/Linux Release CI run 29; independent numerical/implementation review remains, and T4.3 is unauthorized.

## Compatibility and stop condition

All additions are additive inside the existing SignalProcessing assembly. No Core type, current transformation, FFT, harmonic fit/model, serialization format, assembly reference, or package boundary changes. If alignment needs an origin field on `TimeAxis`, that is a separate breaking Core proposal and blocks T4 rather than being added silently. Stop after T4.2 cross-platform validation and request independent numerical/implementation review; do not start T4.3 or FFT/harmonic integration until authorized.
