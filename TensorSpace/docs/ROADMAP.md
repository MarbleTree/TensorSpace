# TensorSpace — Roadmap

## T0 Foundation (1–2 focused weeks)
Create .NET 10 solution, Core project, tests, CI, immutable sampled-series types, numeric context, metadata, ADRs. T0 is accepted. **Gate passed:** build/test on Windows and Linux, with validation tests and no finance dependencies.

## T1 Signal processing (2–3 weeks)
Implement detrending, windowing, spectral analysis, peak selection, and integrated diagnostics. T1.1–T1.5 implementation is complete and T1 is accepted. **Gate passed:** identifiable-frequency fixtures, complete-solution tests/CI, and documented numerical limitations and edge cases.

## T2 Harmonic fitting (2–3 weeks)
T2.0 architecture and numerical design is approved. T2.1 fixed-frequency QR contracts/solver, T2.2 scaling/rank/conditioning, T2.3 immutable reconstruction/residual diagnostics, T2.4 T1-candidate handoff/execution hardening, and T2.5 final numerical validation are implemented. The final release gate passed on Windows and Linux for commit `e1cda07e0eb54ad797b072e1567d3cf3ad12015b`; T2 is complete. Fixed frequencies, numerical conditioning, synchronous cancellation limits, and estimated resource budgets remain documented limitations. **Gate passed:** independent fixtures, explicit failures/conditioning, and cross-platform CI.

## T3 Model contracts and packaging (1–2 weeks)
T3.0 architecture/specification was approved with refinements separating mandatory model identity from optional fit provenance and defining exact schema compatibility. T3.1 harmonic descriptors, immutable parameter/snapshot contracts, portable provenance projection, and T2 conversion passed independent review. T3.2 deterministic scalar/batch evaluation passed independent review; GitHub Actions run 19 passed the 247-test Release suite on Windows and Linux. T3.3's optional `TensorSpace.Serialization.Json` adapter, fixed/versioned JSON envelope, bounded import options, and public-API console consumer passed independent review. GitHub Actions run 21 passed the Release build and 265 tests on both Windows and Linux. T3.4 numerical/serialization hardening and package metadata/dependency checks passed GitHub Actions run 23 on Windows and Linux (273 tests per platform; all three packages packed). **T0–T3 are accepted and form the baseline for T4.0.** The T3 release evidence is recorded in `migration-log.md`; no forecasting capability was added.

## T4 Signal smoothing
T4.0 is a design-only proposal for identity and configurable trailing SMA, immutable results/diagnostics, explicit warm-up/alignment, endpoint-aligned residuals, and Core execution-budget integration. It preserves existing algorithms/contracts and stays in SignalProcessing. T4.0 design documents and four ADR proposals are prepared; independent architecture review is the gate. **T4.1 is not authorized until T4.0 is approved.** Planned stages: T4.1 common contracts and identity; T4.2 SMA; T4.3 FFT/harmonic integration and scientific validation; T4.4 hardening and release gate. See the T4 documents for decisions, numerical strategy, and open questions.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
