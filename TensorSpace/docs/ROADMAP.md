# TensorSpace — Roadmap

## T0 Foundation (1–2 focused weeks)
Create .NET 10 solution, Core project, tests, CI, immutable sampled-series types, numeric context, metadata, ADRs. **Gate:** build/test on Windows and Linux, with validation tests and no finance dependencies.

## T1 Signal processing (2–3 weeks)
Implement detrending, windowing, spectral analysis, synthetic generators and diagnostics. **Gate:** recover identifiable known frequencies and document edge cases.

## T2 Harmonic fitting (2–3 weeks)
Implement fixed-frequency harmonic regression, phase/amplitude extraction, bounded frequency refinement if justified, reconstruction. **Gate:** reference fixtures pass; failure diagnostics are reliable.

## T3 Model contracts and packaging (1–2 weeks)
Versioned model descriptor, fit/predict snapshots, integration package, examples. **Gate:** Aetherion CLI invokes TensorSpace without source duplication.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
