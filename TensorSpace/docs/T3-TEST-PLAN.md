# T3 Model Contracts — Test Plan

**Status:** T3.1–T3.3 tests are accepted. T3.4 hardening passed GitHub Actions run 23 on Windows/Linux for commit `96b007f20b11090b512bc13bddfc7e228c06b628`: Core 34, SignalProcessing 216, JSON adapter 23 (273 total per platform), with 0 skipped and 0 build warnings/errors. All three Release packages packed successfully on both platforms.

## Test principles

- Derive expected values independently from the documented model equation; never call the production evaluator to generate its own expected output.
- Keep T2 fitting and T3 evaluation separate in tests: compare snapshots to T2 outputs, then evaluate fixed coefficient fixtures at supplied coordinates.
- Every numeric fixture states coordinate conventions, units, tolerances, and whether a value is exact or approximate.
- Every runtime failure asserts `IsSuccess == false`, stable `model.*` code, and useful message; do not access `Value` on failure.
- Verify immutable snapshots/results, input nonmutation, deterministic repeated results, and no success-shaped NaN/Infinity.
- Test explicit opt-in extrapolation separately from in-training evaluation; never treat it as a forecast accuracy test.

## T3.1 descriptor and snapshot tests

1. Stable family/type/convention/coordinate IDs are exact, lowercase, and unrelated to CLR type/assembly names.
2. Model schema major/minor is independent of optional `HarmonicFitProvenance.AlgorithmDescriptor.Version`; manually authored parameters have no fabricated provenance.
3. Descriptor accepts exactly two-part schema version `1.0` and the fixed-frequency model type; rejects unsupported major/minor versions, versions with build/revision components, unsupported coordinate/coefficient conventions, unknown/duplicate capabilities, and nonempty/unknown required features.
4. Parameter validation covers `N`, center `(N-1)/2`, sample interval/unit, value unit, finite intercept/trend/coefficients, frequencies in `(0,0.5)`, exact duplicate frequencies, and preserved caller order.
5. Odd/even N fixtures verify center index (integer/half integer) and centered coefficient convention; no absolute timestamp is fabricated.
6. Convert independently known T2 fits to snapshots and compare all coefficients, frequency units, trend, axis metadata, and every field of the portable provenance projection exactly as expected.
7. Snapshot remains sufficient after original `SampledSeries` and fit result references are released; no original observations or training artifacts are required for its parameter object.
8. Mutate constructor source arrays/lists after construction; snapshot arrays remain immutable and unchanged. Ensure reconstruction/residual artifacts remain separate on `HarmonicFitResult`.
9. Unsupported model type/schema/convention/required feature yields explicit failures; unknown algorithm version is retained as provenance only when parameter semantics are recognized.

T3.1 has 26 focused snapshot/provenance tests. The full local Release suite result is recorded in `../migration-log.md`; T3.4 retains the final cross-platform release gate.

## T3.2 evaluation tests

Implemented in `HarmonicModelEvaluatorTests` (23 focused tests passing): analytic intercept/trend and single/multiple-tone fixtures; odd/even centers; fractional coordinates; non-unit interval metadata with cycles/sample semantics; training bounds including adjacent representable coordinates; explicit extrapolation and warning; nonfinite inputs; immutable, ordered outputs; empty/all-or-nothing batches; phase reduction and the `2^52` threshold; finite zero, maximum, and subnormal results; overflow rejection; exact scalar/batch parity and repeatability; cancellation/time limits; and exact work/memory budget boundaries. The full Release suite is the T3.2 completion check and is recorded in `migration-log.md`.

### Known-answer and coordinate semantics

- Intercept-only and intercept-plus-trend models at center, first/last training sample, and independently chosen off-grid fractional sample indices.
- Single/multiple centered cosine/sine pairs with known coefficients, including odd/even training count and non-unit sample intervals; confirm the evaluator uses sample index and does not implicitly rescale frequencies by `DeltaT`.
- Independently calculate values using `u = x - (N-1)/2`; test caller coordinate order and repeated values.
- Compare scalar and batch outputs exactly for identical inputs on the same runtime; no cross-platform bitwise trigonometric guarantee is made.

### Bounds, errors, and numerical range

- Closed training bounds `[0,N-1]` accepted; one representable step outside rejected by default; the same coordinates accepted only with explicit extrapolation option and accompanied by explicit extrapolation semantics.
- Nonfinite coordinates, invalid options, wrong model convention, corrupted snapshot, and invalid units fail explicitly.
- Empty batch succeeds with empty immutable output; single/batch invalid coordinate fails all-or-nothing without partial success.
- Test very large positive/negative/fractional coordinates, phase-cycle precision threshold, large trends, finite representable output, and unrepresentable phase/contribution/final output. No silent clamp or coefficient change.
- Test near-DC/Nyquist and close fixed frequencies retain T2 conditioning limitations and do not refine frequencies.
- Verify immutable coordinate/value arrays and preservation of original coordinate ordering/duplicates.

### Execution limits and determinism

- Pre-cancelled call; cancellation while validating coordinates, evaluating components, and constructing output.
- Time budget at entry, loop work, and immediately before return.
- Pin work/memory estimate v1 formulas; exact equality accepted, one-unit/one-MiB-below rejected before allocating batch output; estimate overflow fails explicitly.
- Deterministic repeated scalar and batch results for identical snapshot/options/context; no random source or implicit coordinate generation.

## T3.3 serialization and integration tests

Implemented in `HarmonicModelJsonTests` (18 existing focused tests accepted): deterministic BOM-free UTF-8 property order; exact bitwise round trips for signed zero and subnormal parameters and diagnostics; component/unit/order preservation; optional and actual provenance handling; unknown algorithm-version retention; compatible future format minor optional fields; malformed/duplicate/missing fields; unsupported format/model/schema/convention/features/capabilities; invalid units/frequencies/duplicates/nonfinite values and contradictory provenance; payload/depth/component limits including exact 1,024 component capacity; configurable option validation; and assembly-boundary checks. The public-API console sample builds and runs. Windows/Linux GitHub Actions run 21 passed Core 34, SignalProcessing 213, and adapter 18 tests (265 total per platform).

- JSON writer repeated byte-for-byte output for identical snapshots under the same adapter/schema version; fixed property ordering and stable array ordering. (Implemented.)
- Round-trip exact model IDs, schema versions, center/sample count, intervals/units, value unit, ordered frequencies, finite coefficients, absent/present optional fit provenance (including algorithm descriptor and all diagnostics), warnings, signed zero, and subnormals. (Implemented.)
- Import invalid/malformed payloads, NaN/Infinity extensions, nonfinite diagnostics, unsupported format/model/schema/convention, unknown required features, missing required fields, duplicate frequencies, mismatched center, inconsistent diagnostics, oversized/deep JSON, and excess component count; assert stable error codes and no partial object.
- Test supported older minor defaults and compatible newer minor optional fields; reject major mismatch and unknown required semantics. Verify ignored unknown optional fields are not promised to survive forwarding.
- Verify no `System.Type`/assembly names, arbitrary polymorphism, or executable content is present; no database/network dependency.
- Build/run the minimal console integration sample using public packages only; prove a serialized/restored model evaluates without source observations and without copied fitting logic.
- T3.4 additionally tests optional string arrays and warning collections against payload limits, unknown extension nesting against depth limits, malformed escapes and unpaired Unicode, duplicate fields at nested objects, unknown required features, output larger than the default import cap, and canonical byte equality after import/export. Failure helpers verify that no partial snapshot is accessible.

## T3.4 release-gate tests

- Compare large-coordinate phase results with an independently computed exact binary-product remainder; include a frequency not exactly representable in binary and document the conservative `2^52` rejection boundary without promising accuracy immediately below it.
- Exercise large positive/negative cancellation, mixed-scale intercept/trend/harmonic terms, subnormal harmonic output, maximum finite output, and exact scalar/batch parity.
- Verify all distributable NuGet package IDs, versions, README inclusion, metadata, and declared dependency edges from Release artifacts.
- Full solution Release build and all tests on `windows-latest` and `ubuntu-latest` for the exact release commit.
- Report Core, SignalProcessing (including Harmonic), and adapter test totals separately on each platform; require zero failures/skips and zero compiler/analyzer warnings under warnings-as-errors.
- Check public API compatibility against T2 (no removed or reinterpreted T2 members); inspect package dependency graph for cycles and forbidden application-specific references.
- Exercise the complete fit -> snapshot -> serialize -> restore -> explicit evaluation flow with independent known-frequency and coefficient fixtures, deterministic repeatability, and clear extrapolation labels.

T3.4 release-gate outcome: all items passed in GitHub Actions run 23 and the local Release suite; package IDs, versions, README inclusion, and nuspec dependency edges were inspected from the generated packages. See `../migration-log.md` for exact run links, totals, package graph, and the hosted-runner warning.

## Acceptance rule

No tolerance may be loosened merely to pass. If a proposed schema or compatibility rule is inconsistent, stop at the relevant review gate and update its ADR/spec before implementation. T3.0 itself is documentation-only; T3.1 starts only after independent architectural approval.