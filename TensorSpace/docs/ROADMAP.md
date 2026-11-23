# TensorSpace — Roadmap

## T0 Foundation (1–2 focused weeks)
Create .NET 10 solution, Core project, tests, CI, immutable sampled-series types, numeric context, metadata, ADRs. **Gate:** build/test on Windows and Linux, with validation tests and no finance dependencies.

## T1 Signal processing (2–3 weeks)
Implement detrending, windowing, spectral analysis, peak selection, and integrated diagnostics. T1.1–T1.5 implementation is complete; final milestone review remains. **Gate:** recover identifiable known frequencies, verify complete-solution tests/CI, and document numerical limitations and edge cases.

## T2 Harmonic fitting (2–3 weeks)
T2.0 architecture and numerical design is approved. T2.1 fixed-frequency QR contracts/solver, T2.2 scaling/rank/conditioning, T2.3 immutable reconstruction/residual diagnostics, and T2.4 T1-candidate handoff/execution hardening are implemented; T2.4 is awaiting independent review. Do not begin T2.5 before approval. Frequency refinement, model-order selection, and forecasting remain out of scope. **Gate:** independent reference fixtures pass and failures/conditioning are explicit.

## T3 Model contracts and packaging (1–2 weeks)
Versioned model descriptor, fit/predict snapshots, integration package, examples. **Gate:** Aetherion CLI invokes TensorSpace without source duplication.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
