# T4 Smoothing — Implementation Plan

**Status:** T4.0/T4.1 passed review. T4.2 implementation commit `6f816be0af597a5791940944530fed6dc37590dd` passed independent numerical and implementation review. T4.3 implementation `66a63f85e6e3f9dfa72b62b3c467a2c93604ab42` passed provisional independent scientific review with no blocking production numerical or architectural defects. The local Windows Release build, all 365 tests, scientific example, and three package packs passed. Final acceptance is pending hosted Windows/Linux CI verification for the exact implementation SHA; Actions run/job metadata is currently inaccessible, as recorded in `migration-log.md`.

## T4.0 — Architecture and numerical design (current)

- Review Core data/result/context/budget/descriptor contracts, preprocessing transformations, FFT/spectral contracts, harmonic fit/result contracts, architecture/roadmap/ADRs/migration history.
- Deliver the five T4 design documents and four proposed ADRs; update architecture, roadmap, and migration history without changing existing contracts or algorithms.
- Propose a trailing endpoint-aligned output and residual, explicit input-index offset, finite/uniform input policy, stable IDs/errors, and exact-accumulator numerical direction.
- T4.0 passed independent architecture review and T4.1 is authorized. Review decisions are captured in the accepted ADRs and architecture document.

**Acceptance gate:** independent architecture review approved T4.0 and authorized T4.1. ADR-T4-001 through ADR-T4-003 are accepted; ADR-T4-004 is accepted as the T4.2 prototype strategy subject to correctness/performance validation.

## T4.1 — Common contracts and identity (implemented; cross-platform validation passed)

Implemented approved `ISignalSmoother`, `IdentitySmoother`, immutable `SmoothingResult`/`SmoothingDiagnostics`, and `SmoothingErrorCodes` in `TensorSpace.SignalProcessing.Smoothing`. Identity shares the immutable input, returns positive-zero residuals, offset 0, and preserves finite input bits/axis/value units. Its identity-specific estimates are version 1: work `4*N`, additional memory `16*N+256` bytes. The implementation and validation commits passed independent implementation review; T4.2 is authorized.

## T4.2 — Trailing Simple Moving Average

Implemented immutable positive-window `SimpleMovingAverageOptions` and one configurable trailing-SMA algorithm, descriptor version `1.0.0`, options/output schema `1.0`, and alignment identifier `trailing-window-endpoint`. No separate SMA-2/3/5 algorithms are added. The private 34-limb accumulator and integer-rational ties-to-even converter use no production BigInteger dependency. Capacity and update-order proofs, independent oracle tests, versioned resource formulas, and Windows benchmarks are recorded in the T4 numerical spec. Correct-rounding tests pass bitwise; T4.2 commit `6f816be0af597a5791940944530fed6dc37590dd` passed independent numerical and implementation review.

## T4.3 — Integration and scientific validation

Implemented focused public-API integration coverage for identity/SMA-1/2/3/5 and larger windows; full complex frequency response including negative lobes and their pi phase shift; no phase assertion at nulls; even-window Nyquist cancellation; analytic constant/ramp/impulse/step; FFT output count, resolution, interval/units, identity equivalence, and coherent same-length endpoint-aligned spectral comparison; harmonic regression/reconstruction; local/original/fractional coordinate evaluation; snapshot/JSON/evaluation; explicit extrapolation; endpoint residual arithmetic; and bitwise prefix invariance for ordinary, mixed-scale, subnormal, and signed-zero data.

Added `samples/TensorSpace.Scientific.Smoothing.Consumer`, which generates a deterministic baseline/trend/multitone/perturbation signal, reports all four configurations and numerical diagnostics, and round-trips the SMA-5 snapshot. It needs no external data, network, dependencies, or application domain.

Local validation on Windows used SDK `11.0.100` and runtime `10.0.15`: Release build succeeded with 0 warnings/errors; tests passed Core 34, SignalProcessing 307, Serialization.Json 24 (365 total, 0 failed/0 skipped); all three 1.0.0 packages packed; and the example ran. Focused integration cases passed 24 SignalProcessing and 1 Serialization.Json. Example maxima were amplitude error `6.661338147750939e-16`, relative amplitude error `5.0968326394569154e-14`, wrapped phase error `6.755707104844078e-14`, and reconstruction RMS `3.240705123665367e-15`. Provisional independent scientific review found no blocking production numerical or architectural defects. Hosted Windows/Linux CI for implementation SHA `66a63f85e6e3f9dfa72b62b3c467a2c93604ab42` remains unverified because Actions run/job data could not be retrieved; no hosted pass is claimed. No production numerical implementation or model schema changed.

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
- The T4.2 exact 34-limb superaccumulator and integer-rational ties-to-even converter are implemented. The capacity/update proof, independent oracle evidence, representative Windows benchmarks, and version-1 SMA budgets are recorded in the numerical specification; independent T4.2 numerical and implementation review passed.
- T4.3 phase tests must compare the full complex response, include positive/negative lobes, and omit assertions at nulls.
- T4.1 independent review approved the implementation/validation commits and authorized T4.2. The user-provided T4.2 independent numerical and implementation approval authorizes T4.3. T4.3 does not change T4.2 work-budget formula/version or exact arithmetic.

## Compatibility and stop condition

The T4.3 additions are tests, a console consumer, and documentation; no production numerical implementation, Core type, FFT/harmonic/model contract, serialization schema, assembly dependency, or package boundary changes. Smoothing configuration and coordinate offset remain consumer-owned beside persisted harmonic models. Stop after the T4.3 full Release, package, and Windows/Linux validation gates and request independent scientific and implementation review. Do not begin T4.4 until explicitly authorized.

T4.4 backlog, not started: additional independently derived exact-bit fixtures; halfway cases immediately above/below boundaries and negative halfway cases; non-power-of-two windows; significand carry across exponent boundaries; reproducible benchmark harness/script; final work/memory estimate review; clean external NuGet consumer validation; final Windows/Linux release validation. Additional provisional-review findings: direct FFT attenuation fixtures for SMA-2/SMA-3 plus a spectral-null fixture; direct original-versus-smoothed harmonic fit comparison after transforming results to a common original-coordinate reference; automated residual harmonic amplitude/phase assertions against `1-H(f)`; and explicit documentation of fixture-specific analytical tolerances.
