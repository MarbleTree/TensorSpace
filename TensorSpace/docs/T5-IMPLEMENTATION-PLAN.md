# T5 Descriptive Analysis — Implementation Plan

**Status:** Proposed sequence only. Every implementation gate is blocked on independent approval of T5.0. No T5.1 work is authorized by this document.

## Decision status

- **Accepted existing contracts:** all T0–T4 APIs, numerical behavior, versions and resource formulas remain unchanged; .NET 10 and the existing three-package graph are retained.
- **Proposed:** the milestone ordering, boundaries, dependencies and measurable gates below are planning proposals, not implementation authorization.
- **Alternatives considered:** replacing existing regression, making new assemblies/dependencies, starting all analyses in parallel, and optimizing rolling computations before evidence; prefer existing SignalProcessing APIs and a reviewable gated sequence.
- **Unresolved:** T5.0 API/numerical questions and whether T5.4 should follow T5.1 immediately or remain in the serial sequence are listed in the design docs and at the end here.
- **Deferred:** package publication, release tags, robust statistics, additional derivative/turning algorithms, forecasting and all explicitly excluded scope remain deferred.

## Global boundaries

- Preserve all accepted T0–T4 public contracts, outputs, package references and resource formulas. Target .NET 10 and extend only `TensorSpace.SignalProcessing`; no new production dependency/project/package.
- Implement only approved contracts in `T5-ANALYSIS-CONTRACTS.md`; do not resolve open numerical/API choices by coding assumptions.
- Each milestone begins with an approved scoped API and numerical specification, then tests derived from independent expectations, implementation, targeted/full validation, independent review, and explicit gate acceptance before the next dependent milestone.
- All algorithms are descriptive. No forecasts, inferred future turning points, finance semantics, smoothing selection, frequency refinement or model selection.
- Every milestone retains stable `analysis.*` errors, immutable results, descriptors/versioning, explicit units and alignment, deterministic failure, context cancellation/time/budget handling, and all-or-nothing publication.

## Proposed order and gates

### T5.1 — Descriptive statistics
**Depends on:** independent T5.0 approval, including metric availability, units, signed zero, numeric failure, numerical algorithm and resource formula.

**Boundary:** count, min, max, range, arithmetic mean, population/sample variance and standard deviation, RMS, mean absolute deviation about the arithmetic mean, net change. Finite input; spacing-independent metrics accept uniform/timestamp axes. No quantiles or robust/shape statistics.

**Implementation constraints:** use a reviewed method per statistic. Never use raw-moment subtraction. Exact/faithfully scaled mean strategy must be proven. Reuse T4 exact accumulator only after reviewed internal extraction and unchanged T4 bitwise/regression/resource-v1 evidence. Use centered scaled sum-of-squares for variance/RMS; preserve enough exponent information to detect finite result despite overflowing intermediate. Undefined sample metrics for `N<2` are explicitly unavailable. Numerical range failure is an operation failure.

**Acceptance:** independently derived exact/rational and analytical fixtures; constants/ramps/mixed scales/extremes/subnormals/signed zero; finite/nonfinite/empty/minimum length; numerical stability, metric-unit, availability/error, immutable ownership, cancellation and exact work/memory-boundary tests; no T4 behavior/formula change; targeted tests and all 405 existing regressions pass.

### T5.2 — Differences and derivative estimates
**Depends on:** T5.1 contracts/test infrastructure; independent approval of formulas, output-series API and coordinate metadata.

**Boundary:** causal backward raw first/second differences and separately named divided-difference estimates. No padding, future reads, forward/central/higher-order schemes.

**Acceptance:** ramp and quadratic analytical cases; exact finite-difference sinusoid gain/phase; explicit finite-difference-vs-derivative labeling, units and locations; mixed-scale/maximum/subnormal/overflow and nonzero-underflow tests; minimum N and counts; mapping composition after SMA; causal prefix invariance; T4 smoothing not modified; resource/cancellation and regression gates.

### T5.3 — Trend analysis
**Depends on:** T5.1 summary metrics and the existing T2 centered regression contract; independent acceptance of rolling reuse and R-squared behavior.

**Boundary:** endpoint change/slope, global centered OLS with fit intercept/slope/residual RMS/R-squared, optional thresholded direction only if approved; trailing complete-window OLS. Reuse T2 `HarmonicRegressor.Fit` with empty frequencies and trend enabled for both global and each trailing window. Initial rolling approach is O(Nw), not a new unreviewed recurrence. T1 `SignalPreprocessor.DetrendLinear` is an independent test reference, not a second solver.

**Acceptance:** independently derived line/ramp/quadratic/constant fixtures; compare T2-backed global trend to T1 detrending output; centered versus endpoint slopes; physical/sample units; constant R-squared unavailable; rolling alignment and prefix stability; rank/minimum samples; scaled residual/R-squared; operation-wide aggregate T2 work preflight and peak-memory enforcement; shared cancellation and remaining time across windows; no forecasting claim.

### T5.4 — Observed turning points
**Depends on:** independent approval of exact plateau equality, representative and confirmation policy. No runtime dependency on T5.2/T5.3.

**Boundary:** strict extrema and exact flat plateaus only, with no prominence, thresholds, minimum separation or prediction.

**Acceptance:** monotone/constant/strict/plateau/endpoint/equal-zero fixtures; exact location-versus-confirmation-versus-availability assertions; prefix comparisons limited to confirmed points; mapped coordinates after SMA; deterministic chronological ordering; finite-input/count/resource/cancellation behavior.

### T5.5 — Spectral, harmonic and residual descriptions
**Depends on:** T5.1 statistics; independent approval of T1 PSD normalization reuse, explicit value-unit input, band edges, zero-energy states, and no fit `R²` absent source identity.

**Boundary:** describe existing `SpectrumResult`, T2 harmonic components and T2/T4 residuals only. No FFT, frequency refinement, fit, residual-noise classification or additive component-energy assumption.

**Acceptance:** independent Parseval fixtures for rectangular and tapered windows, DC/even-N Nyquist and one-sided interior factors; center-bin band boundaries/ties/overlap; zero-energy and DC period unavailable states; units, leakage/record resolution/window effects; harmonic nonorthogonality case; residual statistics agree with T5.1 and existing RMS; public API integration and budget/cancellation failures.

### T5.6 — Scientific integration and release
**Depends on:** T5.1–T5.5 independently accepted and implementation gates passed.

**Boundary:** integration examples, resource review, reproducible benchmarks, package dependency check and compatibility/release review. No package publication or new algorithm family.

**Acceptance:** all analytical/stability/causality/coordinate/unit/resource suites; complete Release build and all existing plus new tests on Windows and Linux; all three packages remain .NET 10 and dependency IDs/versions unchanged; scientific examples use only public API; clean isolated external NuGet consumer builds/runs; no new dependencies; independent cross-platform architecture/numerical review; roadmap/log and package READMEs accurately describe shipped capability. Report hardware/runtime and benchmark methodology; make no arbitrary speed guarantee.

## Review gates and stop conditions

1. T5.0 independent architecture and numerical design approval authorizes only a separately scoped T5.1 task.
2. Each later milestone has a review gate before dependent implementation; a gate does not authorize later milestones implicitly.
3. Any changed T0–T4 behavior, T4 work/memory formula, package dependency, API/unit/coordinate convention, or unresolved numeric policy stops implementation for a revised design approval.
4. Release gate requires independently derived numerical oracles; the production implementation cannot serve as its own oracle.
5. No release tag, package publication, or Aetherion behavior change is included.

## Open sequencing question

T5.4 is independent of T5.2/T5.3 except for shared input/result conventions; it may be implemented after T5.1 if review wishes to parallelize. The recommended single stream remains T5.1 -> T5.2 -> T5.3 -> T5.4 -> T5.5 -> T5.6 to minimize unreviewed contract churn and preserve a simple reviewable sequence.
