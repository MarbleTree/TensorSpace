# ADR-T7-001: General-purpose curve fitting and regression as an independent capability

- **Status:** T7.0 design **proposed, pending independent architectural and numerical review**. No implementation is authorized and none exists. T0–T6 (including T2.6) remain accepted and closed and are not reopened. T7.1 is not begun.
- **Date:** 2026-12 (T7.0 design)
- **Decision owner:** TensorSpace numerical review
- **Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b` (documentation-only acceptance head; last accepted T6 source head `650b83d5871809ae22aa2937927d84808ad3bc41`, 990/990 tests on Windows and Ubuntu).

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
- **A normalized polynomial representation** (`x̂ = (x − x₀)/s`) preferred over expanded original-coordinate coefficients, with a `CurveBasisKind { NormalizedMonomial, Chebyshev }` (Q-1 open: default proposed `NormalizedMonomial`).
- **Explicit degree** `d ≥ 0` (degree 0 = constant fit, Q-3 open), `p = d + 1` parameters, `N ≥ p` required.
- **New `curve.*` error codes** (`curve.insufficient_samples`, `curve.rank_deficient`, `curve.ill_conditioned`, `curve.non_finite_input`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.time_budget_exceeded`, `curve.resource_budget_exceeded`, `curve.invalid_axis_kind`) and warnings (`curve.extrapolation_evaluated`, `curve.nonzero_underflow`). The `model.*` and `harmonic.*` namespaces are **not** reused.
- **Immutable fitted model** (`CurveFitResult` → `CurveModelSnapshot` bridge) with descriptor/provenance, and a separate **evaluation surface** (`CurveModelEvaluator.Evaluate`/`EvaluateMany`) with first/second derivatives in original coordinate units and explicit extrapolation over the observed x-range (default reject, opt-in warning).
- **Diagnostics** reusing the accepted single authorities (`TrendR2Calculator`, `DescriptiveStatisticsAnalyzer`, `ResidualDescriber`, `FitQualityAnalyzer`) over the fit's residual/source series, and the `AnalysisMetric` three-state mechanism to distinguish unavailable / mathematically-undefined / failed.
- **No new dependency, no new assembly, no new serialization schema.**

Fitting a mathematical curve does not establish predictive validity; no automatic forecasting behavior is introduced.

## Alternatives

- **Reuse or extend `HarmonicRegressor`:** reject. It is an accepted contract with a hard-wired sinusoidal basis, centered-sample coordinate, frequency bounds and amplitude/phase publication; widening it changes accepted T6.
- **Reuse or extend `DetrendLinear`:** reject. It is fixed to degree 1 and a residual output; it is a convenience consumer, not a general fit.
- **Two independent solver implementations (linear separate from polynomial):** reject. A shared foundation avoids duplication and keeps rank/conditioning semantics identical across degrees.
- **Normal equations (`(AᵀA)c = Aᵀy`):** reject on evidence. `κ(AᵀA) = κ(A)²` loses roughly half the significant digits; not selected for implementation convenience.
- **Full SVD as the primary solver:** deferred. It would enable a minimum-norm solution for rank-deficient systems, but changes the accepted "rank deficiency is always a failure" policy and adds a distinct numerical path; recorded as a future candidate.
- **Expanded original-coordinate coefficients:** reject for large offsets/narrow ranges. They are catastrophically ill-conditioned; the normalized representation bounds `κ(A_s)`.
- **Chebyshev basis as the default:** open (Q-1). Best-conditioned but non-textbook coefficients; proposed default is normalized monomial with Chebyshev available.
- **Bind `ObservationSet` to `SampledSeries`/`TimeAxis` as the primary input:** reject. A general fit is domain-free; the sampled-series adapter is a convenience entry point only.
- **Automatic polynomial-degree selection:** reject for T7 (explicit exclusion).
- **Automatic forecasting / prediction:** reject. Fitting does not establish predictive validity.
- **Claim a universally proven error bound for arbitrary high-degree designs:** reject. Conditioning is reported empirically via `ConditionNumber` and singular-value retention, not asserted as a bound.
- **Reuse `model.*`/`harmonic.*` error codes:** reject. Curve fitting is a distinct capability with its own `curve.*` namespace.

## Consequences

- **Positive:** a reusable, domain-independent fit/evaluate/derivative surface that linear detrending and future consumers can build on; single-authority diagnostics; no new dependency.
- **Negative:** a new numerical surface requiring independent validation; rank deficiency and ill-conditioning remain failures (no minimum-norm fallback in T7); the normalized representation's coefficients are in normalized coordinates (interpretability tradeoff, Q-1).
- **Neutral:** the harmonic and detrending contracts are untouched; the capability matrix records them as consumers, not engines.

## Decision register (open questions, T7.0)

| ID | Question | Proposed default | Status |
|---|---|---|---|
| Q-1 | Basis: normalized monomial vs Chebyshev | `NormalizedMonomial` default, `Chebyshev` available | open |
| Q-2 | Solver: QR+SVD-of-`R` vs full SVD | QR+SVD-of-`R` (normal equations rejected) | decided |
| Q-3 | Degree-zero scope | degree 0 supported (constant fit) | open |
| Q-4 | Normalization center/spread | midpoint / half-range | open |
| Q-5 | Rank-deficient: always-fail vs min-norm | always-fail (matches accepted policy) | decided |
| Q-6 | Evaluation: Horner vs Clamped | Horner with compensated accumulator | open |
| Q-7 | `ObservationSet` in Core vs SignalProcessing | SignalProcessing (proposed) | open |
| Q-8 | Duplicate coordinates policy | allowed; rank/condition reported | open |
| Q-9 | Extrapolation default | reject over observed x-range | decided |
| Q-10 | Derivative order set | {1, 2} in original units | decided |
| Q-11 | Singular-value retention default | `Extrema` | open |
| Q-12 | Condition-number interpretation wording | empirical, not a bound | decided |
