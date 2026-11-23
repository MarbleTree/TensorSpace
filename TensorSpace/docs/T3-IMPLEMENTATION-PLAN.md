# T3 Model Contracts — Implementation Plan

**Status:** T3.0 architecture approved with required refinements; T3.1, T3.2, and T3.3 passed independent review. T3.4 hardening, Release package checks, and GitHub Actions run 23 passed on Windows/Linux for commit `96b007f20b11090b512bc13bddfc7e228c06b628`. Stop for independent final T3 review.

## Governing decisions

Follow `T3-ARCHITECTURE.md`, `T3-MODEL-CONTRACTS.md`, `T3-EVALUATION-SPEC.md`, and `T3-SERIALIZATION-SPEC.md`. Proposed architecture: harmonic-specific contracts/evaluator in the existing `TensorSpace.SignalProcessing.Harmonic` namespace; no new general `Models` assembly; optional serializer adapter package only for JSON interop. Preserve Core/T1/T2 public behavior and mathematical conventions. Use .NET 10, immutable results, finite numerical contracts, stable `NumericResult<T>` failures, deterministic execution, and no finance/application dependency.

## T3.1 — Model descriptors and immutable snapshots

**Scope**
- Add stable model family/type IDs and a versioned `HarmonicModelDescriptor` that contains no fitting-algorithm identity; support exactly schema `1.0` in this implementation.
- Add immutable harmonic parameter/snapshot types sufficient to evaluate the model without original observations.
- Preserve `N`, `(N-1)/2` center, interval and unit, value unit, centered intercept, optional slope/sample, ordered fixed cycles/sample frequencies and cosine/sine coefficients, convention IDs, and optional `HarmonicFitProvenance` projection of all existing T2 diagnostics and actual algorithm identity.
- Map successful T2 fit results to snapshots additively; retain all current `HarmonicFitResult` properties and artifacts while copying algorithm identity only into optional fit provenance.

**Deliverables**
- Public contracts in existing SignalProcessing assembly; explicit constructor compatibility failures.
- Exact validation rules and the public `HarmonicFitResult.ToModelSnapshot()` extension method.
- Unit and compatibility tables updated with exact identifiers and schema major/minor.

**Tests**
- Constructor validation for null/empty units, sample count, center reference, nonfinite values, invalid/duplicate endpoint frequencies, component order, trend, and descriptor IDs/versions/features/capabilities/conventions. Test exact schema 1.0 acceptance and rejection of other majors/minors or 3-/4-part versions.
- Conversion from analytic T2 fit preserves coefficients/frequencies/order/units/center and every projected diagnostic without retaining or requiring source observations. Manually authored parameters have no provenance unless explicitly supplied.
- Immutable copied component/capability arrays; snapshot remains self-sufficient for later evaluation after input/result artifacts are released.
- Schema-version and unknown-required-feature compatibility checks, no CLR identifiers, and no forbidden assembly dependencies.

**Dependencies**: T2 contracts only; no T2 algorithm changes, no evaluator, no JSON package.

**Exclusions**: no forecast, coordinate generation, serializer, new Core API, universal model interface, new assembly, frequency refinement, or model-order selection.

**Acceptance**: approved names/IDs and exact 1.0 compatibility rules are implemented; every model parameter is finite and sufficient; optional provenance is a complete portable projection and never fabricated; an existing fit maps exactly with no T2 behavior change; focused and full Release tests pass. Independent review remains the milestone gate.

## T3.2 — Model evaluation and numerical validation

**Scope**
- Implement scalar and immutable batch evaluation at explicit sample-index coordinates using the T2 centered equation.
- Accept fractional coordinates; reject outside `[0,N-1]` by default; permit mathematical extrapolation only with an explicit option.
- Enforce finite checks, all-or-nothing batches, ordering/duplicate preservation, cancellation/time checks, and versioned work/memory preflight.
- Use safe phase computation and scaled/compensated accumulation; document when extreme phase precision cannot be guaranteed or must fail.

**Deliverables**
- `HarmonicModelEvaluator`, immutable `HarmonicEvaluationOptions`/result, stable `model.*` errors, exact version-1 estimate equations and limits.
- Scalar/batch numerical spec and example usage updates.

**Tests**
- Analytic in-range grid, center/first/last coordinates for odd/even N, fractional coordinates independently evaluated, non-unit interval metadata, intercept/trend/multiple tones, exact ordering and duplicates.
- Default boundary rejection; explicit extrapolation success marked as mathematical only; no automatic sample coordinates.
- Invalid NaN/Infinity coordinates; large and fractional coordinates; phase precision/overflow failures; finite maximum-scale and output-overflow cases; no successful NaN/Infinity.
- Batch empty/single/multiple and all-or-nothing failure; immutability and deterministic repeats.
- Cancellation before allocation and during coordinate/component evaluation; elapsed-time and exact work/memory boundary tests (equality accepted, one-unit/MiB-below rejected); estimate overflow handling.

**Dependencies**: T3.1 snapshot contract.

**Exclusions**: training/refitting, future-time generation, forecasting accuracy, confidence intervals, interpolation of measured observations, frequency refinement, derivatives/integrals unless separately approved.

**Acceptance**: known-answer evaluation agrees within documented tolerances; public errors are stable and actionable; outputs immutable and finite or fail; budgets/cancellation behave at defined boundaries; existing T0–T2 suites unchanged. T3.2 is implemented with 23 focused evaluator tests passing on Windows Release. The full Windows Release build succeeded with 0 warnings/errors; all solution tests passed (Core 34/34, SignalProcessing 213/213; total 247/247, 0 skipped). GitHub Actions run 19 passed Release build/tests for both Windows and Linux on the T3.2 commit; the T3.4 gate will validate its own final release commit.

## T3.3 — Serialization, packaging, and integration example

**Scope**
- Implement the approved JSON-compatible envelope in the optional `TensorSpace.Serialization.Json` assembly using .NET 10 BCL JSON; keep model contracts serializer-neutral.
- Validate model type/schema/features, required fields, all numeric invariants, input limits, and stable errors on import.
- Provide deterministic writer/reader with versioned compatibility behavior and preserve parameter double values/order/units.
- Add a domain-neutral console consumer sample using public fit, snapshot, optional serialization/restore, and explicit-coordinate evaluation APIs.
- Add the adapter, tests, and consumer example to the solution without adding a serializer dependency/reference to Core or SignalProcessing.

**Deliverables**
- `TensorSpace.Serialization.Json` with stable `HarmonicModelJson.Serialize`/`Deserialize`, explicit error codes, and immutable validated options (16 MiB, depth 32, 1,024 component defaults).
- Versioned portable envelope, deterministic UTF-8 output, exact finite-double round trip, validated optional provenance, and explicit compatible-minor handling.
- `samples/TensorSpace.Serialization.Json.Consumer`, compiling against public TensorSpace APIs; no database or network layer.

**Tests**
- Byte-deterministic repeated serialization; exact semantic/bit round-trip for finite values including signed zero and subnormals; component order and units preserved.
- Reject malformed JSON, missing required fields, nonfinite/invalid values, unsupported format/model/schema/convention/required feature, duplicate IDs/frequencies, inconsistent center/sample count, oversized/deep input, and contradictory diagnostics.
- Forward-compatible optional fields and legacy minor defaults; unknown required features rejected; unknown algorithm version retained as provenance when model semantics are recognized.
- Compile/run the console sample using package/public APIs only; no copied solver code or private implementation access.

**Dependencies**: T3.1 snapshot and T3.2 evaluator; serialization ADR approval.

**Exclusions**: databases, remote services, application DTOs, reflection activation, plugin discovery, custom binary formats, mandatory serializer dependency in Core/SignalProcessing.

**Acceptance**: import/export preserves the model function and exact finite parameter/provenance values; errors are explicit; deterministic output follows schema rules; optional package has only the SignalProcessing dependency direction and no cycle; sample consumes only public APIs. Release build passed with 0 compiler warnings/errors; tests passed Core 34/34, SignalProcessing 213/213, and Serialization.Json 18/18 (265 total, 0 skipped) locally and in GitHub Actions run 21 on Windows/Linux. The sample built and ran. T3.3 passed independent review.

## T3.4 — Final hardening and cross-platform release review

**Scope**
- Review all T3 contracts/implementation against approved ADRs/specifications, including API compatibility, units, schema evolution, finite behavior, warnings, and package boundaries.
- Extend evaluation and serializer regression coverage for near-limit phases, mixed-scale accumulation, invalid Unicode, large optional/warning fields, forwarding, and import/export limits without changing the model equation or compatibility policy.
- Package all distributable assemblies in Release, verify explicit package IDs/versions/readmes/metadata and inspect declared dependency relationships.
- Run full Release build/tests with warnings as errors on Windows and Linux; inspect package assets/dependency graph; update roadmap/migration log with actual evidence.
- Stop for independent T3 review; no T4 or forecasting work.

**Deliverables**
- Final migration log with test totals, exact commits and CI run links, package/dependency summary, limitations/deferred items.
- Reviewed README/example and current schema/version compatibility statements.

**Tests**
- All T0–T3 unit, numerical, integration, serialization, compatibility, determinism, cancellation, and budget tests.
- Independent exact-product phase references for large coordinates and a non-binary-exact frequency; large cancellation, mixed-scale intercept/trend/harmonic, and subnormal/max-finite cases; scalar/batch parity.
- Adversarial JSON tests for payload limits on optional string arrays and warning collections, nested unknown fields, invalid Unicode/escaping, duplicates at multiple levels, unsupported versions/features, serializer output larger than import defaults, and deterministic import/export.
- Both OS CI matrix jobs on the exact final commit; no code analyzer warnings.
- Package checks ensure all three library packages have intended IDs/version/README metadata and the dependency graph is `Serialization.Json -> SignalProcessing -> Core`, with MathNet only on SignalProcessing; no cycle, serializer reference from numerical assemblies, or application-specific dependency.

**Dependencies**: T3.1–T3.3 accepted; no unresolved correctness defect.

**Exclusions**: T4 work, model selection, bounded/nonlinear frequency refinement, forecasting, domain adapters.

**Acceptance**: all explicit tests and Windows/Linux gates passed; packages contain the intended metadata and dependencies; limitations and external warnings are recorded accurately. T3.4 validation is complete; independent final T3 review remains the release gate before any later milestone.

## Cross-milestone change control

- A change to model IDs, schema compatibility, coordinate semantics, serializer boundary, or extrapolation defaults requires ADR/spec review before implementation.
- Do not silently alter T2 coefficients, phase convention, fit result, or error behavior. Any new conversion must preserve values exactly or fail explicitly.
- Keep each milestone separately reviewable; no production implementation begins from this T3.0 document-only commit.