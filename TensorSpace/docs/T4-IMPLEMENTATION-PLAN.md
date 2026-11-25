# T4 Smoothing — Implementation Plan

**Status:** T4.0 proposal only. No T4.1/T4.2 production work may begin until independent architecture review approves T4.0.

## T4.0 — Architecture and numerical design (current)

- Review Core data/result/context/budget/descriptor contracts, preprocessing transformations, FFT/spectral contracts, harmonic fit/result contracts, architecture/roadmap/ADRs/migration history.
- Deliver the five T4 design documents and four proposed ADRs; update architecture, roadmap, and migration history without changing existing contracts or algorithms.
- Propose a trailing endpoint-aligned output and residual, explicit input-index offset, finite/uniform input policy, stable IDs/errors, and exact-accumulator numerical direction.
- Stop for independent architecture review. T4.1 is not authorized by completing this document task alone.

**Acceptance gate:** review and explicitly resolve the open decisions below, approve or amend all four ADRs, and authorize T4.1. No algorithm code is part of T4.0.

## T4.1 — Common contracts and identity (after approval)

Implement approved `ISignalSmoother`, `IdentitySmoother`, immutable `SmoothingResult`/`SmoothingDiagnostics`, and `SmoothingErrorCodes` in `TensorSpace.SignalProcessing.Smoothing`. Identity copies values exactly by sharing immutable input where allowed, returns zero endpoint-aligned residual, offset 0, and preserves uniform interval/value units. Add stable descriptor ID/version/schema and cancellation/budget/error tests. Do not implement SMA in this milestone unless the approved review explicitly changes scope.

## T4.2 — Trailing Simple Moving Average

Implement immutable positive-window `SimpleMovingAverageOptions` and configurable trailing SMA; no separate SMA-2/3/5 algorithms. Validate finite uniform input, exact output count/alignment, and all-or-nothing residual/result. Prototype the accepted numerical method first. For the proposed exact fixed-limb rolling accumulator, derive capacity from binary64 representation and maximum supported count; prove no accumulator overflow, implement ties-to-even rational mean rounding (including subnormals), and test against an independent oracle. Do not ship until numerical review accepts measured results and worst-case errors. Finalize versioned operation estimates and cancellation/time checkpoints before output allocations.

## T4.3 — Integration and scientific validation

Use only public smoothing results in FFT/harmonic integration tests. Confirm transformed data use local output indices, unchanged interval, shortened-record frequency resolution, and explicit mapping back to original endpoint indices. Validate frequency response, attenuation/nulls, phase delay, endpoint effects, and causal prefix invariance. Do not alter FFT or harmonic contracts or automatically compensate/undo smoothing.

## T4.4 — Final hardening and release gate

Review API/error/version compatibility, immutable ownership, extreme values, residual overflow, cancellation/time/budget boundaries, package metadata/dependency graph, docs, and all regressions. Run clean external NuGet consumer validation and full Release builds/tests on Windows and Linux; report exact evidence and limitations. Only then consider a release gate; this plan grants no implementation approval in advance.

## Proposed identifiers, errors, and execution estimates

Stable IDs proposed in `T4-SMOOTHING-CONTRACTS.md`; `AlgorithmDescriptor.Version` begins `1.0`, options/output schema `1.0`, capability `Transform`. New errors use the `smoothing.*` namespace: invalid axis, nonfinite input, window exceeds input, cancellation, budget exceeded, time exceeded, numerical failure. Window <=0 is rejected by immutable options construction.

Proposed work-estimate basis, to be fixed before T4.1/4.2: identity `3*N` sample visits (validation, output/residual construction phases); SMA `4*N` sample visits (validation, initialization/update/output/residual phases), with checked wide arithmetic. The exact superaccumulator performs a fixed number of limb operations per add/remove; `MaxIterations` is a coarse operation work bound consistent with preprocessing, not a CPU instruction cap. Tests cover exact estimate boundary and overflow. If implementation traversal differs, adjust formula and schema/spec before release rather than undercount.

Proposed extra-memory estimate: Identity `2*outputCount*sizeof(double) + fixed overhead` (temporary residual and immutable ownership); SMA `4*outputCount*sizeof(double) + fixed overhead + bounded accumulator scratch` (temporary smoothed/residual plus immutable series ownership). It excludes input and runtime/GC allocations and is conservative, not process-wide. The implementation must account for actual `SampledSeries` copy/ownership behavior and use checked arithmetic before allocation. Estimates are versioned and tests verify exact boundaries.

Cancellation/time checks are planned at initial validation, each sample-validation/update/output/residual loop iteration, between phases, before result/series construction, and immediately before success. Synchronous allocation or CLR operations are not preemptible. A failure at any checkpoint returns no `SmoothingResult`.

## Open decisions for independent review

1. Approve endpoint labeling (`j+w-1`) and endpoint residual `inputEndpoint-output`, rather than centered or window-start labeling.
2. Approve storing offset/valid-range metadata in SignalProcessing diagnostics/result only, with unchanged Core `TimeAxis`; confirm local FFT/harmonic coordinates and external remapping requirements are sufficient.
3. Approve strict rejection of all nonfinite observations regardless of `SampledSeries`/`NumericContext` permissive policies; no missing-data behavior in T4.
4. Approve the exact fixed-width superaccumulator and correctly rounded divide as the intended SMA strategy, or select a simpler algorithm with explicit error bounds and mixed-scale evidence.
5. Approve stable IDs, descriptor version, options/output schema values, exact error strings, constructor-vs-result validation split, and whether identity's zero residual is required (this design says yes).
6. Approve coarse work/memory estimate formulas or require alternative conservative counts after implementation profiling.
7. Confirm a clean external NuGet consumer test should reference the released package artifacts (not project references) and how cross-platform evidence is to be recorded.

## Compatibility and stop condition

All additions are additive inside the existing SignalProcessing assembly. No Core type, current transformation, FFT, harmonic fit/model, serialization format, assembly reference, or package boundary changes. If alignment needs an origin field on `TimeAxis`, that is a separate breaking Core proposal and blocks T4 rather than being added silently. Stop after T4.0 and await independent review; do not start T4.1.
