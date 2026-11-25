# T3 Model Contracts — Specification

**Status:** T3.0–T3.4 are accepted. T3.1–T3.3 passed independent review; T3.4 passed the Windows/Linux Release and package validation recorded in `migration-log.md`.

## 1. Contract goals

A model snapshot must identify a mathematical model without relying on C# type names, assembly names, or the observations that produced it. It must be immutable, versioned independently from the fitting algorithm, validate its invariants, and remain usable as a coefficient-only object after the training series is discarded.

Keep these existing contracts:

- `NumericResult<T>` for runtime failures and warnings.
- `AlgorithmDescriptor` for algorithm ID/implementation version/capability/sampling and option/output schemas.
- `SampledSeries`/`TimeAxis` for training data and units.
- `HarmonicFitOptions`, `FittedHarmonicComponent`, `HarmonicFitResult`, `HarmonicFitDiagnostics` for T2 fitting.

No T2 numerical behavior or existing public field is to be changed.

## 2. Versioned descriptor

The immutable `HarmonicModelDescriptor` has these fields:

| Field | Meaning |
|---|---|
| `FamilyId` | Stable family identifier, initially `tensorspace.signal-model`. |
| `ModelTypeId` | Stable model type identifier, initially `tensorspace.harmonic.fixed-frequency`; never a CLR name. |
| `SchemaVersion` | Model-snapshot contract major/minor, currently exactly `1.0`; there is no schema patch field. Separate from algorithm version. |
| `CapabilityIds` | Immutable, ordinal-sorted stable tokens such as `evaluate.scalar` and `evaluate.batch`; not `AlgorithmCapability` values. |
| `CoordinateSystemId` | `tensorspace.sample-index-from-training-start.v1`. |
| `CoefficientConventionId` | `tensorspace.harmonic.centered-cosine-sine.v1`. |
| `RequiredFeatures` | Immutable stable feature IDs necessary to interpret this snapshot. Unknown required features make a consumer reject it. |

Descriptor identity is mandatory and algorithm identity is not part of it. Descriptor values use stable lowercase ASCII tokens. Arrays that represent sets are copied and normalized to ordinal order; arrays that represent model components preserve caller frequency order. Schema 1.0 supports exactly the fixed-frequency model type, the centered cosine/sine convention, the sample-index-from-training-start coordinate system, and the declared scalar/batch evaluation capabilities. Schema 1.0 defines no required-feature tokens, so its required-feature collection must be empty. Unknown capabilities/features and unsupported IDs are rejected, not ignored.

Schema and implementation versions answer different questions:

- **Schema version**: Can this consumer parse the snapshot fields and preserve their meaning?
- **Algorithm implementation version**: Which fitting implementation produced optional fit provenance?

A consumer must reject any model type, unsupported schema major/minor, coordinate/coefficient convention, capability, or required feature it cannot interpret. The T3.1 implementation supports only two-part `Version(1, 0)`; versions with a build/revision component and all other major/minor pairs are rejected. Algorithm version is absent when there is no fit provenance; when present, an unknown algorithm version does not reinterpret or invalidate recognized model parameters.

## 3. Immutable parameter snapshot

`HarmonicModelParameters` contains:

- `TrainingSampleCount` (`N > 0`).
- `CenterSampleIndex = (N-1)/2`, stored explicitly for portability and validated against `N`.
- `SampleInterval` (finite and positive) and `SampleIntervalUnit` (nonblank; trimmed per Core's unit contract and otherwise preserved).
- `ValueUnit` (nonblank; trimmed per Core's unit contract and otherwise preserved).
- `InterceptAtCenter` (finite).
- Optional `LinearTrendSlopePerSample` (finite when present).
- Ordered immutable harmonic coefficient pairs: `FrequencyCyclesPerSample`, `CosineCoefficient`, and `SineCoefficient` (all finite; each frequency is unique and strictly between 0 and 0.5).

The equation remains exactly:

`u = sampleIndex - CenterSampleIndex`

`y(u) = InterceptAtCenter + (LinearTrendSlopePerSample ?? 0)*u + Σ(a_j*cos(2*pi*f_j*u) + b_j*sin(2*pi*f_j*u))`.

The linear trend coefficient is in value-unit per sample. Frequency is cycles/sample. No physical-time or phase-origin conversion is implicit. Model component order is preserved and is not sorted on construction/import.

A model parameter component should contain only frequency and cosine/sine coefficients. Amplitude `hypot(a,b)` and center phase `atan2(-b,a)` are derived fit-report values, not independent parameters; serialization must not store conflicting values as authoritative coefficients. The existing `FittedHarmonicComponent` remains a fit report with derived amplitude/nullable phase.

`HarmonicModelSnapshot` composes a descriptor and parameters plus optional immutable `HarmonicFitProvenance`. Construction validates supported descriptor IDs, center equals `(N-1)/2`, and any provenance agrees with sample count, interval/unit, numerical rank/parameter count, and conditioning policy. Its absence means provenance is unavailable, not that a default/zero diagnostic was measured.

## 4. Fit provenance versus training artifacts

### Model parameters

Only the parameter fields above are required to evaluate the model. The snapshot does not retain or require the original `SampledSeries`, windowed observations, FFT output, or database record.

### Fit provenance and numerical diagnostics

`HarmonicFitProvenance` is a portable immutable projection of every current `HarmonicFitDiagnostics` value: a copied `AlgorithmDescriptor`; sample count, interval and unit, center, parameter count, numerical rank, rank tolerance, condition number, conditioning policy, solver name/version, and copied warnings. This complete projection preserves actual current diagnostics without coupling the model snapshot to the T2 diagnostics implementation or storing training artifacts. When converting a `HarmonicFitResult`, copy all values exactly. Do not invent a timestamp, random seed, frequency-discovery source, or omitted statistic. A snapshot authored without an actual fit may omit provenance; no default algorithm identity or fit diagnostics are generated.

If a later requirement needs a source-data identifier/hash, define privacy, determinism, and schema implications first. Do not store original observations by default.

### Training artifacts

`HarmonicFitResult` remains the training report containing immutable reconstructed/residual `SampledSeries`, residual RMS, residual degrees of freedom, and fit diagnostics. These artifacts are not necessary for function evaluation and are excluded from `HarmonicModelSnapshot` and portable JSON by default. If a separate artifact bundle becomes necessary, it must be independently immutable/versioned and opt-in; it must not be required to load a model.

T3.1 adds `HarmonicFitResult.ToModelSnapshot()` as a public extension method, leaving the T2 result contract unchanged. The conversion copies parameter/provenance values and does not keep a reference to the fit result or training series.

## 5. Validation and error semantics

Parameter/constructor validation follows existing Core patterns and throws `ArgumentException`, `ArgumentOutOfRangeException`, or `ArgumentNullException` for malformed direct inputs. A well-formed but unsupported model type, schema version, capability, required feature, coordinate system, or coefficient convention throws `NotSupportedException`; this makes compatibility failure distinct from malformed input. T3.1 does not implement a portable-data importer. T3.3 import failures are planned to return `NumericResult<HarmonicModelSnapshot>` with a stable `model.*` code and actionable message, without leaking parser/vendor exception text.

Proposed stable model errors:

- `model.invalid_snapshot`
- `model.unsupported_model_type`
- `model.unsupported_schema_version`
- `model.unsupported_feature`
- `model.invalid_coordinate`
- `model.extrapolation_not_allowed`
- `model.numerical_failure`
- `model.cancellation_requested`
- `model.resource_budget_exceeded`
- `model.time_budget_exceeded`
- `model.serialization_failure`

Unknown CLR names, assembly names, arbitrary type discriminators, malformed array lengths, nonfinite values, invalid/duplicate frequencies, inconsistent center references, invalid units, or incompatible conventions are never accepted as success. Do not silently clamp, normalize, sort, regularize, or refit imported coefficients.

## 6. Compatibility policy

- Model type IDs are stable and never inferred from implementation names.
- Schema major changes may alter/remove fields or meaning and are rejected unless a named migration is implemented.
- Schema minor changes are additive only: new fields must be optional with specified defaults or listed as a required feature that older readers reject. Existing field meanings and order/conventions cannot change.
- Nonsemantic documentation clarifications do not change the schema version.
- Reading older supported minor versions is allowed using documented defaults; missing required fields fail.
- Algorithm version identifies provenance and can change independently of schema; the recognized model equation and convention govern evaluation.
- Existing `HarmonicFitResult` T2 schema remains unchanged. Model snapshots have their own schema lifecycle.

## 7. Consumer support check

Before evaluation, a typed harmonic consumer verifies:

1. Exact family/type IDs: `tensorspace.signal-model` and `tensorspace.harmonic.fixed-frequency`.
2. Exactly the supported two-part schema version `1.0`; reject other majors, minors, or versions with build/revision parts.
3. Exactly the supported coordinate and coefficient-convention IDs.
4. Only the declared `evaluate.scalar` and `evaluate.batch` capability IDs; reject duplicates and unknown values.
5. Empty required-feature set in schema 1.0; reject every unknown/nonempty required-feature set.
6. Finite, internally consistent parameter values, units, and optional provenance.

For neutral JSON import, unsupported types/versions return the stable errors above. No reflection lookup, type activation, plugin registry, or fallback-to-harmonic behavior is allowed.