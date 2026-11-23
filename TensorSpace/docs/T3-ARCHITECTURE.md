# T3 Model Contracts — Architecture

**Status:** T3.0 proposal for independent architectural review. No T3 production API, package, or implementation is included. T3.1 is blocked until approval.

## 1. Purpose and boundary

T3 defines a stable way to retain, evaluate, and optionally exchange fitted mathematical models through TensorSpace public contracts. It does not turn TensorSpace into an application framework. The library remains a general-purpose .NET 10 numerical library and must not depend on Aetherion, finance, forecasting strategies, databases, remote services, UI frameworks, or domain-specific business logic.

T2 supplies fixed-frequency harmonic regression. T3 should expose its resulting mathematical function independently of the training observations, keep fit diagnostics and training artifacts distinguishable from parameters, and let a host explicitly evaluate that function at coordinates supplied by the caller.

T3 is not a forecast feature. Evaluation outside the training interval is mathematical extrapolation and must require explicit caller intent. TensorSpace will not create future coordinates, estimate predictive uncertainty, or claim extrapolation accuracy.

## 2. Reviewed baseline

- `TensorSpace.Core` owns immutable `SampledSeries`/`TimeAxis`, `NumericResult<T>`, `NumericWarning`, `NumericContext`, `NumericBudget`, and `AlgorithmDescriptor`.
- `TensorSpace.SignalProcessing` references Core and Math.NET Numerics 5.0.0. It owns `TensorSpace.SignalProcessing.Harmonic`, including fit options, fixed-frequency components, fit results, diagnostics, and the rank/conditioning policy.
- `HarmonicFitResult` currently contains the fitted coefficients and options together with reconstructed and residual `SampledSeries`, residual RMS, degrees of freedom, and diagnostics. It is an in-memory fit report, not yet a portable model snapshot.
- `AlgorithmDescriptor` already carries a stable algorithm ID, implementation `Version`, capability, sampling assumption, and options/output schema labels. Its implementation version is not a model-snapshot schema version.
- The solution currently has only Core and SignalProcessing production assemblies. SignalProcessing has a Core project reference and a Math.NET package reference; Core has no external package reference. CI builds/tests the .NET 10 solution on Windows and Ubuntu with warnings as errors.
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
TensorSpace.Serialization.Json (optional adapter; only if/when T3.3 approves it)
```

The arrows indicate that the lower package references the package above it. Core does not reference SignalProcessing or serialization. SignalProcessing does not reference a serializer. An optional `TensorSpace.Serialization.Json` adapter references the harmonic contracts and a JSON implementation; console applications may use in-memory snapshots without it. Do not add a package merely to host examples.

### Public API placement

Propose immutable harmonic-specific types in the existing `TensorSpace.SignalProcessing.Harmonic` namespace: `HarmonicModelDescriptor`, `HarmonicModelParameters`, `HarmonicModelSnapshot`, `HarmonicFitProvenance` (or a small wrapper around existing diagnostics), `HarmonicModelEvaluator`, `HarmonicEvaluationOptions`, and `HarmonicEvaluationResult`. These names and exact signatures are proposals, not existing APIs.

Reuse `AlgorithmDescriptor`, `HarmonicFitDiagnostics`, `FittedHarmonicComponent` where their semantics fit, and Core's result/context/budget types. Do not introduce a universal `IModel<T>`, plugin registry, reflection-based loader, serializer interface in Core, or duplicated unit/axis abstraction. The model coefficient component should store only its actual parameters (frequency, cosine coefficient, sine coefficient); amplitude and phase remain derived fit-report fields and are recomputed/validated rather than treated as independent model parameters.

## 4. Identity, versions, and compatibility

Use stable, lowercase, namespaced string identifiers independent of CLR names. Proposed initial IDs:

- family: `tensorspace.signal-model`
- model type: `tensorspace.harmonic.fixed-frequency`
- coefficient/phase convention: `tensorspace.harmonic.centered-cosine-sine.v1`
- coordinate system: `tensorspace.sample-index-from-training-start.v1`
- frequency unit: `cycles-per-sample`

The type ID identifies the mathematical family, not a C# namespace or class. Renaming a CLR type must not change serialized identity.

`HarmonicModelDescriptor` should contain family/type IDs, model schema version (major/minor), the existing `AlgorithmDescriptor` (algorithm ID and implementation version), stable model capability IDs, the convention IDs, and explicit evaluator compatibility requirements. The model schema version governs the snapshot structure and meaning. `AlgorithmDescriptor.Version` identifies the fitting implementation and is provenance; it is not a schema version. An implementation version may change without changing the model schema if coefficients retain exactly the same interpretation. A semantic change to the model equation or coordinate convention requires a new convention/model type or incompatible schema change.

A consumer accepts a snapshot only if it recognizes the model type, a supported schema version, the coordinate and coefficient conventions, and every required feature/capability. An unknown model type, unsupported major version, or unknown required feature fails explicitly; it must never be guessed from the payload shape. A different or unknown algorithm implementation version does not by itself prevent evaluating recognized parameters; it must be retained as provenance and may affect reproducibility claims.

## 5. Snapshot layers

Keep three concepts distinct:

1. **Model parameters** — the minimum immutable values needed to evaluate the function: intercept at center; optional centered linear-trend slope; ordered fixed-frequency coefficient pairs; training sample count and center reference; sample interval/unit; input value unit; and convention/coordinate IDs. No observations are required.
2. **Fit provenance and diagnostics** — the algorithm descriptor/implementation version and measured T2 diagnostics such as numerical rank, rank threshold, condition number, conditioning policy, and warnings. Reuse existing immutable `HarmonicFitDiagnostics` where compatible; do not invent absent values or add a wall-clock timestamp/random seed merely to make metadata look complete. This layer may be optional for externally authored parameter snapshots, but a snapshot produced from a T2 fit should carry it.
3. **Training artifacts** — reconstructed and residual series, residual RMS, and residual degrees of freedom. These describe the particular fit run, are not needed to evaluate the mathematical function, and remain on the existing immutable `HarmonicFitResult` (or a separately named artifact type only if later API use requires it). They are not serialized into the minimal model snapshot by default.

Propose `HarmonicModelSnapshot` as an immutable aggregate of descriptor, model parameters, and optional fit provenance. A conversion from `HarmonicFitResult` must copy only those values and diagnostics, not retain the original series or training artifact arrays. Preserve all existing T2 result fields and behavior; T3 additions are additive.

## 6. Evaluation boundary

Use caller-supplied, zero-based **sample-index coordinates** measured in samples from the first training observation. Allow finite fractional coordinates. For every coordinate `x`, compute `u = x - (trainingSampleCount - 1)/2` and evaluate the documented T2 equation. The sample interval and unit remain metadata; no timestamp origin exists on a uniform `TimeAxis`, so physical-time conversion is never implicit.

Scalar and batch entry points use the same numerical core. Batch inputs are copied/validated before a success result is exposed; outputs preserve input order, including repeated coordinates, and are immutable. A batch failure returns no partial successful output. An empty batch returns an immutable empty successful result. Scalar failures and batch failures use `NumericResult<T>` and stable `model.*` codes.

Coordinates in `[0, trainingSampleCount-1]` are accepted by default. A caller must explicitly select an extrapolation policy to evaluate outside this interval. That policy only allows mathematical evaluation; result metadata and documentation must not call it a forecast or imply predictive accuracy. No “future coordinate” generator is part of the API.

Reject nonfinite coordinates and unrepresentable intermediate/final values explicitly. Use scaled/compensated contribution accumulation consistent with T2, do not clamp or alter coefficients. Check cancellation/time during coordinate validation and per-coordinate/per-component work. Estimate work and additional memory before batch output allocation using a versioned, conservative formula; reject over-budget work/memory with stable errors. A `CancellationToken` cannot interrupt one BCL trigonometric call; check immediately around significant loops/calls. Detailed equations and numerical limitations are in `T3-EVALUATION-SPEC.md`.

## 7. Serialization and integration

The model contracts remain serializer-neutral. Define a JSON-compatible portable envelope with explicit format version, model family/type IDs, model schema version, algorithm provenance, required features, coordinate/parameter conventions, units, finite numeric parameters, and optional fit diagnostics. The JSON adapter is a separate optional package; it does not add JSON attributes or serializer dependencies to Core/SignalProcessing types.

Unsupported type/schema/required features, malformed structure, inconsistent center/sample-count metadata, duplicate or invalid frequencies, NaN, and infinities are explicit import failures. Use no CLR type names, assembly-qualified names, arbitrary type activation, database, network, or plugin mechanism. The full compatibility and deterministic-format policy is specified in `T3-SERIALIZATION-SPEC.md`.

A domain-neutral console example is specified in that document and the plan. It uses `HarmonicRegressor`, converts the successful fit to a model snapshot, optionally serializes/restores through the adapter, then calls the proposed evaluator using explicit coordinates. It does not copy fitting code.

## 8. Execution and numerical constraints

- Keep T2's fixed-frequency and centered-phase conventions exactly.
- Preserve the full-rank requirement and conditioning diagnostics as provenance. Snapshot conversion must not refit, regularize, refine frequencies, clamp, or silently change coefficients.
- Validate snapshot invariants at construction and again at untrusted import boundaries. Return stable failures for imported-data/runtime failures; constructor misuse may follow existing argument-exception patterns.
- Evaluation must fail rather than report success with NaN/Infinity. Report finite-but-poorly-conditioned fits as their existing policy specifies; a snapshot does not upgrade identifiability.
- Repeatability is promised for identical values/options and compatible TensorSpace/.NET/math-library versions, not cross-version bitwise equality. Serialization byte determinism is separately scoped to one adapter/schema version.
- Evaluation at large/fractional coordinates has phase argument-reduction and double-precision limits. Document them; T3.2 must add independent large-coordinate fixtures and define when a result must fail.
- Fixed-frequency model evaluation outside the training interval is not a validated forecast. No confidence intervals, future sample generation, nonlinear refinement, or model-order selection is included.

## 9. ADRs and review gate

Proposed ADRs are `ADR/ADR-T3-001-model-assembly-boundary.md`, `ADR/ADR-T3-002-coordinate-semantics.md`, `ADR/ADR-T3-003-snapshot-layering.md`, and `ADR/ADR-T3-004-json-compatibility.md`. They are proposals; independent approval is required before T3.1.

## 10. Unresolved review questions

1. Approve Option C and defer a shared `TensorSpace.Models` abstraction until a second model family demonstrates common needs?
2. Approve the proposed model family/type/convention IDs and schema major/minor policy?
3. Approve sample-index coordinates, fractional evaluation, in-range default, and explicit-only mathematical extrapolation?
4. Approve storing fit diagnostics as optional provenance while excluding training artifacts from snapshots?
5. Approve a separate optional JSON adapter package, forward-compatible unknown optional fields, and rejection of unknown required features?
6. What finite default payload limit should the T3.3 JSON adapter use, and should callers be able to override it?
7. Should model snapshots preserve additional provenance (e.g. source candidate list) when the current fit result does not provide it? T3 must not fabricate such provenance.

No T3.1 implementation is authorized until these decisions receive review.