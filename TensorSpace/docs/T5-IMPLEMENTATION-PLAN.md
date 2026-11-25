# T5 Descriptive Analysis — Implementation Plan

**Status:** Serial sequence and architecture approved in principle; refinements recorded. Final T5.0 approval is requested. No T5.1 work is authorized by this document.

## Decision status

- **Accepted existing contracts:** all T0–T4 APIs, numerical behavior, versions and resource formulas remain unchanged; .NET 10 and the existing three-package graph are retained.
- **Review decisions incorporated:** metric availability/selections, exact statistics and difference arithmetic, slope-only trend results, turning-point value-bit preservation, and spectrum band bounds are fixed as described in the T5.0 numerical/contract documents.
- **Proposed:** milestone boundaries, dependencies and measurable gates below are design; final T5.0 approval is not implementation authorization.
- **Alternatives considered:** replacing existing regression, making new assemblies/dependencies, starting all analyses in parallel, and optimizing rolling computations before evidence; prefer existing SignalProcessing APIs and a reviewable gated sequence.
- **Remaining gates:** exact arithmetic/capacity proof for T5.1, then milestone-specific arithmetic/resource review gates below. The serial T5.1–T5.6 sequence is the accepted recommendation; no parallelization is proposed.
- **Deferred:** package publication, release tags, robust statistics, additional derivative/turning algorithms, forecasting and all explicitly excluded scope remain deferred.

## Global boundaries

- Preserve all accepted T0–T4 public contracts, outputs, package references and resource formulas. Target .NET 10 and extend only `TensorSpace.SignalProcessing`; no new production dependency/project/package.
- Implement only approved contracts in `T5-ANALYSIS-CONTRACTS.md`; do not resolve open numerical/API choices by coding assumptions.
- Each milestone begins with an approved scoped API and numerical specification, then tests derived from independent expectations, implementation, targeted/full validation, independent review, and explicit gate acceptance before the next dependent milestone.
- All algorithms are descriptive. No forecasts, inferred future turning points, finance semantics, smoothing selection, frequency refinement or model selection.
- Every milestone retains stable `analysis.*` errors, immutable results, descriptors/versioning, explicit units and alignment, deterministic failure, context cancellation/time/budget handling, and all-or-nothing publication.

## Proposed order and gates

### T5.1 — Descriptive statistics
**Depends on:** final T5.0 approval; T5.1 formulas, API selection shape, units, signed zero, underflow, numeric failure and version-1 resource formula are specified here and in the contracts/spec.

**Boundary:** count, min, max, range, arithmetic mean, population/sample variance and standard deviation, RMS, mean absolute deviation about the arithmetic mean, net change. Finite input; spacing-independent metrics accept uniform/timestamp axes. No quantiles or robust/shape statistics.

**Implementation constraints:** extract the private T4 exact accumulator/mean converter to internal SignalProcessing.Numerics only after proving unchanged arithmetic, signed zero, cancellation order, exact-bit tests and T4 resource v1. Compute mean from exact integer units with correctly rounded ties-to-even conversion. Compute variance using exact `C=N*sum(u^2)-sum(u)^2` in fixed-width integer units; use exact-rational/scaled converters for variance, standard deviation, RMS and exact-mean MAD. Never center on the rounded mean or use raw-moment floating subtraction. Correctly rounded nonzero underflow is allowed; requested final overflow fails. Apply immutable metric selection and explicit Available/MathematicallyUndefined/NotRequested states; do not evaluate unrequested metrics.

**Acceptance:** exact mandatory fixtures including `[9007199254740992, 9007199254740994]`; independent rational mean/variance/std/MAD/RMS oracles; constants/ramps/mixed scales/extremes/subnormals/signed zero and correctly rounded underflow; metric subsets proving unrequested overflow cannot fail; undefined sample fields at N=1; immutability, cancellation and selection-dependent work/fixed-limb memory boundaries; no T4 behavior, bit fixture, cancellation, or formula change; targeted tests and all 405 existing regressions pass.

### T5.2 — Differences and derivative estimates
**Depends on:** T5.1 contracts/test infrastructure; independent approval of formulas, output-series API and coordinate metadata.

**Boundary:** causal backward raw first/second differences and separately named divided-difference estimates. No padding, future reads, forward/central/higher-order schemes.

**Acceptance:** ramp and quadratic analytical cases; exact finite-difference sinusoid gain/phase; mandatory `[2^1023, 2^-1074, -2^1023] -> -2^-1073` bit fixture; exact raw stencils and direct quotient conversion without raw-numerator representability; signed correctly-rounded underflow; units/locations/counts; mapping composition after SMA; causal prefix invariance; T4 unchanged; resource/cancellation and regression gates.

### T5.3 — Trend analysis
**Depends on:** T5.1 summary metrics and the existing T2 centered regression contract; independent acceptance of rolling reuse and R-squared behavior.

**Boundary:** endpoint change/slope, global centered OLS with fit intercept/slope/residual RMS/R-squared, and trailing complete-window OLS. No direction classification. Reuse T2 `HarmonicRegressor.Fit` with empty frequencies and trend enabled. Repository source confirms p=2, minimum N=2, centered coordinates and no constant-input rejection in this fit path. T1 `SignalPreprocessor.DetrendLinear` is an independent test reference, not a second solver.

**Acceptance:** independently derived line/ramp/quadratic/constant fixtures; compare T2-backed global trend to T1 detrending output; centered versus endpoint slopes; physical/sample units; exact centered SST and scaled residual SSE; constant R-squared unavailable; negative R-squared retained with explicit warning, never silently clamped; rolling alignment/prefix stability; rank/minimum samples. Aggregate formula includes source validation, each temporary window copy and SampledSeries validation, T2 v2 fit, source/residual metric visits, retained output and immutable copy; peak memory includes both temporary window series, largest T2 workspace, exact-metric scratch and retained/builder records. Use one operation stopwatch and cancellation token, passing remaining time to each fit. No forecasting claim.

### T5.4 — Observed turning points
**Depends on:** independent approval of exact plateau equality, representative and confirmation policy. No runtime dependency on T5.2/T5.3.

**Boundary:** strict extrema and exact flat plateaus only, with no prominence, thresholds, minimum separation or prediction.

**Acceptance:** monotone/constant/strict/plateau/endpoint/equal-zero and mixed-signed-zero plateau fixtures; reported plateau value bit pattern equals the original value at lower-middle representative; exact location-versus-confirmation-versus-availability assertions; prefix comparisons limited to confirmed points; mapped coordinates after SMA; deterministic chronological ordering; finite-input/count/resource/cancellation behavior.

### T5.5 — Spectral, harmonic and residual descriptions
**Depends on:** T5.1 metrics; verify T1 PSD normalization, caller-supplied value unit, theoretical Nyquist/band-center rules and metric-selection behavior; fit `R²` remains excluded absent source identity.

**Boundary:** describe existing `SpectrumResult`, T2 harmonic components and T2/T4 residuals only. No FFT, frequency refinement, fit, residual-noise classification or additive component-energy assumption.

**Acceptance:** independent Parseval fixtures for rectangular and tapered windows, DC/even-N Nyquist, odd-N theoretical Nyquist versus final returned center and one-sided interior factors; exact supported bands, final-bin inclusion, empty-band zero, overlap and metric-subset tests; scaled PSD integration/centroid/relative ratios; zero-total and DC period undefined states; units, leakage/resolution/window effects; harmonic nonorthogonality; residual selections reuse T5.1 and T2 RMS, optional energy is only evaluated when selected; no fit R²; API/resource/cancellation tests.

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

## Sequence rationale

T5.4 is mathematically independent of T5.2/T5.3, but remains after them in the approved serial plan to minimize unreviewed contract churn and keep acceptance/review gates linear. No milestone approval implicitly authorizes a later milestone.
