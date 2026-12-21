# T7 General-Purpose Curve Fitting and Regression — Architecture and Design

**Status:** T7.0 design proposal, **refined by T7.0-R1, T7.0-R2 and T7.0-R3** (see `T7.0-REVIEW-REFINEMENT.md`, `T7.0-R2-REVIEW-REFINEMENT.md` and `T7.0-R3-REVIEW-REFINEMENT.md`). No production API, no test, no package, no dependency and no schema change is claimed or implemented by this document. Nothing here authorizes T7.1. Decisions below reflect the finalized register (D-1…D-24).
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
- **Design normalization:** `HarmonicDesignConvention { ColumnNormalized }` — each design column divided by its Euclidean norm (computed with a scaled `sumSquares` recurrence); observations scaled by `max|obs|` and coefficients rescaled back via `TryScaleProductQuotient` (harmonic-internal `private static`; the curve layer specifies its own local helper, D-23/F126).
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

**Convenience entry point — a uniform-axis adapter:** `FromSampledSeries(SampledSeries)` is permitted **only** when `TryGetUniformSampleInterval` succeeds, synthesizing **origin-zero** coordinates `x[i] = i · Δ` (F123 — the adapter never infers an origin). It is rejected for a `Timestamped` axis. `IndependentUnit` is the axis interval unit and `DependentUnit` the series value unit; each product `i · Δ` is representability-checked. Full contract in `T7-PUBLIC-CONTRACTS.md` §3.

Defined input policy (all proposals):

| Concern | Proposed policy |
|---|---|
| Ownership / immutability | Inputs defensively copied into `ImmutableArray<double>` at construction; the model never retains a caller array. |
| Coordinate and value units | `IndependentUnit` and `DependentUnit` are carried, never converted (mirrors `ValueUnit` handling). |
| Duplicate coordinates | Permitted. Duplicate `x` does not by itself make the design rank-deficient for a degree-`d ≥ 1` fit, but a design whose columns become linearly dependent is caught by the rank check. |
| Unordered coordinates | Permitted. No sorting is imposed; the design rows follow input order. |
| Minimum sample counts | `N ≥ max(2, d + 1)` required (D-4); else `curve.insufficient_samples`. |
| Non-finite observations | `NaN` ⇒ `curve.missing_observation`; `±Infinity` ⇒ `curve.non_finite_input` (no imputation; mirrors harmonic screening). |
| Degenerate coordinate ranges | All-`x`-equal ⇒ `s = 0` ⇒ design rank-deficient for `d ≥ 1` ⇒ **`curve.rank_deficient`** (D-15/F119). For `d == 0` (T7.2) the convention `x₀ = xmin, s = 1` makes the constant fit succeed. A dedicated `curve.degenerate_coordinate_range` code is **not** introduced — the R1 open item U-1 is resolved in favour of `curve.rank_deficient`. |
| Rank-deficient / underdetermined | `rank < p` ⇒ failure (initial scope); minimum-norm/pseudoinverse is a deferred future candidate, not implemented. |

No financial or calendar semantics are introduced. `ObservationSet` is unit-free mathematics; units are opaque strings carried for the caller.

### 4.2 Regression model

**One coherent numerical foundation shared by linear and polynomial regression**, not two independent solvers. A polynomial fitter of degree `d` builds a `d+1`-column design; the linear case is `d = 1`. The same kernel, conditioning pipeline, rank policy and resource estimator serve both.

- **Ordinary, unweighted least squares** only in the initial scope. No weights, no IRLS, no regularization.
- **Intercept:** the constant column `φ₀ ≡ 1` is always present (affine fit). Degree `d = 0` fits a constant and returns the mean of `y`; **degree zero begins in T7.2** (D-3), so **T7.1 is degree 1 only** (F123) and any other degree fails `curve.invalid_degree`. Minimum sample count is `N ≥ max(2, d + 1)` (D-4).
- **Design matrix:** `A[i, j] = φⱼ(x̂[i])` where `x̂` is the normalized abscissa (§4.2 coordinate normalization) and `φⱼ` is the chosen basis.
- **Coordinate normalization and scaling (D-5, F111, F119):** the abscissa is shifted and scaled before the basis is built — `x̂ = (x − x₀)/s` with `x₀` the **sign-aware midpoint** (`(xmin + xmax)/2` when the endpoints have opposite signs, otherwise `xmin + (xmax − xmin)/2`) and `s = max(|xmin − x₀|, |xmax − x₀|)`, the **maximum distance from the center to either endpoint**. The unconditional midpoint and the half-range scale are **withdrawn** (both overflow for opposite maximum finite values). `x₀` is validated finite, `s` is validated finite and strictly positive, and every `x̂` is validated finite with `|x̂| ≤ 1`; a violation ⇒ `curve.numerical_failure`. Normalization is **required from T7.1** and is overflow-aware (degenerate ranges, adjacent binary64 coordinates, extreme finite inputs, subnormal differences — see `T7-NUMERICAL-SPEC.md` §4). Normalization improves the practical spread of design columns but **does not bound conditioning**; no bounded-`κ` claim is made. A normalized representation is still preferred over expanded original-coordinate coefficients because the latter are catastrophically ill-conditioned for large offsets and narrow ranges.
- **Polynomial basis — finalized (D-1, F113):** **normalized monomial basis only**, `φⱼ(x̂) = x̂ʲ`. Chebyshev is **deferred as a future candidate and is not a published option** (no `CurveBasisKind` option is exposed — F116). Expanded original-coordinate monomial coefficients are never published. Coefficients are ill-conditioned for high `d`; conditioning is reported empirically, not asserted.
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
| In-range evaluation | The immutable model stores original `TrainingXMin`/`TrainingXMax` explicitly (F112). `x` within the **inclusive** `[TrainingXMin, TrainingXMax]` evaluates normally; a non-finite `x` fails `curve.invalid_coordinate` before the domain test. |
| Explicit extrapolation | `CurveEvaluationOptions { AllowExtrapolation = false }` (reject by default, D-9). The domain is the stored inclusive `[TrainingXMin, TrainingXMax]`, not a sample-index interval. Out-of-domain with `false` ⇒ `curve.extrapolation_not_allowed`; with `true` ⇒ counted as `ExtrapolatedCoordinateCount` and warned `curve.extrapolation_evaluated`. Caller-defined alternative domains are deferred (U-2). |
| First / second derivatives | `order ∈ {1, 2}`. Derivatives are expressed in **original coordinate units**: `f′(x) = f̂′(x̂)/s` and `f″(x) = f̂″(x̂)/s²`. **Overflow-aware product/quotient scaling is a mandatory T7.3 design obligation (F120):** `1/s` must not be precomputed and multiplied, because the inverse scale can be non-representable while the quotient is representable. An unrepresentable inverse scale therefore does **not** imply an unrepresentable derivative. Zero-derivative cases are handled explicitly (exact `0` for any finite `s`, including subnormal `s`). Higher orders are out of scope. |
| Overflow / underflow | Scaled compensated accumulation + finiteness guards (mirrors `ScaledCompensatedSum`); a non-representable result ⇒ `curve.numerical_failure`. Underflow of a nonzero to zero warns `curve.nonzero_underflow`. |
| Stable evaluation | Horner's rule on the normalized basis (Clamped/binary splitting for overflow safety is an open question Q-8). Trig reduction is **not** used (that is harmonic-specific). |
| Coordinate normalization / derivative scaling | Evaluation maps `x → x̂ = (x − x₀)/s`, evaluates in the normalized basis, and forms derivatives as **overflow-aware quotients** by `s` and `s²` (never by precomputed reciprocals, F120). |

**Fitting a mathematical curve does not establish predictive validity.** No automatic forecasting behavior is introduced; extrapolation is an explicit, opt-in, warned operation and the contract states that no predictive accuracy is implied (mirrors the accepted `model.extrapolation_evaluated` warning wording).

### 4.4 Diagnostics

Diagnostics reuse the accepted three-channel mechanism and the accepted metric owners; they add only a curve-fit carrier.

- **Sample count and parameter count:** `CurveFitDiagnostics.SampleCount`, `ParameterCount` (`p = d + 1`).
- **Numerical rank:** reuse `max(m,p)·ε·σ_max` tolerance, strict `>`.
- **Condition number and its precise interpretation:** `κ = σ_max/σ_min` of the **column-normalized, coordinate-normalized** design; the contract states `A = A_s·diag(sⱼ)` so `κ(A) ≠ κ(A_s)` in general (same trap as T2.6 row 11).
- **Singular-value retention:** `CurveSingularValueRetention { None, Extrema, FullArray }` mirroring `HarmonicSingularValueRetention`; carrier `CurveSolverDiagnostics` (T7.2). Values are of the normalized design, published unordered, never in a portable snapshot or serialization.
- **Fitted observations and residuals (F109/F117):** `CurveFitResult.FittedValues` and `ResidualValues`, aligned to the consumed `ObservationSet` coordinates in input order; residual definition `y[i] − ŷ[i] == r[i]` (bitwise), enabling the accepted consistency predicate. No uniform-axis `SampledSeries` carrier is produced. The result retains coordinates, units, **normalized coefficients**, the normalization record, training bounds and derived values **independently of source-object retention** (F117): `Source` is a nullable reference populated only when `RetainSource == true`, and the coordinate array is shared by reference (immutable), so a disabled `RetainSource` retains no `ObservationSet` object at all.
- **Residual statistics (F118, T7.1):** the single published residual statistic in T7.1 is `ResidualRootMeanSquare`, computed by a **coordinate-independent** path — `FixedBinary64Math.TryAddSquare` accumulating over `ResidualValues`, then `TryRoundSquareRootRatioToDouble(SSE, N)`. No `SampledSeries` wrapper, **no synthetic `TimeAxis`** and **no `HarmonicFitResult`** is constructed. `FitQualityAnalyzer.Analyze` is **not** reused (it is hard-wired to `HarmonicFitResult` and `FitQualityResult` carries `HarmonicFitDiagnostics`, a harmonic-specific carrier); harmonic models are never adapted to feed these APIs.
- **Extended goodness-of-fit and source verification (F118, T7.4):** SST (`C = N·Q − S²` via the accepted `FixedBinary64Math` central moment), R² (`TrendR2Calculator.TryEvaluate` exact rational) and the `SourceVerificationMode`/`Verdict` tiers with the bitwise predicate are **T7.4** obligations, reached only with explicit coordinate, unit, ordering and identity semantics. They are not published in T7.1 and no harmonic-specific carrier is reused.
- **Unavailable vs undefined vs failed:** `AnalysisMetricState { NotRequested, Available, MathematicallyUndefined }` + reason codes for per-metric state; `NumericResult.Failure` with `curve.*` codes for operation failure. `ConditionNumberAvailable` distinguishes unavailable diagnostics from numerical failure (mirrors `HarmonicFitFailureDiagnostics`).

T7 does **not** change accepted T2.6 contracts and does **not** duplicate existing authoritative metric implementations.

### 4.5 Execution and resource contracts

Follow established TensorSpace conventions exactly:

- **Argument validation:** eager exceptions (`ArgumentNullException.ThrowIfNull`, `ArgumentOutOfRangeException`, `ArgumentException`, `Enum.IsDefined` via the accepted `ValidateEnum` guard) for contract/option construction; `NumericResult.Failure` with `curve.*` codes for computational/domain failures.
- **Cancellation and deadlines:** `CheckExecution(context, stopwatch, phase)` at every phase boundary and inside per-sample/per-parameter loops; `_elapsedTimeProvider` hook for deterministic deadline tests.
- **Checked resource estimation:** versioned work/memory estimates (new `CurveResourceEstimator`), preflight before any data scan (mirrors `TrendResourceEstimator` and `HarmonicRegressor.EstimateWork`). The reconciled per-phase inventory (design construction, column-norm accumulation and column scaling each charged separately) is in `T7-IMPLEMENTATION-PLAN.md` §4; the earlier single term standing for two phases is withdrawn (F122).
- **Work and memory preflight:** compare estimates to `context.Budget.MaxIterations` and `MaxMemoryMegabytes · 1 048 576` before work.
- **Execution checkpoints:** per-phase checkpoints plus a **final publication checkpoint** after the complete immutable `NumericResult<T>` wrapper (including warning storage) is constructed; an interrupted publication returns only the execution-control failure (mirrors F84/F61).
- **Atomic result publication:** the complete carrier is built before the final checkpoint; no half-populated publication.
- **Thread safety and immutable results:** all result/model types `sealed` with get-only properties and `ImmutableArray` storage; no shared mutable state; no process-global backend mutation.
- **Backend operations where interruption cannot be guaranteed:** the Math.NET thin-QR and SVD calls are synchronous library calls with **no cancellation hook**; cancellation latency is bounded only by the whole factorization. This limitation is stated, not obscured (mirrors `ADR-T6-001`).
- **Resource-estimation assumptions and retained-memory obligations:** estimates are operation-owned engineering estimates, not peak-live memory or cumulative-allocation ceilings; retained source references (if a verification tier retains the consumed arrays) are accounted separately from additional allocation.

---

## 5. Proposed milestone sequencing (design only; authorization is separate)

- **T7.1 — Linear regression.** The approved **degree-1-only** foundation (F123): `ObservationSet` and its origin-zero `FromSampledSeries` adapter, the degree-1 design builder, coordinate normalization (D-15), the shared QR+SVD-of-`R` kernel, the immutable `CurveModelSnapshot`/descriptor/provenance family with the complete `ToModelSnapshot` bridge, in-domain scalar/batch evaluation, the coordinate-independent `ResidualRootMeanSquare` (D-17), essential in-domain diagnostics (rank, rank tolerance, condition, solver identity), and `CurveFitAttempt` with failure stages. Options published: `{ Degree == 1, IllConditioningPolicy, RetainSource }`. No derivatives, no extrapolation option, no singular-value-retention option.
- **T7.2 — Polynomial regression.** Extend the foundation to degree 0 and degree `d ≥ 2`, the polynomial design builder, rank/conditioning policies and `SingularValueRetention` with the T7-derived retention estimates (F122), `CurveSolverDiagnostics`, and versioned resource estimates for the polynomial design.
- **T7.3 — Model evaluation and derivatives.** Complete the evaluation surface: first and second derivatives in original units, the explicit extrapolation policy over the observed x-range, stable evaluation, and overflow/underflow handling.
- **T7.4 — Scientific validation and closure.** Cross-platform validation, independent numerical-reference comparisons, resource characterization, scientific-consumer integration, isolated NuGet package-consumer validation, and closure documentation.

The exact boundaries are finalized during T7.0 (this document) without beginning implementation.

## 6. Explicit exclusions (not part of T7)

Multivariate regression; weighted and robust regression; nonlinear optimization; splines and LOESS; automatic polynomial-degree selection; automatic forecasting; machine learning; financial analysis and trading logic; new serialization schemas; new production dependencies or packages without approval. These are recorded as **future candidates, not implementation commitments**.

## 7. Decision register (finalized at T7.0-R3)

The **authoritative** decision register is `T7.0-R3-REVIEW-REFINEMENT.md` §2 (D-1…D-24), which supersedes `T7.0-R2-REVIEW-REFINEMENT.md` §3 (D-1…D-19) and `T7.0-REVIEW-REFINEMENT.md` §4 (D-1…D-14). This document defers to it; the earlier Q-1…Q-12 open questions are resolved as follows:

| Was | Finalized |
|---|---|
| Q-1 basis | **D-1** normalized monomial only; Chebyshev deferred, not published |
| Q-2 solver | **D-2** thin QR + SVD-of-`R`; normal equations rejected; full SVD deferred |
| Q-3 degree zero | **D-3** begins in T7.2; T7.1 is degree **1 only** (F123) |
| Q-4 normalization | **D-15** sign-aware midpoint, `s = max` distance to either endpoint, validated center/scale/coordinates (F119; supersedes the D-5 midpoint + half-range form) |
| Q-5 rank-deficient | **D-6** always fails |
| Q-6 extrapolation domain | **D-9** stored inclusive `[TrainingXMin, TrainingXMax]`; alternative domain deferred (U-2) |
| Q-7 derivative orders | **D-10** restricted to {1, 2}, original units, **overflow-aware quotient** scaling and explicit zero-derivative handling (F120) |
| Q-8 stable evaluation | **Horner** on the normalized monomial basis (representability-checked); Clamped not published |
| Q-9 error namespace | **`curve.*`** new; `model.*`/`harmonic.*` not shared |
| Q-10 source verification | reuse generic `SourceVerificationMode`/`Verdict` tiers; fingerprint deferred; integration is a **T7.4** obligation (F118) |
| Q-11 degenerate range | **resolved in R2 (D-15):** identical coordinates at degree ≥ 1 fail `curve.rank_deficient`; the degree-0 convention `x₀ = xmin, s = 1` applies from T7.2 |
| Q-12 ObservationSet location | **D-13** `TensorSpace.SignalProcessing.CurveFitting` |

| (R2) result ownership | **D-16** independent retention, nullable `Source` (F117) |
| (R2) residual statistics | **D-17** coordinate-independent primitive path in T7.1 (F118) |
| (R2) stage options | **D-18** T7.1 publishes exactly `{ Degree (== 1), IllConditioningPolicy, RetainSource }` (F123) |
| (R2) failure precedence | **D-19** non-finite σ → rank → condition (F119) |
| (R3) resource contract | **D-20** `W_fit = 107·N + 254`, `M_fit = 48·N + 1 760` (T7.1 v1); R2 substitution corrected to `95·N + 44 + c₀` (F124) |
| (R3) adapter boundary | **D-21** `series.Axis.TryGetUniformSampleInterval`, actual .NET exception types (F126) |
| (R3) failure stages | **D-22** curve-specific 17-ordinal enum, diagnostics from `SingularValueValidation` (F126) |
| (R3) scaling helper | **D-23** curve-local `TryRescaleProductQuotient`; harmonic private helper not called (F126) |
| (R3) degree guard code | **D-24** `curve.invalid_degree` (U-5 resolved, F126) |

Genuinely unresolved (require further review): **U-2** (caller-defined alternative evaluation domain — deferred, not published in T7.1–T7.3), **U-3** (polynomial-design checkpoint granularity and per-phase constants for `d ≥ 2` — finalized at the T7.2 design gate; the T7.1 constants in D-20 are complete and contain no unspecified terms), **U-4** (T7.4 bridge to the `SampledSeries`-bound metric owners without a synthetic axis — deferred to T7.4 design). U-1 is resolved by D-15 and U-5 is resolved by D-24.
