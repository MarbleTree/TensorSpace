# T7 Curve Fitting Implementation Plan (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1 (`T7.0-REVIEW-REFINEMENT.md`). This plan finalizes stage boundaries at T7.0. **No stage is authorized.** Authorization is separate and requires independent acceptance of T7.0 first.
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
2. `CurveFitOptions` (degree validation, `d ≥ 1` in T7.1), `CurveFitErrorCodes` (no `CurveBasisKind` — monomial only, F113/F116).
3. Degree-1 design builder + column normalization (reuse the accepted scaled-`sumSquares` recurrence).
4. Shared kernel: thin-QR solve + SVD-of-`R` rank/condition (reuse the accepted formulas and `MachineEpsilon`).
5. `CurveFitDiagnostics` + `CurveFitResult` (fitted/residual series, single RMS authority, dof).
6. `CurveResourceEstimator` (versioned v1) + work/memory preflight before any scan.
7. `CheckExecution` checkpoints + `_elapsedTimeProvider` hook; final publication checkpoint (atomic).
8. `CurveFitAttempt` + `CurveFitFailureStage` + `CurveFitFailureDiagnostics` (one shared internal fit).
9. Immutable snapshot/descriptor/provenance family + `ToModelSnapshot` bridge.
10. Scalar/batch in-domain evaluation (Horner) + `CurveEvaluationResult`.
11. Algorithm descriptor registration (`AlgorithmCapability.Fit`).

## 4. Work and allocation inventory (T7.1, F115 — versioned, engineering estimates)

**Admissible dimensions:** `N ≥ max(2, d + 1)` (D-4); `p = d + 1`; `d ≥ 1` in T7.1. All estimate arithmetic is **checked/saturating** (mirrors `TrendResourceEstimator`); overflow saturates to a sentinel that fails `curve.resource_budget_exceeded` rather than wrapping.

**Fit work (v1):** `W_fit(N, d) = 2·N·p + 2·N·p² + 4·p³ + c₀` — design construction (`2·N·p`), column normalization (`2·N·p`), thin-QR (`2·N·p²`), SVD-of-`R` (`4·p³`), plus fixed overhead `c₀` recorded per stage.
**Fit memory (v1):** design `8·N·p` doubles + fitted/residual `2·8·N` (F109 arrays) + `ObjectAllowanceBytes = 96` + `ArrayHeaderAllowanceBytes = 32` per array. `Source` is retained **by reference** (charged separately, mirrors `RetainSourceSeries`).
**Singular-value retention (reconciled with the accepted T2.6 allocation policy, D-11):** default `None` adds 0; `Extrema` adds `2·8 + 96`; `FullArray` adds `8·p + 96` (the accepted T2.6 F60 arithmetic). Retention is charged as an additive term, never folded into the base estimate.
**Attempt wrapper:** the `CurveFitAttempt` record adds a fixed `96`-byte object allowance plus the referenced payload; charged only on the `Attempt` path, not the `Fit` path.
**Evaluation (scalar):** `O(p)` Horner work, no allocation beyond the `NumericResult` wrapper. **Batch:** `O(count·p)` work, `2·8·count` output doubles. **Adapter `FromSampledSeries`:** `O(N)` work, `2·8·N` for the synthesized coordinate array.
All estimates are operation-owned engineering estimates, not peak-live memory or cumulative-allocation ceilings.

**Budget equality (accepted):** admission fails only on strict `>` against `MaxIterations` and `MaxMemoryMegabytes · 1 048 576`; an estimate exactly equal to the budget is admitted (mirrors the accepted `>` comparison).
**Validation precedence:** resource preflight → finite-input validation → factorization → rank/condition → publication (accepted ordering; no unbounded work precedes reservation).

## 5. Cancellation, deadline and atomic-publication contract

- Preflight (work/memory) runs before finite-input validation and processing (accepted ordering): no unbounded work precedes reservation.
- `CheckExecution` at every phase boundary and inside per-sample/per-parameter loops; cancellation checked before deadline (cancellation precedence).
- Final publication checkpoint after the complete immutable `NumericResult<T>` wrapper (incl. warning storage) is built; an interrupted publication returns only the execution-control failure and publishes no partial diagnostics.
- **Uninterruptible regions:** the bounded limb conversions and the final immutable publication; the Math.NET thin-QR/SVD calls are synchronous library calls with no hook — cancellation latency is bounded only by the whole factorization (stated, not obscured).

## 6. Reuse requirements (no reimplementation)

- Reuse `FixedBinary64Math`/`ExactBinary64Accumulator` (same assembly) for any exact moment/SSE needs rather than re-deriving.
- Reuse `TrendR2Calculator.TryEvaluate`, `DescriptiveStatisticsAnalyzer`, `ResidualDescriber` (its `SampledSeries` overload) and the `FixedBinary64Math` central moment by calling them over the fit's residual/source series. **Do not call `FitQualityAnalyzer.Analyze`** — it is hard-wired to `HarmonicFitResult` and its result carries `HarmonicFitDiagnostics` (F110); harmonic models are never adapted to feed these APIs.
- Reuse the accepted rank/condition formulas and `IllConditioningPolicy`; do not fork them.
- Do **not** reuse the harmonic basis block, frequency validation, Nyquist bounds, amplitude/phase publication, or `model.*`/`harmonic.*` codes.

## 7. Prohibited in T7

Multivariate, weighted/robust regression, nonlinear optimization, splines/LOESS, automatic degree selection, automatic forecasting, ML, financial logic, new serialization schemas, new dependencies, changes to any accepted contract, and any change to Aetherion/DataBench or Aetherion's frozen FD5 protocols / pinned TensorSpace dependency.

## 8. Acceptance criteria for T7.1–T7.4

- Whole-solution Release build with `0 Warning(s) / 0 Error(s)`; 990 accepted tests byte-identical and green on Windows and Ubuntu.
- Independent fixtures with predeclared tolerances (never tuned to production output); the production backend is never the sole reference.
- Explicit failures for invalid axis kind, non-finite inputs, insufficient samples, rank deficiency, ill-conditioning, cancellation, deadline and budget.
- Cross-platform CI green; isolated NuGet package-consumer validation (T7.4); no dependency/package-version/serialization change.
