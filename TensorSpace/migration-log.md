# TensorSpace Migration / Development Log

## 2026-11-22 — Design baseline v0.1
- Architecture and research plan drafted; **no implementation claimed**.
- Next action: T0 foundation, tests, contracts and CI.

## 2026-11-23 — T0 foundation implementation
- Created `.NET 10` TensorSpace solution (`TensorSpace.slnx`) with `TensorSpace.Core` and `TensorSpace.Core.Tests`.
- Added shared build settings (`Directory.Build.props`), `.editorconfig`, and CI workflow for Windows/Linux restore/build/test.
- Implemented immutable core foundation types for T0: `TimeAxis`, `SampledSeries`, `NumericContext`, `NumericBudget`, `AlgorithmDescriptor`, `NumericResult<T>`, and warnings/policies/capabilities metadata.
- Added synthetic deterministic cosine fixture generator and known-answer tests.
- Added architecture boundary tests to ensure TensorSpace.Core remains independent from finance/infrastructure domains.
- Validation complete: `dotnet build TensorSpace.slnx` succeeded and `dotnet test TensorSpace.slnx -c Release` passed (23/23 tests).

## 2026-11-23 — T0.1 foundation hardening
- Clarified missing-data semantics in `SampledSeries` by separating `MissingValuePolicy` (NaN/missing observation handling) from new `InfiniteValuePolicy` (infinite numerical value handling).
- Strengthened `NumericResult<T>` access semantics: success/failure payloads are now guarded (`Value` only on success, `ErrorCode/ErrorMessage` only on failure) with `TryGetValue`/`TryGetError` helpers.
- Hardened `TimeAxis` accessors to prevent silent misuse: `SampleInterval`/`SampleIntervalUnit` now throw for timestamped axes; `TryGetUniformSampleInterval` added for explicit branching.
- Added explicit enum validation for all public enum inputs in `SampledSeries`, `NumericContext`, and `AlgorithmDescriptor`.
- Expanded deterministic synthetic fixture tests to cover frequency units, Nyquist boundary behavior, zero amplitude, and invalid parameter rejection.
- Updated numerical/test documentation with reproducibility, seed, and tolerance policies.

### T0.1 compatibility note (breaking behavior)
- `MissingValuePolicy` enum values changed from non-finite semantics to missing-observation semantics (`RejectMissing` / `AllowMissing`).
- Callers that previously used `AllowNonFinite` for infinity acceptance must now set `InfiniteValuePolicy.AllowInfinity` explicitly.
- `TimeAxis` timestamped axes no longer expose sentinel uniform values; uniform-only properties now throw when misused.
- `NumericResult<T>` no longer exposes success/failure fields interchangeably; misuse now throws explicit `InvalidOperationException`.

### Validation
- Local build: `dotnet build TensorSpace.slnx` ✅
- Local tests: `dotnet test TensorSpace.slnx -c Release` ✅ (34/34 passed)
- GitHub Actions TensorSpace CI: ✅ active workflow, latest run successful on both `windows-latest` and `ubuntu-latest`.

### Architectural questions for review
- Should missing observations remain represented by `double.NaN` in v0.1, or should TensorSpace adopt an explicit observation-mask type in a future milestone?
- Should `InfiniteValuePolicy.AllowInfinity` remain supported in Core, or be removed/restricted to avoid undefined downstream numerical behavior?

## Log template
Date / milestone / commit / change / tests / deviations / decisions / next steps.
