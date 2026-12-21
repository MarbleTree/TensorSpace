# T7 Curve Fitting Implementation Plan (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1, **T7.0-R2** (`T7.0-R2-REVIEW-REFINEMENT.md`) and **T7.0-R3** (`T7.0-R3-REVIEW-REFINEMENT.md`). This plan finalizes stage boundaries at T7.0. **No stage is authorized.** Authorization is separate and requires independent acceptance of T7.0 first.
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

## 4. Work and allocation inventory (T7.1, F115/F122/F124 — versioned engineering estimates)

**Admissible dimensions (T7.1):** `d == 1`, `p = 2`, `N ≥ max(2, d + 1) = 2` (D-4). Degrees outside 1 are rejected `curve.invalid_degree` **before** any estimate is formed (F123). `p` is a stage constant in T7.1, so the formulas are stated in `p` and instantiated at `p = 2`. `L = 67` is `FixedBinary64Math.MomentLimbCount`.

All estimate arithmetic is **checked**: every multiply and add is overflow-checked and, on overflow, saturates to a sentinel that fails `curve.resource_budget_exceeded` rather than wrapping. No estimate is ever formed from an unchecked product.

### 4.1 Arithmetic correction (F124)

The substitution recorded at T7.0-R2 was arithmetically wrong. The R2 formula

`W_fit(N, p) = 4·N + 6·N·p + 2·N·p² + 2·N·p + p² + 4·p + 4·p³ + N·L + c₀`

evaluates at `p = 2`, `L = 67` to **`95·N + 44 + c₀`** (`4 + 12 + 8 + 4 + 67 = 95` for the `N` terms and `p² + 4·p + 4·p³ = 4 + 8 + 32 = 44` for the constants), **not** `85·N + 32 + c₀`. That correction is arithmetic only — the R2 formula omits processing phases and is **not** the accepted estimate. The accepted T7.1 estimate is §4.2 below, which supersedes it.

### 4.2 T7.1 work inventory (v1, `p = 2`) — every phase charged exactly once

| # | Phase | Charge | Basis |
|---|---|---|---|
| 1 | Input finite screening (`x` and `y`) | `2·N` | one finite test per observation in each array |
| 2 | Coordinate normalization + validation | `4·N + 8` | one subtract, one divide, one finite test, one `≤ 1` test per observation; eight fixed center/scale operations |
| 3 | Design construction (`A[i,0] = 1`, `A[i,1] = x̂[i]`) | `2·N·p` | one write per matrix element |
| 4 | Column-norm accumulation (`Σ A[i,j]²`) | `2·N·p` | one square-and-accumulate per element |
| 5 | Column scaling (`A[i,j] /= ‖Aⱼ‖`) | `2·N·p` | one divide per element |
| 6 | Thin-QR Householder of the `N×p` design | `2·N·p²` | leading-order term of the accepted Math.NET kernel |
| 7 | `Qᵀy` application | `2·N·p` | one multiply-accumulate per element |
| 8 | Triangular solve `c = R⁻¹(Qᵀy)` | `2·N·p + p²` | apply plus triangular solve |
| 9 | Response rescale / coefficient recovery | `4·p` | per-column rescale through the curve-local overflow-aware helper (§6) |
| 10 | Rank + condition classification | `3·p + 4` | tolerance product, `p` comparisons, one condition division, availability flag |
| 11 | SVD-of-`R` (`p×p`, vectors suppressed) | `4·p³` | accepted `Svd(R, computeVectors: false)` |
| 12 | Fitted-value Horner evaluation | `2·N·p` | one multiply and one add per coefficient per observation |
| 13 | Residual assembly | `2·N` | one subtract and one store per observation |
| 14 | Exact SSE limb accumulation (F118) | `N·L` | `TryAddSquare` over `L = 67` limbs |
| 15 | Limb → `double` RMS conversion | `2·L + 6` | `TryRoundSquareRootRatioToDouble` over the limb numerator and workspace |
| 16 | Diagnostics + result publication | `6·p + 24` | field stores into `CurveFitResult` and `CurveFitDiagnostics` |
| 17 | Trace stage marks (`Fit` path) | `16` | one `MarkStage` per phase boundary |

`W_fit(N, p) = (8 + 12·p + 2·p² + L)·N + (p² + 13·p + 4·p³ + 2·L + 58)`, which at `p = 2`, `L = 67` is

**`W_fit(N) = 107·N + 254`** work units.

`Attempt` adds the wrapper charges of §4.4: **`W_attempt(N) = 109·N + 273`**.

### 4.3 T7.1 allocation inventory (v1, `p = 2`) — additional allocations, transient and retained separated

Object allowance `96` bytes and array-header allowance `32` bytes mirror the accepted F81 allowances (`ObjectAllowanceBytes`, `ArrayHeaderAllowanceBytes`). No object size is claimed to be runtime-independent.

**Transient (allocated and released by the operation, never retained by the result):**

| Allocation | Payload | Header |
|---|---|---|
| Design `A` (`N×p`, normalized in place) | `8·N·p` = `16·N` | `32` |
| Thin-QR `Q` (`N×p`) | `8·N·p` = `16·N` | `32` |
| Thin-QR `R` (`p×p`) | `8·p²` = `32` | `32` |
| Column-norm scratch (`p`) | `8·p` = `16` | `32` |
| SSE limb buffer (`67` words) | `536` | `32` |
| RMS conversion workspace (`68` words) | `544` | `32` |
| **Transient subtotal** | **`32·N + 1 128`** | **`192`** |

**Retained (owned by the published result, `RetainSource == false`):**

| Allocation | Payload | Header |
|---|---|---|
| `NormalizedCoefficients` (`p`) | `8·p` = `16` | `32` |
| `FittedValues` (`N`) | `8·N` | `32` |
| `ResidualValues` (`N`) | `8·N` | `32` |
| `Warnings` `ImmutableArray<NumericWarning>` (at most one in T7.1) | `8` | `32` |
| `CurveFitResult` object | `96` | — |
| `CurveFitDiagnostics` object | `96` | — |
| `NumericWarning` object (at most one) | `96` | — |
| **Retained subtotal** | **`16·N + 440`** | |

`IndependentValues` is **not** charged as retained — it is the caller's `ImmutableArray<double>` shared by reference (F117). When `RetainSource == true` the additional charge is a reference only; the `ObservationSet` object and its arrays are the caller's and are never copied (mirrors the accepted `RetainSourceSeries` accounting).

**Fit-path admission charge: `M_fit(N) = (32·N + 1 128 + 192) + (16·N + 440) = 48·N + 1 760` bytes.** The `Fit` failure branch charges the transient subtotal plus the `NumericResult<CurveFitResult>` wrapper (`96`) plus a `512`-byte error-message allowance (`32·N + 1 928`), which is below the success branch for every admissible `N`; admission therefore uses the success branch.

### 4.4 Attempt wrapper and failure-diagnostics charges (F124 — reserved during initial preflight)

Mirroring the accepted `AttemptWrapperObjects = 5` / `AttemptWrapperWorkUnits = 19` / `TraceStageWorkPerSample = 2` charges, the T7.1 `Attempt` path reserves at preflight:

| Allocation | Bytes |
|---|---|
| `CurveFitTrace` object | `96` |
| `CurveFitAttempt` record | `96` |
| Replacement `CurveFitAttempt` record (publication interruption) | `96` |
| Replacement `NumericResult<CurveFitResult>` carrying the execution-control failure | `96` |
| `CurveFitFailureDiagnostics` object (non-execution-control rejections only) | `96` |
| `FailureMessage` string allowance | `512` |
| **Attempt subtotal** | **`992`** |

**`M_attempt(N) = 48·N + 1 760 + 992 = 48·N + 2 752` bytes**, **`W_attempt(N) = 107·N + 254 + 19 + 2·N = 109·N + 273`** work units. The wrapper cost is reserved **at initial preflight**, not at publication, so a cancellation at the publication checkpoint never leaves an uncharged allocation; the publication checkpoint still runs after the complete immutable wrapper is built (atomic publication).

### 4.6 Singular-value retention (T7-derived; finalized before T7.2, not published in T7.1)

`None` (the only T7.1 value) adds `0`. `Extrema` adds `2·8 + 96 = 112` (two doubles plus one diagnostics-carrier allowance). `FullArray` adds `8·p + 32 = 48` at `p = 2` (payload plus one array-header allowance; **no** second object allowance, because the array is a field of the existing diagnostics object). The obsolete T2.6 `FullArray` allowance `8·p + 96` is **not** reused. These are additive terms, never folded into the base estimate, and are published from T7.2 on (F123).

### 4.7 Evaluation, adapter and derivative estimates (v1)

| Operation | Work | Additional memory |
|---|---|---|
| Scalar `Evaluate` | `2·p + 5` = **`9`** (Horner `2·p`, normalization `2`, domain test `2`, finiteness `1`) | `96` (`NumericResult<double>` wrapper) |
| Batch `EvaluateMany`, `C` coordinates | `(2·p + 2)·C + 4` = **`6·C + 4`** | `16·C + 384` (`Coordinates` `8·C` + `Values` `8·C` + two `32` headers + `CurveEvaluationResult` `96` + `NumericResult` wrapper `96` + warning storage `96`) |
| Adapter `FromSampledSeries`, `N` values | `2·N + 4` | `8·N + 32` (one coordinate `ImmutableArray` plus one header); dependent values shared by reference, not charged |
| `EvaluateDerivative` (T7.3, order `k`) | `2·p + 2·k + 6` | `96` |

Warning storage is charged once per operation as `96` (one `NumericWarning` object allowance) because T7.1 publishes at most one warning (`curve.ill_conditioned` under `AllowWithWarning`; `curve.extrapolation_evaluated` from T7.3). A second warning is not reachable in T7.1.

### 4.8 Budget boundary examples (concrete, v1)

| Call | Estimate | Budget | Outcome |
|---|---|---|---|
| `Fit`, `N = 1 000` | `W = 107·1 000 + 254 = 107 254`; `M = 48·1 000 + 1 760 = 49 760` | `MaxIterations = 107 254`, `MaxMemoryMegabytes = 1` (`1 048 576` bytes) | admitted — work exactly equals the iteration budget and equality is admitted (accepted `>` comparison) |
| `Fit`, `N = 1 000` | `W = 107 254` | `MaxIterations = 107 253` | rejected `curve.resource_budget_exceeded`, stage `InputValidation`, no `FailureDiagnostics` payload |
| `Attempt`, `N = 1 000` | `W = 109·1 000 + 273 = 109 273`; `M = 48·1 000 + 2 752 = 50 752` | `MaxIterations = 109 273`, `MaxMemoryMegabytes = 1` | admitted |
| `Attempt`, `N = 22 000` | `M = 48·22 000 + 2 752 = 1 058 752` | `MaxMemoryMegabytes = 1` (`1 048 576`) | rejected `curve.resource_budget_exceeded` at preflight (`1 058 752 > 1 048 576`) |
| Scalar `Evaluate` | `W = 9`, `M = 96` | any budget with `MaxIterations ≥ 1` | admitted |
| `EvaluateMany`, `C = 1 000` | `W = 6·1 000 + 4 = 6 004`; `M = 16·1 000 + 384 = 16 384` | `MaxIterations = 6 004`, `MaxMemoryMegabytes = 1` | admitted |
| `EvaluateMany`, `C = 65 513` | `M = 16·65 513 + 384 = 1 048 592` | `MaxMemoryMegabytes = 1` (`1 048 576`) | rejected; the last admitted `C` is `65 512` (`1 048 576`, exactly equal to the budget) |

### 4.9 Admission, lifetime and precedence rules (F124)

- **Additional operation allocations** (transient + retained, §4.3/§4.4) are what preflight compares against `MaxMemoryMegabytes · 1 048 576`. They are an upper bound on peak-live memory, not a measurement.
- **Retained-memory lifetime obligations** (the retained subtotal of §4.3, `16·N + 440` bytes at `p = 2`) are reported separately as the bytes that remain reachable from a published result for the result's whole lifetime; they are a subset of the admission charge, never a second charge.
- Admission fails only on strict `>` against `MaxIterations` and `MaxMemoryMegabytes · 1 048 576`; an estimate exactly equal to either budget is admitted (mirrors the accepted `>` comparison).
- **Validation precedence (fixed, F119/F122/F123/F124):** argument/enum validation → degree stage guard (`curve.invalid_degree`, U-5 resolved) → resource preflight (work and memory, `Attempt` costs reserved here) → finite-input validation → normalization (`curve.numerical_failure`) → factorization → non-finite singular value (`curve.numerical_failure`) → rank deficiency (`curve.rank_deficient`) → condition number (`curve.ill_conditioned`) → publication. No unbounded work precedes reservation.
- **Initial execution checkpoint:** `CheckExecution(context, stopwatch, "preflight")` runs before any allocation and before the finite-input scan, so a pre-cancelled context performs no allocation.
- T7.2–T7.4-specific inventories (polynomial design, singular-value retention publication, derivative and extrapolation surfaces) are deferred to their own design gates and are not estimated here.

## 5. Cancellation, deadline and atomic-publication contract

- **Initial execution checkpoint:** `CheckExecution(context, stopwatch, "preflight")` runs before any allocation and before the finite-input scan; a pre-cancelled context performs no allocation.
- Preflight (work/memory) runs before finite-input validation and processing (accepted ordering): no unbounded work precedes reservation.
- `CheckExecution` at every phase boundary and inside per-sample/per-parameter loops; cancellation checked before deadline (cancellation precedence).
- Final publication checkpoint after the complete immutable `NumericResult<T>` wrapper (incl. warning storage) is built; an interrupted publication returns only the execution-control failure and publishes no partial diagnostics.
- **Uninterruptible regions:** the bounded limb conversions and the final immutable publication; the Math.NET thin-QR/SVD calls are synchronous library calls with no hook — cancellation latency is bounded only by the whole factorization (stated, not obscured).

## 6. Reuse requirements (no reimplementation)

- Reuse `FixedBinary64Math`/`ExactBinary64Accumulator` (same assembly) for exact SSE/moment needs rather than re-deriving. The T7.1 residual RMS path (F118) calls `TryAddSquare` and `TryRoundSquareRootRatioToDouble` **directly on `ResidualValues`**.
- The `SampledSeries`-based owners (`ResidualDescriber`, `DescriptiveStatisticsAnalyzer`, `TrendR2Calculator.TryEvaluate`) are **not** called in T7.1: reaching them would require a synthetic `TimeAxis` or a `HarmonicFitResult`, both forbidden by F118. They remain available in T7.4 only where the caller already owns a genuine `SampledSeries`, with explicit coordinate, unit, ordering and identity semantics.
- **Do not call `FitQualityAnalyzer.Analyze`** — it is hard-wired to `HarmonicFitResult` and its result carries `HarmonicFitDiagnostics` (F110); harmonic models are never adapted to feed these APIs.
- Reuse the accepted rank/condition formulas and `IllConditioningPolicy`; do not fork them.
- **Do not call the harmonic `TryScaleProductQuotient`** — it is `private static` inside `HarmonicRegressor` and is not reachable from the curve layer. The curve layer provides its own `CurveFitting`-local overflow-aware rescaling helper implementing the same numerical approach (exponent/mantissa decomposition with `Math.ILogB` and `Math.ScaleB`, mantissa renormalization into `[1, 2)`, zero short-circuit returning exactly `0`, and a finite-nonzero result guard). No accepted harmonic behavior is modified, duplicated as a public API, or reached by reflection.
- Do **not** reuse the harmonic basis block, frequency validation, Nyquist bounds, amplitude/phase publication, or `model.*`/`harmonic.*` codes.

## 7. Prohibited in T7

Multivariate, weighted/robust regression, nonlinear optimization, splines/LOESS, automatic degree selection, automatic forecasting, ML, financial logic, new serialization schemas, new dependencies, changes to any accepted contract, and any change to Aetherion/DataBench or Aetherion's frozen FD5 protocols / pinned TensorSpace dependency.

## 8. Acceptance criteria for T7.1–T7.4

- Whole-solution Release build with `0 Warning(s) / 0 Error(s)`; 990 accepted tests byte-identical and green on Windows and Ubuntu.
- Independent fixtures with predeclared tolerances (never tuned to production output); the production backend is never the sole reference.
- Explicit failures for invalid axis kind, non-finite inputs, insufficient samples, rank deficiency, ill-conditioning, cancellation, deadline and budget.
- Cross-platform CI green; isolated NuGet package-consumer validation (T7.4); no dependency/package-version/serialization change.
