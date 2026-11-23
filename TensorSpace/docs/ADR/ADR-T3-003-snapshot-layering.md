# ADR-T3-003: Separate model parameters, fit provenance, and training artifacts

- **Status:** Accepted for T3.1
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

T2 `HarmonicFitResult` contains coefficients, diagnostics, reconstruction/residual series, RMS, and degrees of freedom. A persisted/evaluable model needs the coefficients and coordinate metadata, but not the original observations or residual arrays. Mixing all values into one persisted result would couple model evaluation to a particular training run and inflate portable snapshots.

## Decision

Use separate immutable semantic layers:

1. `HarmonicModelParameters`: only the intercept, optional slope/sample, ordered `(frequency, cosine coefficient, sine coefficient)` pairs, training sample count/center, interval/unit, and value unit required to define evaluation.
2. `HarmonicModelSnapshot`: mandatory model descriptor + parameters + optional `HarmonicFitProvenance`. The descriptor contains no algorithm identity. Provenance is a portable projection of every current `HarmonicFitDiagnostics` field, including its actual algorithm descriptor and all measured numerical/solver diagnostics; absence means unknown, never zero.
3. `HarmonicFitResult`: continues to own T2 reconstructed/residual `SampledSeries`, RMS, degrees of freedom, and warnings as training artifacts. These are excluded from the minimal snapshot by default.

A snapshot conversion from a successful fit copies only parameter/provenance values and does not retain the `SampledSeries` or `HarmonicFitResult`. Caller-authored parameters may omit provenance; the library never supplies default algorithm identity or fabricated diagnostics. The model component schema stores only independent coefficients; amplitude and phase remain derived fit-report values.

## Alternatives

- Persist the entire `HarmonicFitResult`: rejected because evaluation would appear to require or carry training artifacts and schema changes would couple analysis outputs to model parameters.
- Persist only a generic parameter dictionary: rejected because it loses type safety and makes numerical validation less explicit.
- Retain `HarmonicFitDiagnostics` directly in the model snapshot: rejected because it couples the snapshot contract to T2's diagnostic type and its future evolution, and its internal construction boundary is unsuitable for a separate portable reader. The projection preserves every current field without retaining training artifacts.

## Consequences

- A model can be evaluated after original observations are discarded.
- Fit quality/provenance remains inspectable without being mistaken for model parameters.
- Training artifacts may be omitted from JSON and recalculated only by an explicitly separate operation that has training data.
- Any future training-artifact package must be optional and independently versioned.

## Future compatibility refinement

- `HarmonicFitProvenance` uses the model snapshot schema version. If it later needs an independent lifecycle, define an explicit provenance schema rather than silently extending this projection.
- Snapshots without fit provenance are supported for manually authored parameters; future importers must not fabricate missing provenance.
