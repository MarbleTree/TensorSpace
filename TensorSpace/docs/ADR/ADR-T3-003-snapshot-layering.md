# ADR-T3-003: Separate model parameters, fit provenance, and training artifacts

- **Status:** Proposed; independent approval required before T3.1
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

T2 `HarmonicFitResult` contains coefficients, diagnostics, reconstruction/residual series, RMS, and degrees of freedom. A persisted/evaluable model needs the coefficients and coordinate metadata, but not the original observations or residual arrays. Mixing all values into one persisted result would couple model evaluation to a particular training run and inflate portable snapshots.

## Proposed decision

Use separate immutable semantic layers:

1. `HarmonicModelParameters`: only the intercept, optional slope/sample, ordered `(frequency, cosine coefficient, sine coefficient)` pairs, training sample count/center, interval/unit, and value unit required to define evaluation.
2. `HarmonicModelSnapshot`: model descriptor + parameters + optional fit provenance/diagnostics. Reuse existing `HarmonicFitDiagnostics` when its fields remain sufficient; diagnostics absence means unknown, never zero.
3. `HarmonicFitResult`: continues to own T2 reconstructed/residual `SampledSeries`, RMS, degrees of freedom, and warnings as training artifacts. These are excluded from the minimal snapshot by default.

A snapshot conversion from a successful fit copies only parameter/provenance fields and does not retain the `SampledSeries` or `HarmonicFitResult`. The model component schema stores only independent coefficients; amplitude and phase remain derived fit-report values.

## Alternatives

- Persist the entire `HarmonicFitResult`: rejected because evaluation would appear to require or carry training artifacts and schema changes would couple analysis outputs to model parameters.
- Persist only a generic parameter dictionary: rejected because it loses type safety and makes numerical validation less explicit.
- Copy diagnostics into multiple new equivalent diagnostic classes: rejected unless a concrete serialization evolution need arises; reuse existing immutable diagnostics first.

## Consequences

- A model can be evaluated after original observations are discarded.
- Fit quality/provenance remains inspectable without being mistaken for model parameters.
- Training artifacts may be omitted from JSON and recalculated only by an explicitly separate operation that has training data.
- Any future training-artifact package must be optional and independently versioned.

## Review questions

- Are current `HarmonicFitDiagnostics` fields sufficient as fit provenance, or is an explicitly versioned provenance wrapper needed now?
- Should snapshots without fit diagnostics be constructible in T3.1, or only supported as a later import case?