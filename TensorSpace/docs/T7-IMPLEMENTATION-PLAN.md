# T7 Curve Fitting Implementation Plan (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1 and **T7.0-R2** (`T7.0-R2-REVIEW-REFINEMENT.md`). This plan finalizes stage boundaries at T7.0. **No stage is authorized.** Authorization is separate and requires independent acceptance of T7.0 first.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`. The 990 accepted regression tests (Core 34, `TensorSpace.SignalProcessing` 932, `TensorSpace.Serialization.Json` 24) must remain green and byte-identical throughout T7.

## 1. Stage boundaries

| Stage | Scope | Authorized? |
|---|---|---|
| T7.0 | This design set (documentation only). | **In progress** (this milestone). |
| T7.1 | Linear regression foundation: `ObservationSet`, degree-1 builder, shared QR+SVD-of-R kernel, immutable snapshot/descriptor/provenance/bridge, in-domain scalar/batch evaluation, essential diagnostics, `CurveFitAttempt`. | Not authorized. |
| T7.2 | Polynomial regression: degree `d ≥ 2` (and degree 0), polynomial basis + coordinate normalization, rank/conditioning/singular-value-retention policies, versioned resource estimates. | Not authorized. |
| T7.3 | Evaluation surface: first/second derivatives in original units, explicit extrapolation over the observed x-range, stable evaluation, overflow/underflow. | Not authorized. |
| T7.4 | Scientific validation, independent numerical references, resource characterization, scientific-consumer integration, isolated NuGet package-consumer validation, closure documentation. | Not authorized. |

## 2. Proposed file layout (design only)

```
src/TensorSpace.SignalProcessing/CurveFitting/
	ObservationSet.cs
	CurveFitOptions.cs            CurveFitErrorCodes.cs        CurveModelErrorCodes.cs
	CurveFitResult.cs             CurveFitDiagnostics.cs
	CurveRegressor.cs             CurveResourceEstimator.cs    CurveFitFailureStage.cs
	CurveFitAttempt.cs            CurveFitFailureDiagnostics.cs
	CurveSolverDiagnostics.cs     CurveSingularValueRetention.cs
	CurveModelSnapshot.cs         CurveModelParameters.cs      CurveModelDescriptor.cs
	CurveFitProvenance.cs         CurveFitResultExtensions.cs  (ToModelSnapshot)
	CurveModelEvaluator.cs        CurveEvaluationResult.cs     CurveEvaluationOptions.cs
tests/TensorSpace.SignalProcessing.Tests/CurveFitting/
```

No new assembly, no new dependency, no new serialization schema.

## 3. Ordered implementation steps (T7.1, when authorized)

1. `ObservationSet` contract + eager validation + `FromSampledSeries` uniform-axis adapter.
2. `CurveFitOptions` (degree stage guard `d == 1` in T7.1, F123; no `CurveBasisKind` — monomial only, F113/F116; no `SingularValueRetention` or `AllowExtrapolation` published before their stage), `CurveFitErrorCodes`.
3. Degree-1 design builder + column normalization (reuse the accepted scaled-`sumSquares` recurrence).
4. Shared kernel: thin-QR solve + SVD-of-`R` rank/condition (reuse the accepted formulas and `MachineEpsilon`).
5. `CurveFitDiagnostics` + `CurveFitResult` (fitted/residual **value arrays**, authoritative normalized coefficients, single RMS authority, dof).
6. `CurveResourceEstimator` (versioned v1) + work/memory preflight before any scan.
7. `CheckExecution` checkpoints + `_elapsedTimeProvider` hook; final publication checkpoint (atomic).
8. `CurveFitAttempt` + `CurveFitFailureStage` + `CurveFitFailureDiagnostics` (one shared internal fit).
9. Immutable snapshot/descriptor/provenance family + `ToModelSnapshot` bridge.
10. Scalar/batch in-domain evaluation (Horner) + `CurveEvaluationResult`.
11. Algorithm descriptor registration (`AlgorithmCapability.Fit`).

## 4. Work and allocation inventory (T7.1, F115/F122 — versioned engineering estimates)

**Admissible dimensions (T7.1):** `d == 1`, `p = 2`, `N ≥ max(2, d + 1) = 2` (D-4). Degrees outside 1 are rejected `curve.invalid_degree` **before** any estimate is formed (F123). `p` is a stage constant in T7.1, so the formulas are stated in `p` and instantiated at `p = 2`.

All estimate arithmetic is **checked**: every multiply and add is overflow-checked and, on overflow, saturates to a sentinel that fails `curve.resource_budget_exceeded` rather than wrapping. No estimate is ever formed from an unchecked product.

**Fit work (v1, T7.1).** Each phase is charged **exactly once**; the earlier single `2·N·p` term standing for two distinct phases is withdrawn:

| Phase | Charge | Basis |
|---|---|---|
| Coordinate normalization + validation | `4·N` | one subtract, one divide, one finite / `≤ 1` check per observation |
| Design construction (`A[i,0] = 1`, `A[i,1] = x̂[i]`) | `2·N·p` | one write per matrix element |
| Column-norm accumulation (`Σ A[i,j]²`) | `2·N·p` | one square-and-accumulate per element |
| Column scaling (`A[i,j] /= ‖Aⱼ‖`) | `2·N·p` | one divide per element |
| Thin QR of the `N×p` design | `2·N·p²` | Householder, leading-order term |
| Back-substitution `c = R⁻¹(Qᵀy)` | `2·N·p + p²` | triangular apply plus triangular solve |
| Response scaling and coefficient recovery | `4·p` | per-column rescale |
| SVD-of-`R` (`p×p`, vectors suppressed) | `4·p³` | accepted `Svd(R, computeVectors: false)` |
| Residual RMS (exact limb path, F118) | `N·L` | `TryAddSquare` over `MomentLimbCount = 67` limbs plus one limb conversion |
| Fixed overhead `c₀` | `c₀` | allocation, wrapper and diagnostic overhead, recorded per stage |

`W_fit(N, p) = 4·N + 6·N·p + 2·N·p² + 2·N·p + p² + 4·p + 4·p³ + N·L + c₀`, which at `p = 2`, `L = 67` is `W_fit(N) = 18·N + 67·N + 32 + c₀ = 85·N + 32 + c₀`. Every term appears exactly once.

**Fit memory (v1, T7.1)** — retained and transient are separated:

| Allocation | Bytes | Retained? |
|---|---|---|
| Design `A` (`N×p`, column-normalized in place) | `8·N·p` | transient |
| `FittedValues` | `8·N` | **retained** |
| `ResidualValues` | `8·N` | **retained** |
| `NormalizedCoefficients` (`p`) | `8·p` | **retained** |
| SSE limb buffer (`67` words) + conversion workspace (`68` words) | `8·135` | transient |
| `ObjectAllowanceBytes` | `96` per retained object | per retained object |
| `ArrayHeaderAllowanceBytes` | `32` per retained array | per retained array |

Retained total (T7.1, `RetainSource == false`): `2·8·N + 8·p + 96·k_obj + 32·k_arr`, where `k_obj`/`k_arr` are the result-object and retained-array counts recorded by the estimator. `IndependentValues` is **not** charged as retained — it is the caller's `ImmutableArray` shared by reference (F117). When `RetainSource == true` the additional charge is a reference only; the `ObservationSet` object and its arrays are the caller's and are never copied (mirrors the accepted `RetainSourceSeries` accounting).

**Singular-value retention (F122 — T7-specific, derived; the obsolete T2.6 `FullArray` allowance is not reused).** `None` (the T7.1 default and only published value) adds `0`; `Extrema` adds `2·8 + 96` (two doubles plus one object allowance); `FullArray` adds `8·p + 32` (one `ImmutableArray<double>` of length `p`: payload plus one array-header allowance, and **no** second object allowance, because the array is a field of the existing diagnostics object). These T7 constants are finalized before T7.2 and published from T7.2 on; T7.1 publishes no retention option at all (F123). Retention is always an additive term, never folded into the base estimate.

**Evaluation estimates (versioned v1).** Scalar: `W_eval = 2·p` Horner multiply-adds plus `p` domain comparisons; `M_eval = 0` beyond the `NumericResult<double>` wrapper (`96` object allowance). Batch: `W_eval = 2·count·p + count`, `M_eval = 8·count + 8·count + 2·32 + 96` (`Coordinates`, `Values`, two array headers, one result object). Derivative (T7.3): `W_deriv = 2·p + 2·order` plus the overflow-aware quotient (F120).

**Adapter `FromSampledSeries` (T7.1):** `W = 2·N` (one checked multiply and one finite check per coordinate), `M = 8·N + 32` (one coordinate `ImmutableArray` plus one array header); dependent values are shared by reference and not charged.

**Attempt wrapper (T7.1):** the `CurveFitAttempt` record adds `96` (one object allowance) plus the referenced payload, charged only on the `Attempt` path, never on the `Fit` path. Wrapper publication cost is charged **at the publication checkpoint**, after the fit estimate, so a cancellation at publication never leaves an uncharged allocation.

**Budget equality (accepted):** admission fails only on strict `>` against `MaxIterations` and `MaxMemoryMegabytes · 1 048 576`; an estimate exactly equal to the budget is admitted.

**Validation precedence (fixed, F119/F122/F123):** argument/enum validation → degree stage guard (`curve.invalid_degree`) → resource preflight → finite-input validation → normalization (`curve.numerical_failure` on a non-finite center, a non-finite or non-positive scale, or a non-finite normalized coordinate) → factorization → non-finite singular value (`curve.numerical_failure`) → rank deficiency (`curve.rank_deficient`) → condition number (`curve.ill_conditioned`) → publication. No unbounded work precedes reservation.

**Budget equality (accepted):** admission fails only on strict `>` against `MaxIterations` and `MaxMemoryMegabytes · 1 048 576`; an estimate exactly equal to the budget is admitted (mirrors the accepted `>` comparison).
**Validation precedence:** resource preflight → finite-input validation → factorization → rank/condition → publication (accepted ordering; no unbounded work precedes reservation).

## 5. Cancellation, deadline and atomic-publication contract

- Preflight (work/memory) runs before finite-input validation and processing (accepted ordering): no unbounded work precedes reservation.
- `CheckExecution` at every phase boundary and inside per-sample/per-parameter loops; cancellation checked before deadline (cancellation precedence).
- Final publication checkpoint after the complete immutable `NumericResult<T>` wrapper (incl. warning storage) is built; an interrupted publication returns only the execution-control failure and publishes no partial diagnostics.
- **Uninterruptible regions:** the bounded limb conversions and the final immutable publication; the Math.NET thin-QR/SVD calls are synchronous library calls with no hook — cancellation latency is bounded only by the whole factorization (stated, not obscured).

## 6. Reuse requirements (no reimplementation)

- Reuse `FixedBinary64Math`/`ExactBinary64Accumulator` (same assembly) for exact SSE/moment needs rather than re-deriving. The T7.1 residual RMS path (F118) calls `TryAddSquare` and `TryRoundSquareRootRatioToDouble` **directly on `ResidualValues`**.
- The `SampledSeries`-based owners (`ResidualDescriber`, `DescriptiveStatisticsAnalyzer`, `TrendR2Calculator.TryEvaluate`) are **not** called in T7.1: reaching them would require a synthetic `TimeAxis` or a `HarmonicFitResult`, both forbidden by F118. They remain available in T7.4 only where the caller already owns a genuine `SampledSeries`, with explicit coordinate, unit, ordering and identity semantics.
- **Do not call `FitQualityAnalyzer.Analyze`** — it is hard-wired to `HarmonicFitResult` and its result carries `HarmonicFitDiagnostics` (F110); harmonic models are never adapted to feed these APIs.
- Reuse the accepted rank/condition formulas and `IllConditioningPolicy`; do not fork them.
- Do **not** reuse the harmonic basis block, frequency validation, Nyquist bounds, amplitude/phase publication, or `model.*`/`harmonic.*` codes.

## 7. Prohibited in T7

Multivariate, weighted/robust regression, nonlinear optimization, splines/LOESS, automatic degree selection, automatic forecasting, ML, financial logic, new serialization schemas, new dependencies, changes to any accepted contract, and any change to Aetherion/DataBench or Aetherion's frozen FD5 protocols / pinned TensorSpace dependency.

## 8. Acceptance criteria for T7.1–T7.4

- Whole-solution Release build with `0 Warning(s) / 0 Error(s)`; 990 accepted tests byte-identical and green on Windows and Ubuntu.
- Independent fixtures with predeclared tolerances (never tuned to production output); the production backend is never the sole reference.
- Explicit failures for invalid axis kind, non-finite inputs, insufficient samples, rank deficiency, ill-conditioning, cancellation, deadline and budget.
- Cross-platform CI green; isolated NuGet package-consumer validation (T7.4); no dependency/package-version/serialization change.
