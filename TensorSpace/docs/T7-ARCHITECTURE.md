# T7 General-Purpose Curve Fitting and Regression — Architecture and Design

**Status:** T7.0 design proposal only. No production API, no test, no package, no dependency and no schema change is claimed or implemented by this document. Nothing here authorizes T7.1. Every decision below is a **proposal pending independent architectural and numerical review**.
**T7.0 baseline:** the documentation-only acceptance head `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`. The last independently accepted T6 source head is `650b83d5871809ae22aa2937927d84808ad3bc41`; T0–T6 (including T2.6) remain accepted and closed and are not reopened by this document.
**Method:** every "existing implementation" claim below was read from the accepted TensorSpace source tree in this workspace at that baseline. The harmonic solver's numerical contracts were inspected, not assumed (§3 records what was verified).

---

## 1. Objective and boundary

T7 adds a **domain-independent curve-fitting and regression capability** to `TensorSpace.SignalProcessing`. Initial scope:

- Univariate **linear** least-squares regression (degree 1).
- Univariate **polynomial** least-squares regression (degree `d ≥ 0`, subject to §4.2).
- **Immutable fitted models** with provenance and a model descriptor.
- **Model evaluation** at arbitrary coordinates, with an explicit extrapolation policy.
- **First and second derivatives** in original coordinate units.
- **Numerical diagnostics** (rank, conditioning, singular-value retention, residuals) and explicit failure reporting.

The capability is **general-purpose mathematics**. It introduces **no financial, calendar, trading or forecasting semantics**. It does not prescribe an analysis methodology; it fits a mathematical curve and reports what it did.

Boundary: this is a new sibling namespace `TensorSpace.SignalProcessing.CurveFitting`. It reuses the accepted Core contracts (`NumericResult<T>`, `NumericContext`, `NumericBudget`, `AlgorithmDescriptor`, `AnalysisMetric`) and the accepted Analysis owners (SSE/RMSE/MAE/SST/R², source verification) **by calling them**, not by re-deriving them. It does **not** reuse the harmonic basis, the harmonic error-code namespace, or the harmonic model type ids.

## 2. TensorSpace source inventory (read at the baseline)

### 2.1 Core contracts (reused unchanged)

- `Core/Data/SampledSeries.cs` — `sealed class`, `ImmutableArray<double> _values`, `TimeAxis Axis`, `ValueUnit`, `MissingValuePolicy { RejectMissing, AllowMissing }`, `InfiniteValuePolicy { RejectInfinity, AllowInfinity }`, `Count`, `Values`, `this[int]`. Stores **only y-values**; the abscissa is owned by `TimeAxis`.
- `Core/Data/TimeAxis.cs` — `TimeAxisKind { Uniform, Timestamped }`. `Uniform` = scalar `SampleInterval` + unit; `Timestamped` = `ImmutableArray<DateTimeOffset>` (calendar). `TryGetUniformSampleInterval(out double, out string?)`.
- `Core/Diagnostics/NumericResult.cs` — `sealed class NumericResult<T>`: `IsSuccess`, `Value`, `ErrorCode`, `ErrorMessage`, `Warnings`, `Success(...)`, `Failure(code, message, warnings)`, `TryGetValue`, `TryGetError`.
- `Core/Diagnostics/NumericWarning.cs` — `sealed record NumericWarning(code, message)`.
- `Core/Execution/NumericContext.cs` — `sealed record` with `Seed`, `RelativeTolerance = 1e-8`, `AbsoluteTolerance = 1e-10`, `Budget`, `MissingValuePolicy`, `InfiniteValuePolicy`, `CancellationToken`.
- `Core/Execution/NumericBudget.cs` — `sealed record (maxIterations = 100_000, maxMemoryMegabytes = 1024, maxWallClockTime = 2 min)`.
- `Core/Metadata/AlgorithmDescriptor.cs` — `sealed record (id, version, capability, requiredSamplingAssumption, optionsSchemaVersion, outputSchemaVersion)`; `AlgorithmCapability { Transform, Decompose, Fit, Predict, Utility }`.

### 2.2 Harmonic fitting (the pattern to mirror, not to reuse as an engine)

Verified from source at the baseline:

- **Solver:** Math.NET Householder **thin-QR** for the solve plus a **singular-value-only SVD of the thin-QR `R` factor** for rank/condition. `factorization = design.QR(QRMethod.Thin)`; `upper = factorization.R`; `upper.Svd(computeVectors: false)`; `scaledSolution = factorization.Solve(...)`. `SolverName = "Math.NET Numerics Householder QR and singular-value-only SVD"`, `SolverVersion = "5.0.0"`.
- **Rank:** `RankTolerance = max(sampleCount, parameterCount) · MachineEpsilon · σ_max`, `MachineEpsilon = 2.2204460492503131e-16` (≈ 2⁻⁵²), strict `sv > tol`. `rank < parameterCount` ⇒ `harmonic.rank_deficient`.
- **Conditioning:** `ConditionNumber = σ_max/σ_min`; `IllConditioningThreshold = 1/√MachineEpsilon = 2²⁶ = 67 108 864`; rejection is strict `κ > threshold` (equality accepted); `IllConditioningPolicy { Reject, AllowWithWarning }`.
- **Design normalization:** `HarmonicDesignConvention { ColumnNormalized }` — each design column divided by its Euclidean norm (computed with a scaled `sumSquares` recurrence); observations scaled by `max|obs|` and coefficients rescaled back via `TryScaleProductQuotient`.
- **Basis:** hard-wired sinusoidal — `1`, optional centered index, `cos`/`sin` pairs at fixed frequencies in `(0, 0.5)`.
- **Execution:** `CheckExecution(context, stopwatch, phase)` at every phase boundary and inside per-sample loops; versioned work/memory estimates; `HarmonicFitFailureStage` (18 members); `HarmonicFitAttempt`/`HarmonicFitFailureDiagnostics` for diagnostics on rejected fits.

### 2.3 Harmonic model and evaluation (the shape to mirror)

- `HarmonicModelSnapshot { Descriptor, Parameters, FitProvenance? }` — immutable root; cross-object consistency validated in the constructor.
- `HarmonicModelParameters` — `TrainingSampleCount`, `CenterSampleIndex` (must equal `(N−1)/2`), `SampleInterval`, `SampleIntervalUnit`, `ValueUnit`, `InterceptAtCenter`, `LinearTrendSlopePerSample?`, `ImmutableArray<HarmonicModelComponent>`.
- `HarmonicModelDescriptor` — identity ids, `SchemaVersion`, `CapabilityIds` (`evaluate.scalar`/`evaluate.batch`), `CoordinateSystemId`, `CoefficientConventionId`, `RequiredFeatures`, whitelist validation, `Current` constant.
- `HarmonicModelEvaluator.Evaluate(snapshot, sampleIndex, context, options) → NumericResult<double>`; `EvaluateMany(...) → NumericResult<HarmonicEvaluationResult>`. `HarmonicEvaluationOptions { AllowExtrapolation = false }`. Range check on training interval `[0, N−1]`; `ExtrapolatedCoordinateCount`; warning `model.extrapolation_evaluated`. **No derivative methods exist.**
- Overflow/underflow: `ScaledCompensatedSum` accumulator, finiteness guards, `MaximumPhaseCycles = 4_503_599_627_370_496d` (2⁵²) guard, `Math.SinCos`.
- Bridge: `HarmonicFitResultExtensions.ToModelSnapshot(fitResult)`.

### 2.4 Analysis owners (reused by calling, never re-derived)

- `Analysis/AnalysisMetric.cs` — `AnalysisMetricState { NotRequested, Available, MathematicallyUndefined }` + reason code; `AnalysisMetricReasonCodes`; `AnalysisErrorCodes` (`NumericalFailure`, `NonFiniteInput`, `InsufficientSamples`, `InvalidAxisKind`, `ResourceBudgetExceeded`, `TimeBudgetExceeded`, `CancellationRequested`, `SourceSeriesMismatch`).
- `Analysis/Statistics/DescriptiveStatisticsAnalyzer.cs` — exact big-integer accumulation + single correctly-rounded conversion; mean, population/sample variance, std-dev, RMSE, `MeanAbsoluteValue` (about zero, flag `1 << 11` = 2048).
- `Analysis/FitQuality/FitQualityAnalyzer.cs` — `TotalSumOfSquares` (SST), `CoefficientOfDetermination` (R²), `SourceVerification`; `FitQualitySelection { None, TotalSumOfSquares=1, CoefficientOfDetermination=2, All=3 }`.
- `Analysis/Residual/ResidualDescriber.cs` — `Energy` (exact SSE), `Statistics`; bitwise residual-consistency predicate.
- `Analysis/Trends/TrendR2Calculator.cs` — `TryEvaluate(...)` computes the single exact rational `(C − N·SSE)/C`; shared verbatim by `FitQualityAnalyzer` and `TrendAnalyzer`.
- `Analysis/Trends/TrendResourceEstimator.cs` — saturating-arithmetic work/memory estimates; `TrendFitDiagnostics { ParameterCount, NumericalRank, RankTolerance, ConditionNumber, IllConditioningPolicy }`.
- `Numerics/FixedBinary64Math.cs` (`internal static`, `MomentLimbCount = 67`, `RationalConversionWorkspaceLimbCount = 68`) and `Numerics/ExactBinary64Accumulator.cs` (`internal sealed`, `LimbCount = 34`) — exact accumulation and correctly-rounded conversion primitives.

### 2.5 Accepted documentation constraints already in force

- `ADR-T2-006` — goodness of fit is a separate Analysis operation that owns the source series; source relationship is a verification predicate, never stored identity; exact arithmetic is reused, not reinvented; singular values are of the normalized design; rank deficiency is always a failure.
- `ADR-T5-006` — undefined metrics vs failures are distinct channels.
- `ADR-T6-001` — a general capability reuses the backend through an isolated instance and does not mutate process-global state; estimates are operation-owned engineering estimates, not ceilings.

## 3. Independence and non-duplication rules

1. The harmonic fitter is **not** a general least-squares engine. Its basis block is hard-wired sinusoidal, its frequencies are validated in `(0, 0.5)`, its error codes are `harmonic.*`, and its model type ids are harmonic. T7 introduces a new fitter that reuses the **numerical kernel approach** (thin-QR + SVD-of-R for rank/condition) and the **conditioning/execution/resource patterns**, but replaces the basis, the option set, the error-code namespace and the model type ids.
2. T7 does **not** modify `SampledSeries`, `TimeAxis`, `NumericResult<T>`, `NumericContext`, `NumericBudget`, `AlgorithmDescriptor`, `AnalysisMetric`, or any accepted T2.6/T5/T6 contract.
3. T7 does **not** re-derive SSE, RMSE, MAE, SST or R². It consumes the accepted owners.
4. T7 does **not** reuse the `model.*` error-code namespace (that is the accepted harmonic evaluation contract). It introduces `curve.*` codes.
5. The exact-accumulation primitives (`FixedBinary64Math`, `ExactBinary64Accumulator`) are `internal` to `TensorSpace.SignalProcessing`. A curve-fit operation in the same assembly may call them; a new assembly could not without promoting them, which is not authorized in T7.0.

---

## 4. Proposed architecture (design only)

### 4.1 Input representation

**Primary entry point — a new domain-independent observation contract:**

```
TensorSpace.SignalProcessing.CurveFitting.ObservationSet
	sealed class, ImmutableArray<double> _independent, _dependent
	IndependentUnit : string (trimmed, non-blank)
	DependentUnit   : string (trimmed, non-blank)
	Count, IndependentValues, DependentValues, this[int] -> dependent
	TryGetIndependentAt(int) -> (x, ok)
```

Rationale: `SampledSeries`/`TimeAxis` cannot express irregular non-time coordinates (§2.1, §3 rule 1). `ObservationSet` mirrors the `SampledSeries` **storage idiom** (sealed class, `ImmutableArray<double>`, get-only properties, eager constructor validation) but owns an explicit `x` array.

**Convenience entry point — a uniform-axis adapter:** `FromSampledSeries(SampledSeries)` is permitted **only** when `TryGetUniformSampleInterval` succeeds, synthesizing `x[i] = x₀ + i·Δ`. It is rejected for a `Timestamped` axis. This keeps the general math usable for plain sequences while allowing a regularly-spaced series to feed in.

Defined input policy (all proposals):

| Concern | Proposed policy |
|---|---|
| Ownership / immutability | Inputs defensively copied into `ImmutableArray<double>` at construction; the model never retains a caller array. |
| Coordinate and value units | `IndependentUnit` and `DependentUnit` are carried, never converted (mirrors `ValueUnit` handling). |
| Duplicate coordinates | Permitted. Duplicate `x` does not by itself make the design rank-deficient for a degree-`d ≥ 1` fit, but a design whose columns become linearly dependent is caught by the rank check. |
| Unordered coordinates | Permitted. No sorting is imposed; the design rows follow input order. |
| Minimum sample counts | `N ≥ p = d + 1` required (else `curve.insufficient_samples`); `N ≥ 2` for any fit. |
| Non-finite observations | `NaN` ⇒ `curve.missing_observation`; `±Infinity` ⇒ `curve.non_finite_input` (no imputation; mirrors harmonic screening). |
| Degenerate coordinate ranges | All-`x`-equal ⇒ design rank-deficient for `d ≥ 1` ⇒ `curve.rank_deficient` (or a dedicated `curve.degenerate_coordinate_range`, an open question Q-11). |
| Rank-deficient / underdetermined | `rank < p` ⇒ failure (initial scope); minimum-norm/pseudoinverse is a deferred future candidate, not implemented. |

No financial or calendar semantics are introduced. `ObservationSet` is unit-free mathematics; units are opaque strings carried for the caller.

### 4.2 Regression model

**One coherent numerical foundation shared by linear and polynomial regression**, not two independent solvers. A polynomial fitter of degree `d` builds a `d+1`-column design; the linear case is `d = 1`. The same kernel, conditioning pipeline, rank policy and resource estimator serve both.

- **Ordinary, unweighted least squares** only in the initial scope. No weights, no IRLS, no regularization.
- **Intercept:** the constant column `φ₀ ≡ 1` is always present (affine fit). Degree `d = 0` fits a constant; **degree zero is supported** and returns the mean of `y` (open question Q-3 whether degree 0 is in T7.1 or T7.2 scope).
- **Design matrix:** `A[i, j] = φⱼ(x̂[i])` where `x̂` is the normalized abscissa (§4.2 coordinate normalization) and `φⱼ` is the chosen basis.
- **Coordinate normalization and scaling:** the abscissa is shifted and scaled before the basis is built — `x̂ = (x − x₀)/s` with `x₀` a center (e.g. mean or midpoint of the observed `x`) and `s` a spread (e.g. half-range or standard deviation). This is the accepted column-normalization approach generalized to a **coordinate** transform, and it is the reason a normalized representation is preferred over expanded original-coordinate coefficients (large offsets, narrow ranges).
- **Polynomial basis — open question Q-1 (the central decision):**
  - **Option A — normalized monomial basis** `φⱼ(x̂) = x̂ʲ`. Simple, directly interpretable coefficients in the normalized coordinate; still ill-conditioned for high `d`.
  - **Option B — shifted/scaled Chebyshev basis** `Tⱼ(x̂)`. Best-conditioned, most stable evaluation and differentiation via recurrence, but coefficients are not the "textbook polynomial" and require a documented conversion.
  - **Recommendation:** carry the model in a **normalized basis** (Option A as the initial proposal, Option B as a recorded alternative) and **never** publish expanded original-coordinate monomial coefficients as the primary representation. Justify in `T7-NUMERICAL-SPEC.md` with conditioning evidence.
- **Solver selection — open question Q-2 (QR vs SVD), justified in `T7-NUMERICAL-SPEC.md`:**
  - **QR (thin) for the solve + SVD-of-`R` for rank/condition** — the accepted harmonic approach. Chosen for T7: it reuses the existing Math.NET dependency, matches the accepted conditioning semantics, and avoids a second solver.
  - **Full SVD for the solve** — would permit a minimum-norm solution for rank-deficient systems and direct singular-value access, but changes the accepted "rank deficiency is always a failure" policy and adds a different numerical path. Deferred.
  - **Normal equations (`AᵀA` / `AᵀA c = Aᵀy`) — rejected.** It squares the condition number (`κ(AᵀA) = κ(A)²`), so it is not selected for implementation convenience. Recorded as rejected with evidence.
- **Rank and conditioning policies:** reuse `max(m,p)·ε·σ_max` tolerance, strict `>` rank count, `1/√ε` threshold, `IllConditioningPolicy { Reject, AllowWithWarning }`. Rank deficiency is a failure in the initial scope.
- **Immutable model representation:** `CurveModelSnapshot { Descriptor, Parameters, FitProvenance? }` mirroring `HarmonicModelSnapshot`.
- **Coefficient interpretation:** coefficients are in the **normalized basis and normalized coordinate**; the snapshot records `x₀`, `s`, the basis kind, and the coefficient convention so evaluation and derivatives can map back to original units.

### 4.3 Model evaluation

**Fitting a model and evaluating a model are separate operations**, mirroring the accepted harmonic separation (`HarmonicFitResult` → `ToModelSnapshot` → stateless `HarmonicModelEvaluator`).

```
CurveFitResult.ToModelSnapshot()            -> CurveModelSnapshot   (bridge, T7.1)
CurveModelEvaluator.Evaluate(snapshot, x, context, options)          -> NumericResult<double>
CurveModelEvaluator.EvaluateMany(snapshot, xs, context, options)     -> NumericResult<CurveEvaluationResult>
CurveModelEvaluator.EvaluateDerivative(snapshot, x, order, context, options) -> NumericResult<double>   (T7.3)
```

Defined evaluation policy (proposals):

| Concern | Proposed policy |
|---|---|
| In-range evaluation | `x` within the observed `[x_min, x_max]` evaluates normally. |
| Explicit extrapolation | `CurveEvaluationOptions { AllowExtrapolation = false }` (reject by default). The range is the observed **x-range**, not a sample-index interval. Out-of-range with `AllowExtrapolation = false` ⇒ `curve.extrapolation_not_allowed`; with `true` ⇒ counted as `ExtrapolatedCoordinateCount` and warned `curve.extrapolation_evaluated`. |
| First / second derivatives | `order ∈ {1, 2}`. Derivatives are expressed in **original coordinate units** (the `1/s` and `1/s²` scaling factors from the normalized basis are applied). Higher orders are out of scope. |
| Overflow / underflow | Scaled compensated accumulation + finiteness guards (mirrors `ScaledCompensatedSum`); a non-representable result ⇒ `curve.numerical_failure`. Underflow of a nonzero to zero warns `curve.nonzero_underflow`. |
| Stable evaluation | Horner's rule on the normalized basis (Clamped/binary splitting for overflow safety is an open question Q-8). Trig reduction is **not** used (that is harmonic-specific). |
| Coordinate normalization / derivative scaling | Evaluation maps `x → x̂ = (x − x₀)/s`, evaluates in the normalized basis, and scales derivatives by `s⁻¹` (first) and `s⁻²` (second). |

**Fitting a mathematical curve does not establish predictive validity.** No automatic forecasting behavior is introduced; extrapolation is an explicit, opt-in, warned operation and the contract states that no predictive accuracy is implied (mirrors the accepted `model.extrapolation_evaluated` warning wording).

### 4.4 Diagnostics

Diagnostics reuse the accepted three-channel mechanism and the accepted metric owners; they add only a curve-fit carrier.

- **Sample count and parameter count:** `CurveFitDiagnostics.SampleCount`, `ParameterCount` (`p = d + 1`).
- **Numerical rank:** reuse `max(m,p)·ε·σ_max` tolerance, strict `>`.
- **Condition number and its precise interpretation:** `κ = σ_max/σ_min` of the **column-normalized, coordinate-normalized** design; the contract states `A = A_s·diag(sⱼ)` so `κ(A) ≠ κ(A_s)` in general (same trap as T2.6 row 11).
- **Singular-value retention:** `CurveSingularValueRetention { None, Extrema, FullArray }` mirroring `HarmonicSingularValueRetention`; carrier `CurveSolverDiagnostics` (T7.2). Values are of the normalized design, published unordered, never in a portable snapshot or serialization.
- **Fitted observations and residuals:** `CurveFitResult.FittedSeries` and `ResidualSeries` at the observed coordinates; residual definition `y[i] − ŷ[i] == r[i]` (bitwise), enabling the accepted consistency predicate.
- **SSE, RMSE, MAE, SST, R²:** **consumed from the accepted owners** (`ResidualDescriber.Energy`, `DescriptiveStatisticsAnalyzer`, `FitQualityAnalyzer`/`TrendR2Calculator`), not re-derived. The curve-fit layer may carry references to those results, never duplicate fields.
- **Source identity and verification:** reuse `SourceVerificationMode`/`SourceVerificationVerdict` tiers and the bitwise predicate; a stored fingerprint remains deferred (mirrors T2.6 row 16).
- **Unavailable vs undefined vs failed:** `AnalysisMetricState { NotRequested, Available, MathematicallyUndefined }` + reason codes for per-metric state; `NumericResult.Failure` with `curve.*` codes for operation failure. `ConditionNumberAvailable` distinguishes unavailable diagnostics from numerical failure (mirrors `HarmonicFitFailureDiagnostics`).

T7 does **not** change accepted T2.6 contracts and does **not** duplicate existing authoritative metric implementations.

### 4.5 Execution and resource contracts

Follow established TensorSpace conventions exactly:

- **Argument validation:** eager exceptions (`ArgumentNullException.ThrowIfNull`, `ArgumentOutOfRangeException`, `ArgumentException`, `Enum.IsDefined` via the accepted `ValidateEnum` guard) for contract/option construction; `NumericResult.Failure` with `curve.*` codes for computational/domain failures.
- **Cancellation and deadlines:** `CheckExecution(context, stopwatch, phase)` at every phase boundary and inside per-sample/per-parameter loops; `_elapsedTimeProvider` hook for deterministic deadline tests.
- **Checked resource estimation:** versioned work/memory estimates (new `CurveResourceEstimator`), preflight before any data scan (mirrors `TrendResourceEstimator` and `HarmonicRegressor.EstimateWork`). Work model proposal `2·m·p + 2·m·p² + 4·p³ + O(m)` (same shape as the harmonic estimate, re-derived and versioned for the polynomial basis in `T7-IMPLEMENTATION-PLAN.md`).
- **Work and memory preflight:** compare estimates to `context.Budget.MaxIterations` and `MaxMemoryMegabytes · 1 048 576` before work.
- **Execution checkpoints:** per-phase checkpoints plus a **final publication checkpoint** after the complete immutable `NumericResult<T>` wrapper (including warning storage) is constructed; an interrupted publication returns only the execution-control failure (mirrors F84/F61).
- **Atomic result publication:** the complete carrier is built before the final checkpoint; no half-populated publication.
- **Thread safety and immutable results:** all result/model types `sealed` with get-only properties and `ImmutableArray` storage; no shared mutable state; no process-global backend mutation.
- **Backend operations where interruption cannot be guaranteed:** the Math.NET thin-QR and SVD calls are synchronous library calls with **no cancellation hook**; cancellation latency is bounded only by the whole factorization. This limitation is stated, not obscured (mirrors `ADR-T6-001`).
- **Resource-estimation assumptions and retained-memory obligations:** estimates are operation-owned engineering estimates, not peak-live memory or cumulative-allocation ceilings; retained source references (if a verification tier retains the consumed arrays) are accounted separately from additional allocation.

---

## 5. Proposed milestone sequencing (design only; authorization is separate)

- **T7.1 — Linear regression.** The approved linear foundation: `ObservationSet`, the degree-1 design builder, the shared QR+SVD-of-R kernel, the immutable `CurveModelSnapshot`/descriptor/provenance family, the `ToModelSnapshot` bridge, in-domain scalar/batch evaluation, and essential in-domain diagnostics (rank, condition, residuals, solver identity). No derivatives, no extrapolation surface beyond the default reject.
- **T7.2 — Polynomial regression.** Extend the foundation to degree `d ≥ 2` (and settle degree 0), the polynomial basis and coordinate normalization, rank/conditioning/singular-value-retention policies, and versioned resource estimates for the polynomial design.
- **T7.3 — Model evaluation and derivatives.** Complete the evaluation surface: first and second derivatives in original units, the explicit extrapolation policy over the observed x-range, stable evaluation, and overflow/underflow handling.
- **T7.4 — Scientific validation and closure.** Cross-platform validation, independent numerical-reference comparisons, resource characterization, scientific-consumer integration, isolated NuGet package-consumer validation, and closure documentation.

The exact boundaries are finalized during T7.0 (this document) without beginning implementation.

## 6. Explicit exclusions (not part of T7)

Multivariate regression; weighted and robust regression; nonlinear optimization; splines and LOESS; automatic polynomial-degree selection; automatic forecasting; machine learning; financial analysis and trading logic; new serialization schemas; new production dependencies or packages without approval. These are recorded as **future candidates, not implementation commitments**.

## 7. Open architectural questions (decision register Q-1 … Q-12)

Each is unresolved at T7.0 and requires independent review before T7.1. None is resolved by this document; they are recorded explicitly.

| Q | Question | Alternatives / current lean |
|---|---|---|
| Q-1 | Polynomial basis: normalized monomial vs Chebyshev? | Lean: normalized monomial as primary, Chebyshev as recorded alternative; justified by conditioning evidence in `T7-NUMERICAL-SPEC.md`. |
| Q-2 | Solver: QR+SVD-of-R vs full SVD vs normal equations? | Lean: QR+SVD-of-R (reuse accepted approach). Normal equations **rejected** (squares `κ`). Full SVD deferred. |
| Q-3 | Degree zero in T7.1 or T7.2? | Lean: T7.2 (keep T7.1 to genuine degree-1 linear). |
| Q-4 | Coordinate normalization: center = mean vs midpoint; spread = half-range vs std-dev? | Lean: midpoint + half-range (deterministic, no extra pass); recorded alternative mean + std-dev. |
| Q-5 | Rank-deficient systems: always-fail vs minimum-norm? | Lean: always-fail (initial scope); minimum-norm deferred. |
| Q-6 | Extrapolation range: observed `[x_min, x_max]` vs a caller-supplied domain? | Lean: observed x-range, with an optional explicit domain in T7.3. |
| Q-7 | Derivative orders: fixed {1,2} vs a general order? | Lean: fixed {1,2}; general order out of scope. |
| Q-8 | Stable evaluation: Horner vs Clamped/binary splitting? | Lean: Horner with scaled compensated accumulation; Clamped recorded as an overflow-safety alternative. |
| Q-9 | Error-code namespace: `curve.*` (new) vs reuse `model.*`? | Lean: new `curve.*`; `model.*` is the accepted harmonic contract and must not be shared. |
| Q-10 | Source verification tiers for curve fits: reuse `SourceVerificationMode`/`Verdict` unchanged vs a curve-specific tier? | Lean: reuse unchanged; fingerprint deferred. |
| Q-11 | Degenerate coordinate range: dedicated code vs `curve.rank_deficient`? | Lean: `curve.rank_deficient` (no new code) unless review finds the distinction necessary. |
| Q-12 | `ObservationSet` in `TensorSpace.Core` vs `TensorSpace.SignalProcessing.CurveFitting`? | Lean: SignalProcessing (Core is frozen; a new Core type would change accepted Core boundaries). |
