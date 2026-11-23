# T3 Model Contracts — Architecture

**Status:** T3.0 architecture approved; T3.1 and T3.2 passed independent review. T3.3 implements the approved optional JSON adapter and public-API consumer example; it will stop for independent review after validation.

## 1. Purpose and boundary

T3 defines a stable way to retain, evaluate, and optionally exchange fitted mathematical models through TensorSpace public contracts. It does not turn TensorSpace into an application framework. The library remains a general-purpose .NET 10 numerical library and must not depend on Aetherion, finance, forecasting strategies, databases, remote services, UI frameworks, or domain-specific business logic.

T2 supplies fixed-frequency harmonic regression. T3 should expose its resulting mathematical function independently of the training observations, keep fit diagnostics and training artifacts distinguishable from parameters, and let a host explicitly evaluate that function at coordinates supplied by the caller.

T3 is not a forecast feature. Evaluation outside the training interval is mathematical extrapolation and must require explicit caller intent. TensorSpace will not create future coordinates, estimate predictive uncertainty, or claim extrapolation accuracy.

## 2. Reviewed baseline

- `TensorSpace.Core` owns immutable `SampledSeries`/`TimeAxis`, `NumericResult<T>`, `NumericWarning`, `NumericContext`, `NumericBudget`, and `AlgorithmDescriptor`.
- `TensorSpace.SignalProcessing` references Core and Math.NET Numerics 5.0.0. It owns `TensorSpace.SignalProcessing.Harmonic`, including fit options, fixed-frequency components, fit results, diagnostics, and the rank/conditioning policy.
- `HarmonicFitResult` currently contains the fitted coefficients and options together with reconstructed and residual `SampledSeries`, residual RMS, degrees of freedom, and diagnostics. It is an in-memory fit report, not yet a portable model snapshot.
- `AlgorithmDescriptor` already carries a stable algorithm ID, implementation `Version`, capability, sampling assumption, and options/output schema labels. Its implementation version is not a model-snapshot schema version.
- At the T3.0 baseline the solution had only Core and SignalProcessing production assemblies. T3.3 adds the optional `TensorSpace.Serialization.Json` adapter, which references SignalProcessing and uses the .NET 10 BCL serializer; SignalProcessing retains its Core reference and Math.NET dependency, and Core remains serializer-free. CI builds/tests the .NET 10 solution on Windows and Ubuntu with warnings as errors.
- Reviewed the accepted `docs/ADR/0001-core-boundaries.md`, which requires domain-independent .NET class libraries and keeps finance, I/O, persistence, UI, HTTP, and LLM dependencies out of Core/algorithm modules. T3.0 adds proposed ADRs that refine model-contract, coordinate, snapshot, and serialization boundaries without changing that baseline.

T2's required behavior remains unchanged: fixed caller-supplied frequencies in cycles/sample, centered coordinate `u = sampleIndex - (N-1)/2`, coefficient equation `a*cos(2*pi*f*u) + b*sin(2*pi*f*u)`, nullable derived phase `atan2(-b,a)`, explicit rank and condition diagnostics, finite results, and immutable outputs.

## 3. Recommended assembly strategy

### Alternatives

| Option | Benefits | Costs / risks | Assessment |
|---|---|---|---|
| **A. Generic model contracts in Core; harmonic evaluation in SignalProcessing** | One common descriptor/snapshot vocabulary could serve several model families; applications can reference Core contracts. | No second model family demonstrates the abstraction yet. Core would acquire model-lifecycle contracts and compatibility surface that are not needed by its current data/numeric primitives. A generic model interface risks conflating model identity with algorithm identity. | Do not choose for T3.1. Revisit when at least one additional family needs the same stable contract. |
| **B. New `TensorSpace.Models` assembly** | A named home for shared model types; potential boundary for several model families. | Adds assembly/package/versioning cost now. If it references SignalProcessing while SignalProcessing converts fit results into its types, a cycle appears; avoiding it requires separate mapper packages or moving more code. One model family does not justify this framework. | Defer. No new Models assembly in T3. |
| **C. Harmonic-specific contracts in SignalProcessing; optional separate serialization adapter** | Keeps model math beside the implementation and preserves the existing Core <- SignalProcessing direction. No generic abstraction is imposed. Serializer dependencies remain optional and outside numerical assemblies. | A later second family may reveal shared contracts and require a carefully versioned extraction. Consumers that want JSON reference one additional package. | **Recommend.** Smallest stable boundary consistent with today's code and the explicit portability requirement. |

### Proposed dependency graph

```text
TensorSpace.Core
	  ^
	  |
TensorSpace.SignalProcessing (Harmonic fit, model snapshot, evaluation)
	  ^
	  |
TensorSpace.Serialization.Json (optional adapter; approved and implemented in T3.3)
```

The arrows indicate that the lower package references the package above it. Core does not reference SignalProcessing or serialization. SignalProcessing does not reference a serializer. The optional `TensorSpace.Serialization.Json` adapter references SignalProcessing and uses the BCL JSON implementation; console applications may use in-memory snapshots without it. The consumer example remains a sample project, not a production package.

### Public API placement

Use immutable harmonic-specific types in the existing `TensorSpace.SignalProcessing.Harmonic` namespace: `HarmonicModelDescriptor`, `HarmonicModelParameters`, `HarmonicModelComponent`, `HarmonicModelSnapshot`, optional `HarmonicFitProvenance`, and the T3.2 evaluator contracts. The descriptor identifies the model only; fitting-algorithm identity is optional provenance and is never fabricated for caller-authored parameters.

Reuse Core's `AlgorithmDescriptor`, `NumericResult<T>`, context/budget, and immutable data conventions. Use `HarmonicFitDiagnostics` only as the source for the portable `HarmonicFitProvenance` projection; do not retain the T2 diagnostics object in a snapshot. Do not introduce a universal `IModel<T>`, plugin registry, reflection-based loader, serializer interface in Core, or duplicated unit/axis abstraction. The model coefficient component stores only frequency and cosine/sine coefficients; amplitude and phase remain derived fit-report fields.

## 4. Identity, versions, and compatibility

Use stable, lowercase, namespaced string identifiers independent of CLR names. The approved IDs are:

- family: `tensorspace.signal-model`
- model type: `tensorspace.harmonic.fixed-frequency`
- coefficient/phase convention: `tensorspace.harmonic.centered-cosine-sine.v1`
- coordinate system: `tensorspace.sample-index-from-training-start.v1`
- frequency unit: `cycles-per-sample`

The type ID identifies the mathematical family, not a C# namespace or class. Renaming a CLR type must not change serialized identity.

`HarmonicModelDescriptor` contains only family/type IDs, model schema version (major/minor), stable model capability IDs, coordinate/coefficient convention IDs, and required-feature IDs. It does not contain `AlgorithmDescriptor`. This implementation supports exactly model schema `1.0`, type `tensorspace.harmonic.fixed-frequency`, coordinate ID `tensorspace.sample-index-from-training-start.v1`, coefficient convention `tensorspace.harmonic.centered-cosine-sine.v1`, and the two declared evaluation capability IDs. No required-feature IDs are defined in schema `1.0`; therefore only an empty required-feature set is supported. Unsupported family/type, schema major or minor, coordinate/convention, capability, or required feature is rejected; no shape-based fallback is allowed.

Algorithm identity/version belongs only to optional `HarmonicFitProvenance`. A model schema version governs snapshot structure and meaning; `AlgorithmDescriptor.Version` identifies the fitting implementation and is provenance. Algorithm version may change without changing the model schema if coefficients retain exactly the same interpretation. A semantic change to the model equation or coordinate convention requires a new convention/model type or incompatible schema change. T3.1 accepts only two-part schema versions (`major.minor`) and exactly `1.0`; future minor versions must be explicitly added to the supported set after compatibility review.

A consumer accepts a snapshot only if it recognizes the model type, a supported schema version, the coordinate and coefficient conventions, and every required feature/capability. An unknown model type, unsupported major/minor version, or unknown required feature fails explicitly; it must never be guessed from the payload shape. A different or unknown algorithm implementation version does not by itself prevent evaluating recognized parameters; when provenance exists, retain it as supplied and report its limits to reproducibility claims.

## 5. Snapshot layers

Keep three concepts distinct:

1. **Model parameters** — the minimum immutable values needed to evaluate the function: intercept at center; optional centered linear-trend slope; ordered fixed-frequency coefficient pairs; training sample count and center reference; sample interval/unit; input value unit; and convention/coordinate IDs. No observations are required.
2. **Fit provenance and diagnostics** — optional `HarmonicFitProvenance` contains a copy of the actual algorithm descriptor and a portable projection of every current `HarmonicFitDiagnostics` value: sample metadata, rank/parameter count, rank tolerance, condition number, conditioning policy, solver name/version, and warnings. The projection deliberately decouples the snapshot contract from future T2 diagnostic implementation changes while retaining all existing measured T2 diagnostics. It is not a duplicate algorithm identifier in the model descriptor. Do not invent absent values or add a wall-clock timestamp/random seed merely to make metadata look complete. Caller-authored parameter snapshots omit provenance unless the caller explicitly supplies truthful provenance.
3. **Training artifacts** — reconstructed and residual series, residual RMS, and residual degrees of freedom. These describe the particular fit run, are not needed to evaluate the mathematical function, and remain on the existing immutable `HarmonicFitResult` (or a separately named artifact type only if later API use requires it). They are not serialized into the minimal model snapshot by default.

`HarmonicModelSnapshot` is an immutable aggregate of descriptor, model parameters, and optional fit provenance. A conversion from `HarmonicFitResult` copies only those values and the portable diagnostic projection, not the result, original series, or training artifact arrays. Preserve all existing T2 result fields and behavior; T3 additions are additive.

## 6. Evaluation boundary

Use caller-supplied, zero-based **sample-index coordinates** measured in samples from the first training observation. Allow finite fractional coordinates. For every coordinate `x`, compute `u = x - (trainingSampleCount - 1)/2` and evaluate the documented T2 equation. The sample interval and unit remain metadata; no timestamp origin exists on a uniform `TimeAxis`, so physical-time conversion is never implicit.

Scalar and batch entry points use the same numerical core. Batch inputs are copied/validated before a success result is exposed; outputs preserve input order, including repeated coordinates, and are immutable. A batch failure returns no partial successful output. An empty batch returns an immutable empty successful result. Scalar failures and batch failures use `NumericResult<T>` and stable `model.*` codes.

Coordinates in `[0, trainingSampleCount-1]` are accepted by default. A caller must explicitly select an extrapolation policy to evaluate outside this interval. That policy only allows mathematical evaluation; result metadata and documentation must not call it a forecast or imply predictive accuracy. No “future coordinate” generator is part of the API.

Reject nonfinite coordinates and unrepresentable intermediate/final values explicitly. Use scaled/compensated contribution accumulation consistent with T2, do not clamp or alter coefficients. Check cancellation/time during coordinate validation and per-coordinate/per-component work. Estimate work and additional memory before batch output allocation using a versioned, conservative formula; reject over-budget work/memory with stable errors. A `CancellationToken` cannot interrupt one BCL trigonometric call; check immediately around significant loops/calls. Detailed equations and numerical limitations are in `T3-EVALUATION-SPEC.md`.

## 7. Serialization and integration

The model contracts remain serializer-neutral. T3.3 implements the `tensorspace.model-snapshot` JSON envelope in `TensorSpace.Serialization.Json`, with explicit format/model versions, model identity, required features, coordinate/parameter conventions, units, finite parameters, and optional fit provenance containing the supplied algorithm descriptor and complete diagnostic projection. The adapter does not add JSON attributes or serializer dependencies to Core/SignalProcessing types. It validates configurable import limits (defaults: 16 MiB, depth 32, 1,024 harmonics), and exposes only `NumericResult<T>`, model contracts, strings, and adapter-owned options.

Unsupported type/schema/required features, malformed structure, inconsistent center/sample-count metadata, duplicate or invalid frequencies, NaN, and infinities are explicit import failures. Use no CLR type names, assembly-qualified names, arbitrary type activation, database, network, or plugin mechanism. The full compatibility and deterministic-format policy is specified in `T3-SERIALIZATION-SPEC.md`.

A domain-neutral, compile-ready console example is implemented in `samples/TensorSpace.Serialization.Json.Consumer`. It uses public APIs to create `SampledSeries`, fit through `HarmonicRegressor`, convert the successful fit to a model snapshot, serialize/restore through the optional adapter, and call `HarmonicModelEvaluator` at explicit coordinates. It reports errors/warnings, units, and labels mathematical extrapolation. It does not copy fitting code.

## 8. Execution and numerical constraints

- Keep T2's fixed-frequency and centered-phase conventions exactly.
- Preserve the full-rank requirement and conditioning diagnostics as provenance. Snapshot conversion must not refit, regularize, refine frequencies, clamp, or silently change coefficients.
- Validate snapshot invariants at construction and again at untrusted import boundaries. Return stable failures for imported-data/runtime failures; constructor misuse may follow existing argument-exception patterns.
- Evaluation must fail rather than report success with NaN/Infinity. Report finite-but-poorly-conditioned fits as their existing policy specifies; a snapshot does not upgrade identifiability.
- Repeatability is promised for identical values/options and compatible TensorSpace/.NET/math-library versions, not cross-version bitwise equality. Serialization byte determinism is separately scoped to one adapter/schema version.
- Evaluation at large/fractional coordinates has phase argument-reduction and double-precision limits. The T3.2 evaluation specification documents these limits, including tested rejection at `abs(cycles) >= 2^52`.
- Fixed-frequency model evaluation outside the training interval is not a validated forecast. No confidence intervals, future sample generation, nonlinear refinement, or model-order selection is included.

## 9. ADRs and review gate

Approved T3 ADRs are `ADR/ADR-T3-001-model-assembly-boundary.md`, `ADR/ADR-T3-002-coordinate-semantics.md`, `ADR/ADR-T3-003-snapshot-layering.md`, and `ADR/ADR-T3-004-json-compatibility.md`. T3.3 implements the approved JSON adapter and remains gated on independent implementation review.

## 10. Remaining review questions

T3.0 architecture and the T3.1/T3.2 contract refinements are approved. T3.3 resolves its adapter and initial-limit decisions; remaining decisions belong to later milestones:

1. Which older/newer model schema minor versions, if any, should a future reader support beyond the currently implemented exact `1.0` contract?
2. Should model snapshots preserve additional provenance (e.g. source candidate list) when the current fit result does not provide it? TensorSpace must not fabricate such provenance.

T3.0 architecture approval authorized T3.1 only. Its required refinements were: model identity is mandatory and algorithm provenance optional; provenance is a complete portable projection of current T2 diagnostics; schema 1.0 rejects unsupported type, features, capabilities, and coordinate/coefficient conventions. T3.1 and T3.2 passed independent review. T3.3 implements only the approved adapter, compatibility rules, limits, and sample; it stops for independent review before any T3.4 work.
