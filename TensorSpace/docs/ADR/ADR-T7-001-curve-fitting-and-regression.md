# ADR-T7-001: General-purpose curve fitting and regression as an independent capability

- **Status:** T7.0 architectural direction **accepted in principle**; F109–F116 resolved by `T7.0-REVIEW-REFINEMENT.md` (T7.0-R1) and F117–F123 resolved by `T7.0-R2-REVIEW-REFINEMENT.md` (T7.0-R2). No implementation is authorized and none exists. T0–T6 (including T2.6) remain accepted and closed and are not reopened. T7.1 is not begun.
- **Date:** 2026-12 (T7.0 design; refined T7.0-R1, T7.0-R2)
- **Decision owner:** TensorSpace numerical review
- **Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b` (documentation-only acceptance head; last accepted T6 source head `650b83d5871809ae22aa2937927d84808ad3bc41`, 990/990 tests on Windows and Ubuntu). **T7.0-R2 reviewed baseline:** `426696e9f0357062f2b719a843fbb150b848f668` (CI #138, run 50609371434, Windows job 156161987702, Ubuntu job 156161987772 — 990/990 on both platforms).

## Context

TensorSpace has a domain-shaped linear detrender (`SignalPreprocessor.DetrendLinear`) that returns residuals plus intercept/slope, and a harmonic estimator (`HarmonicRegressor`) that fits a hard-wired sinusoidal basis with a centered-sample coordinate contract, frequency bounds, and amplitude/phase publication. Neither is a general curve-fitting engine: the detrender is fixed to degree 1 and a residual output; the harmonic fit is fixed to a sinusoidal basis and a sample-index coordinate. Both are accepted contracts and are not widened.

A domain-independent curve-fitting capability is needed by downstream scientific consumers (a motivating use case, not a dependency). Before designing it, the actual backend was inspected rather than assumed. Verified facts about the accepted harmonic kernel (`HarmonicRegressor.cs`, Math.NET `MathNet.Numerics` 5.0.0):

1. The kernel is a **Math.NET Householder thin-QR solve** plus a **singular-value-only SVD of the thin-QR `R` factor** (`SolverName = "Math.NET Numerics Householder QR and singular-value-only SVD"`, `SolverVersion = "5.0.0"`). Rank tolerance is `max(m, p) · MachineEpsilon · σ_max` with `MachineEpsilon = 2.2204460492503131e-16` (≈ 2⁻⁵²), strict `σⱼ > tol`.
2. `ConditionNumber = σ_max / σ_min`; `IllConditioningThreshold = 1/√MachineEpsilon = 2²⁶ = 67 108 864`, rejection is strict `κ > threshold` (equality accepted). `IllConditioningPolicy { Reject, AllowWithWarning }`.
3. The basis is hard-wired sinusoidal with frequencies in `(0, 0.5)`; the coordinate is a centered sample index with `CenterSampleIndex == (N − 1)/2`. Column normalization uses a scaled `sumSquares` recurrence.
4. The kernel has **no normal-equation inversion anywhere**; the Gram-matrix route is never authoritative near rank deficiency because it squares the condition number.
5. Execution control is pervasive: `CheckExecution(context, stopwatch, phase)` at every phase boundary and inside per-sample loops, with an `_elapsedTimeProvider` hook for deterministic tests; versioned resource estimates (v2/v3); atomic final-publication checkpoint.

## Decision

Add an independent curve-fitting capability inside the existing `TensorSpace.SignalProcessing` assembly, in a new sibling namespace `TensorSpace.SignalProcessing.CurveFitting`, with:

- **A domain-independent `ObservationSet`** carrying explicit `(x, y)` pairs as `ImmutableArray<double>` with irregular spacing allowed, no calendar or financial semantics, and a `FromSampledSeries` convenience adapter for uniform axes only.
- **A shared numerical foundation for linear and polynomial regression** (not two solvers): thin-QR solve + SVD-of-`R` rank/condition, reusing the accepted `MachineEpsilon`, rank-tolerance and conditioning formulas and `IllConditioningPolicy`.
- **A normalized monomial polynomial representation** (`x̂ = (x − x₀)/s`, `x₀ = xmin + (xmax−xmin)/2`, `s = (xmax−xmin)/2`) preferred over expanded original-coordinate coefficients; **normalized monomial basis only** (Chebyshev deferred, not a published option — D-1/F113). Normalization is required from T7.1 and is overflow-aware; it does **not** bound conditioning (the bounded-`κ` claim is withdrawn — F111).
- **Explicit degree** `d ≥ 1` in T7.1; **degree zero begins in T7.2** (D-3); `p = d + 1` parameters; minimum `N ≥ max(2, d + 1)` (D-4).
- **New `curve.*` error codes** (`curve.insufficient_samples`, `curve.rank_deficient`, `curve.ill_conditioned`, `curve.non_finite_input`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.time_budget_exceeded`, `curve.resource_budget_exceeded`, `curve.invalid_axis_kind`) and warnings (`curve.extrapolation_evaluated`, `curve.nonzero_underflow`). The `model.*` and `harmonic.*` namespaces are **not** reused.
- **Immutable fitted model** (`CurveFitResult` → `CurveModelSnapshot` bridge) with descriptor/provenance, and a separate **evaluation surface** (`CurveModelEvaluator.Evaluate`/`EvaluateMany`) with first/second derivatives in original coordinate units and explicit extrapolation over the observed x-range (default reject, opt-in warning).
- **Diagnostics** reusing the accepted exact numerical primitives (`FixedBinary64Math.TryAddSquare`, `TryRoundSquareRootRatioToDouble`, `TryAddAbsoluteValue`, `TryRoundSignedRationalToDouble`, `TrendR2Calculator`) and the `AnalysisMetric` three-state mechanism to distinguish unavailable / mathematically-undefined / failed. `FitQualityAnalyzer.Analyze` is **not** reused (F110: hard-wired to `HarmonicFitResult`; `FitQualityResult` carries `HarmonicFitDiagnostics`). In T7.1 the only published residual statistic is `ResidualRootMeanSquare` on a **coordinate-independent** path (F118); SST, R² and source verification are **T7.4** obligations with explicit coordinate, unit, ordering and identity semantics, and no synthetic `TimeAxis` or `HarmonicFitResult` is ever constructed.
- **No new dependency, no new assembly, no new serialization schema.**

Fitting a mathematical curve does not establish predictive validity; no automatic forecasting behavior is introduced.

## Alternatives

- **Reuse or extend `HarmonicRegressor`:** reject. It is an accepted contract with a hard-wired sinusoidal basis, centered-sample coordinate, frequency bounds and amplitude/phase publication; widening it changes accepted T6.
- **Reuse or extend `DetrendLinear`:** reject. It is fixed to degree 1 and a residual output; it is a convenience consumer, not a general fit.
- **Two independent solver implementations (linear separate from polynomial):** reject. A shared foundation avoids duplication and keeps rank/conditioning semantics identical across degrees.
- **Normal equations (`(AᵀA)c = Aᵀy`):** reject on evidence. `κ(AᵀA) = κ(A)²` loses roughly half the significant digits; not selected for implementation convenience.
- **Full SVD as the primary solver:** deferred. It would enable a minimum-norm solution for rank-deficient systems, but changes the accepted "rank deficiency is always a failure" policy and adds a distinct numerical path; recorded as a future candidate.
- **Expanded original-coordinate coefficients:** reject for large offsets/narrow ranges. They are catastrophically ill-conditioned; the normalized representation is chosen for **coefficient recovery**, **not** because it bounds `κ(A_s)` — no bounded-conditioning claim is made (F119/F123), conditioning is reported empirically.
- **Chebyshev basis as the default:** deferred (D-1). Best-conditioned but non-textbook coefficients; **not a published option** in T7 — normalized monomial only (F113/F116). Recorded as a future candidate.
- **Bind `ObservationSet` to `SampledSeries`/`TimeAxis` as the primary input:** reject. A general fit is domain-free; the sampled-series adapter is a convenience entry point only.
- **Automatic polynomial-degree selection:** reject for T7 (explicit exclusion).
- **Automatic forecasting / prediction:** reject. Fitting does not establish predictive validity.
- **Claim a universally proven error bound for arbitrary high-degree designs:** reject. Conditioning is reported empirically via `ConditionNumber` and singular-value retention, not asserted as a bound.
- **Reuse `model.*`/`harmonic.*` error codes:** reject. Curve fitting is a distinct capability with its own `curve.*` namespace.

## Consequences

- **Positive:** a reusable, domain-independent fit/evaluate/derivative surface that linear detrending and future consumers can build on; single-authority diagnostics; no new dependency.
- **Negative:** a new numerical surface requiring independent validation; rank deficiency and ill-conditioning remain failures (no minimum-norm fallback in T7); the normalized representation's coefficients are in normalized coordinates (interpretability tradeoff, Q-1).
- **Neutral:** the harmonic and detrending contracts are untouched; the capability matrix records them as consumers, not engines.

## Decision register (finalized at T7.0-R3; authoritative register is `T7.0-R3-REVIEW-REFINEMENT.md` §2, D-1…D-24)

| ID | Question | Decision | Status |
|---|---|---|---|
| Q-1 | Basis: normalized monomial vs Chebyshev | **D-1** normalized monomial only; Chebyshev deferred, not published | decided |
| Q-2 | Solver: QR+SVD-of-`R` vs full SVD | **D-2** QR+SVD-of-`R`; normal equations rejected (`κ²`); full SVD deferred | decided |
| Q-3 | Degree-zero scope | **D-3** degree zero begins in T7.2; **T7.1 is degree 1 only** (F123) | decided |
| Q-4 | Normalization center/spread | **D-15** sign-aware midpoint, `s = max` distance from center to either endpoint, validated finite center / positive finite scale / `x̂ ∈ [−1,1]`; degenerate convention `x₀ = xmin, s = 1` for degree 0 only (F119; supersedes the D-5 midpoint + half-range form) | decided |
| Q-5 | Rank-deficient: always-fail vs min-norm | **D-6** always-fail | decided |
| Q-6 | Evaluation: Horner vs Clamped | **Horner** (representability-checked); Clamped not published | decided |
| Q-7 | `ObservationSet` location | **D-13** `TensorSpace.SignalProcessing.CurveFitting` | decided |
| Q-8 | Duplicate/unordered coordinates | **D-8** permitted; rank/condition reported | decided |
| Q-9 | Extrapolation default | **D-9** reject; model stores inclusive `[TrainingXMin, TrainingXMax]` | decided |
| Q-10 | Derivative order set | **D-10** {1, 2} in original units, **overflow-aware quotient** scaling by `s`/`s²` and explicit zero-derivative handling (F120) | decided |
| Q-11 | Singular-value retention default | **D-11** `None`; T7-specific retention estimates, the obsolete T2.6 `FullArray` allowance is not reused (F122) | decided |
| Q-12 | Condition-number interpretation | **D-12** empirical, not a bound | decided |
| Q-13 | Result ownership / source retention | **D-16** coordinates, units, coefficients, fitted and residual values retained independently of `Source`; `Source` nullable, populated only when `RetainSource` (F117) | decided |
| Q-14 | Residual-statistics path | **D-17** coordinate-independent primitive path in T7.1; goodness-of-fit and source verification in T7.4 (F118) | decided |
| Q-15 | Stage-published options | **D-18** T7.1 publishes only `{Degree(==1), IllConditioningPolicy, RetainSource}`; out-of-stage degrees fail `curve.invalid_degree` (F123) | decided |
| Q-16 | Rank/condition precedence | **D-19** non-finite singular value → rank deficiency → condition division (F119) | decided |
| Q-17 | T7.1 resource constants | **D-20** `W_fit = 107·N + 254`, `M_fit = 48·N + 1 752`, `M_attempt = 48·N + 2 744`; R2 substitution corrected to `95·N + 44 + c₀` (F124) | decided |
| Q-18 | Adapter exception types | **D-21** `series.Axis.TryGetUniformSampleInterval`; `ArgumentNullException`/`ArgumentOutOfRangeException`/`ArgumentException`/`ArithmeticException` (F126) | decided |
| Q-19 | Failure-stage surface | **D-22** curve-specific 17-ordinal enum, diagnostics from `SingularValueValidation`, preflight checkpoint (F126) | decided |
| Q-20 | Overflow-aware rescaling helper | **D-23** curve-local `TryRescaleProductQuotient`; the private harmonic helper is not called (F126) | decided |
| Q-21 | Degree-guard representation (U-5) | **D-24** error code `curve.invalid_degree` | decided |

Genuinely unresolved (require further review): U-2 (caller-defined alternative evaluation domain — deferred), U-3 (polynomial-design checkpoint granularity and per-phase constants for `d ≥ 2` — finalized at the T7.2 design gate; the T7.1 constants in D-20 are complete), U-4 (the T7.4 bridge to the `SampledSeries`-bound metric owners without a synthetic axis — deferred to T7.4 design). U-1 (dedicated degenerate-range code) is **resolved** by D-15: identical coordinates at degree ≥ 1 fail `curve.rank_deficient`. U-5 is **resolved** by D-24.
