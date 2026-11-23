# TensorSpace — Roadmap

## T0 Foundation (1–2 focused weeks)
Create .NET 10 solution, Core project, tests, CI, immutable sampled-series types, numeric context, metadata, ADRs. **Gate:** build/test on Windows and Linux, with validation tests and no finance dependencies.

## T1 Signal processing (2–3 weeks)
Implement detrending, windowing, spectral analysis, peak selection, and integrated diagnostics. T1.1–T1.5 implementation is complete; final milestone review remains. **Gate:** recover identifiable known frequencies, verify complete-solution tests/CI, and document numerical limitations and edge cases.

## T2 Harmonic fitting (2–3 weeks)
T2.0 architecture and numerical design is approved. T2.1 fixed-frequency QR contracts/solver, T2.2 scaling/rank/conditioning, T2.3 immutable reconstruction/residual diagnostics, T2.4 T1-candidate handoff/execution hardening, and T2.5 final numerical validation are implemented. The final release gate passed on Windows and Linux for commit `e1cda07e0eb54ad797b072e1567d3cf3ad12015b`; T2 is complete. Fixed frequencies, numerical conditioning, synchronous cancellation limits, and estimated resource budgets remain documented limitations. **Gate passed:** independent fixtures, explicit failures/conditioning, and cross-platform CI.

## T3 Model contracts and packaging (1–2 weeks)
T3.0 architecture/specification is approved with refinements separating mandatory model identity from optional fit provenance and defining exact schema compatibility. T3.1 harmonic descriptors, immutable parameter/snapshot contracts, portable provenance projection, and T2 conversion passed independent review. T3.2 deterministic scalar/batch evaluation passed independent review; GitHub Actions run 19 passed the 247-test Release suite on Windows and Linux. T3.3's optional `TensorSpace.Serialization.Json` adapter, fixed/versioned JSON envelope, bounded import options, and public-API console consumer passed independent review. GitHub Actions run 21 passed the Release build and 265 tests on both Windows and Linux. T3.4 numerical/serialization hardening and package metadata/dependency checks passed GitHub Actions run 23 on Windows and Linux (273 tests per platform; all three packages packed). T3 release validation is complete; independent final review remains. T3 does not add forecasting. **Gate:** independent final T3 review.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
