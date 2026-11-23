# TensorSpace — Roadmap

## T0 Foundation (1–2 focused weeks)
Create .NET 10 solution, Core project, tests, CI, immutable sampled-series types, numeric context, metadata, ADRs. **Gate:** build/test on Windows and Linux, with validation tests and no finance dependencies.

## T1 Signal processing (2–3 weeks)
Implement detrending, windowing, spectral analysis, peak selection, and integrated diagnostics. T1.1–T1.5 implementation is complete; final milestone review remains. **Gate:** recover identifiable known frequencies, verify complete-solution tests/CI, and document numerical limitations and edge cases.

## T2 Harmonic fitting (2–3 weeks)
Implement fixed-frequency harmonic regression, phase/amplitude extraction, bounded frequency refinement if justified, reconstruction. **Gate:** reference fixtures pass; failure diagnostics are reliable.

## T3 Model contracts and packaging (1–2 weeks)
Versioned model descriptor, fit/predict snapshots, integration package, examples. **Gate:** Aetherion CLI invokes TensorSpace without source duplication.

## Deferred
Wavelets, adaptive oscillators, coupled systems, symbolic regression, general tensor algebra. Prioritize only after experiment evidence.
