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
T4.0 design and T4.1 implementation passed independent reviews. T4.2 commit `6f816be0af597a5791940944530fed6dc37590dd` passed independent numerical and implementation review and authorized T4.3. T4.3 implementation `66a63f85e6e3f9dfa72b62b3c467a2c93604ab42` passed provisional independent scientific review with no blocking production numerical or architectural defects. Local Windows Release build, all 365 regression tests, the scientific consumer example, and all three NuGet packs passed. **Final T4.3 acceptance remains pending hosted Windows/Linux CI verification against that exact implementation commit.** Workflow/job details could not be retrieved; see the migration log. T4.4 is not started and remains gated on final T4.3 acceptance and explicit authorization. Its existing hardening work plus additional FFT, harmonic-comparison, residual-response, and fixture-tolerance findings are recorded in the T4 plans.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
