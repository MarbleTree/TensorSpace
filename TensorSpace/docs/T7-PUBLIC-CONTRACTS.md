# T7 Public Contracts (T7.0 design — not implemented)

**Status:** T7.0 design proposal, **refined by T7.0-R1, T7.0-R2 and T7.0-R3** (see `T7.0-REVIEW-REFINEMENT.md`, `T7.0-R2-REVIEW-REFINEMENT.md` and `T7.0-R3-REVIEW-REFINEMENT.md`). No production API, no test, no package, no dependency and no schema change is claimed or implemented by this document. Nothing here authorizes T7.1. Every signature below is a **proposal pending independent review**.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`.

## 1. What is already public and must not be duplicated

The following are accepted and authoritative; T7 consumes them and never re-publishes them as new fields:

- `ResidualDescriber.Energy` (exact SSE) via its **`SampledSeries` overload**, `DescriptiveStatisticsResult` (mean, variance, std-dev, RMSE, `MeanAbsoluteValue`), `TrendR2Calculator.TryEvaluate` (shared exact R² rational), `FixedBinary64Math`/`ExactBinary64Accumulator` (exact central moment `C = N·Q − S²` for SST).
- **Not directly consumable by a curve fit (F110):** `FitQualityAnalyzer.Analyze` is hard-wired to `HarmonicFitResult` (it reads `fit.ResidualSeries`, `fit.ReconstructedSeries`, `fit.Diagnostics`) and `FitQualityResult` carries `HarmonicFitDiagnostics FitDiagnostics` — a harmonic-specific carrier. The curve diagnostic surface reuses the **exact primitives** above, not the harmonic-bound analyzer, and harmonic models are never adapted to feed these APIs.
- `AnalysisMetric` three-state mechanism, `AnalysisMetricReasonCodes`, `AnalysisErrorCodes`.
- `SampledSeries`, `TimeAxis`, `NumericResult<T>`, `NumericWarning`, `NumericContext`, `NumericBudget`, `AlgorithmDescriptor`, `AlgorithmCapability`.
- The harmonic contracts (`HarmonicFitResult`, `HarmonicModelSnapshot`, `HarmonicModelEvaluator`, `model.*` codes) — a separate accepted capability, not widened or shared.

## 2. Naming and namespace policy

- New sibling namespace: `TensorSpace.SignalProcessing.CurveFitting`.
- New error-code classes: `CurveFitErrorCodes` (`curve.*`) and `CurveModelErrorCodes` (`curve.*`). The `model.*` and `harmonic.*` namespaces are **not** reused.
- Algorithm descriptor id proposal: `tensorspace.signal-processing.curve-fitting`, `AlgorithmCapability.Fit`; evaluation descriptor ids reuse the accepted `evaluate.scalar`/`evaluate.batch` capability-id strings (they are capability ids, not model-type ids).
- Model type id proposal: `tensorspace.curve-fitting.polynomial`; coordinate system id proposal: `tensorspace.curve-fitting.normalized-abscissa.v1`; coefficient convention id proposal: `tensorspace.curve-fitting.normalized-basis.v1`.

## 3. Input contract (T7.1)

```
TensorSpace.SignalProcessing.CurveFitting.ObservationSet
	public sealed class
		ObservationSet(IReadOnlyList<double> independent,
					   ReadOnlyList<double> dependent,
					   string independentUnit,
					   string dependentUnit)
		IndependentUnit : string        // trimmed, non-blank
		DependentUnit   : string        // trimmed, non-blank
		Count : int
		IndependentValues, DependentValues : IReadOnlyList<double>  // ImmutableArray-backed
		this[int] -> dependent
		TryGetIndependentAt(int index, out double x) -> bool
			static ObservationSet FromSampledSeries(SampledSeries series)   // uniform-axis adapter (T7.1, F123)
	```

	Invariants (eager exceptions at construction): equal non-empty lengths; units non-blank; enums validated; `FromSampledSeries` requires `TryGetUniformSampleInterval` (else throws — the caller maps to `curve.invalid_axis_kind` at the fit boundary). Values may be non-finite at construction; non-finite screening is a fit-time failure, not a construction throw (mirrors `SampledSeries` policies).

	**`FromSampledSeries` adapter contract (F123 — a uniform-axis conversion, not a reinterpretation; F126 — actual .NET exception types):**

	* Axis requirement: `series.Axis.TryGetUniformSampleInterval(out interval, out axisUnit)` must return `true` (`Axis` is the accepted `SampledSeries.Axis : TimeAxis` property and `TryGetUniformSampleInterval` is a `TimeAxis` member, not a `SampledSeries` member). A `Timestamped` axis throws `ArgumentOutOfRangeException(nameof(series.Axis), series.Axis.Kind, "…")`, mirroring the accepted `ValidateEnum` guard; the caller maps it to `curve.invalid_axis_kind` at the fit boundary. No calendar or timestamp semantics are introduced.
	* Coordinates: **origin zero** is explicit — `x[i] = i · interval` for `i ∈ [0, N)`; the adapter never infers an origin from the series.
	* Units: `IndependentUnit = axisUnit`, `DependentUnit = series.ValueUnit`, each trimmed and non-blank or the adapter throws `ArgumentException` (mirrors the accepted `SampledSeries` `valueUnit` and `TimeAxis` `sampleIntervalUnit` validation).
	* Representability: every product `i · interval` must be finite in binary64. A non-finite product throws `ArithmeticException` (mirrors the accepted `WindowFunction` non-finite-coefficient throw); the caller maps it to `curve.non_finite_input`. The adapter never publishes a partially representable coordinate array.
	* Null argument: `ArgumentNullException` (`ArgumentNullException.ThrowIfNull(series)`).
	* Allocation/exception behavior: the adapter is a conversion, not a `NumericResult` operation, so it signals with the eager exceptions above rather than an error code. It allocates exactly one `ImmutableArray<double>` of length `N` for the coordinates (`8·N` payload + `32` header) and shares the series' value `ImmutableArray` by reference for the dependent values (never copied).

## 4. Fit options and result (T7.1 / T7.2)

```
CurveFitOptions (sealed record)
	int    Degree                              // T7.1: == 1 ONLY (F123); degree 0 and degree >= 2 begin in T7.2 (D-3),
	                                         //   any other value fails curve.invalid_degree
	// No CurveBasisKind option is published: the basis is normalized monomial only (D-1/F113).
	IllConditioningPolicy IllConditioningPolicy = Reject   // { Reject, AllowWithWarning } (D-7)
	// CurveSingularValueRetention is NOT published in T7.1: it is introduced in T7.2 with the T7-derived
	//   retention estimates (D-11/F122). The record shown below is the final T7.2/T7.3 shape.
	// RetainSource is published from T7.1 (opt-in, default false, D-12/F117).
	// The T7.1 option record is exactly { Degree, IllConditioningPolicy, RetainSource } (F123).
	bool   RetainSource = false                // opt-in, default false (D-12)
	// No option is published for behavior not yet implemented in the current stage (F116).

CurveFitResult (sealed class)                // coordinate-aware representation (F109/F117)
	CurveFitOptions Options
	ImmutableArray<double> IndependentValues   // training coordinates, input order; shares the ObservationSet's
	                                         //   ImmutableArray by reference (immutable, never copied)
	string IndependentUnit, string DependentUnit   // retained independently of Source (F117)
	ImmutableArray<double> NormalizedCoefficients  // AUTHORITATIVE: length p, ascending powers of x̂ (D-1/F113/F117)
	double CenterX, double ScaleX              // normalization record (x0, s); with the coefficients above this is
	                                         //   the complete normalized monomial basis (F113/F117)
	double TrainingXMin, double TrainingXMax   // original training coordinate bounds (F112), inclusive domain
	ImmutableArray<double> FittedValues        // ŷ[i], aligned to IndependentValues[i], input order
	ImmutableArray<double> ResidualValues      // r[i] = y[i] − ŷ[i], same order as input (no sorting)
	double ResidualRootMeanSquare              // single RMS authority (no second RMS field)
	int    ResidualDegreesOfFreedom             // N − p
	CurveFitDiagnostics Diagnostics
	CurveSolverDiagnostics? SolverDiagnostics   // opt-in retention (T7.2)
	ObservationSet? Source                     // non-null ONLY when Options.RetainSource; else null (F117)
```

No uniform-axis `SampledSeries FittedSeries`/`ResidualSeries` carrier is produced: it cannot preserve arbitrary input coordinates, order or units (F109). Every element the result needs to stand alone — coordinates, units, coefficients, normalization record, training bounds, fitted and residual values — is retained **independently of the optional source object** (F117). `IndependentValues` is the `ObservationSet`'s own `ImmutableArray<double>`, which is immutable, so sharing it never retains the `ObservationSet` object; units, coefficients and the derived arrays belong to the result. `Source` is a **nullable reference** populated only when `RetainSource == true` (D-12); when it is `false` the result holds no reference to the `ObservationSet` object at all, so the object graph reachable from a successful result is bounded by the arrays above.

Retained-memory obligation of a successful result (bytes, excluding the shared coordinate array already owned by the caller): `8·N` `FittedValues` + `8·N` `ResidualValues` + `8·p` `NormalizedCoefficients` + fixed scalar/diagnostic overhead. When `RetainSource == true` the additional charge is the reference only — the `ObservationSet` object and its arrays are the caller's, never copied — mirroring the accepted `RetainSourceSeries` accounting.

**Authoritative coefficient representation (F117):** `NormalizedCoefficients` together with `CenterX`/`ScaleX` (basis kind is fixed monomial, D-1/F113). `FittedValues` and `ResidualValues` are derived from that representation at fit time and are never re-derived by a consumer. `ToModelSnapshot()` is a **complete bridge**: it copies the units, coefficients, normalization record and training bounds into `CurveModelParameters`, so a snapshot is self-contained and never requires the `ObservationSet`.

`CurveFitDiagnostics` (sealed class): `AlgorithmDescriptor`, `SampleCount`, `ParameterCount`, `NumericalRank`, `RankTolerance`, `ConditionNumber`, `bool ConditionNumberAvailable`, `IllConditioningPolicy`, `SolverName`, `SolverVersion`, `ImmutableArray<NumericWarning> Warnings`.

`CurveFitErrorCodes` (proposal): `curve.invalid_axis_kind`, `curve.missing_observation`, `curve.non_finite_input`, `curve.insufficient_samples`, `curve.invalid_degree` (T7.1 stage guard), `curve.rank_deficient`, `curve.ill_conditioned`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.resource_budget_exceeded`, `curve.time_budget_exceeded`, `curve.nonzero_underflow` (warning), `curve.ill_conditioned` (warning when `AllowWithWarning`). Identical coordinates with degree ≥ 1 fail `curve.rank_deficient` (F119), not `curve.insufficient_samples` — the sample count is admissible, the design is rank deficient.

## 5. Model snapshot, descriptor, provenance, bridge (T7.1)

```
CurveModelSnapshot (sealed class)
	CurveModelDescriptor Descriptor
	CurveModelParameters Parameters
	CurveFitProvenance? FitProvenance
	// constructor validates cross-object consistency (counts, units, rank == p)

CurveModelParameters (sealed class)
	int TrainingSampleCount
	double CenterX, double ScaleX, string IndependentUnit
	string DependentUnit
	double TrainingXMin, double TrainingXMax   // original training coordinate bounds (F112), inclusive domain
	ImmutableArray<double> Coefficients        // normalized monomial basis (D-1; no Basis field — monomial only)
	// complete bridge (F117): units + coefficients + normalization record + training bounds are all
	// carried here, so a snapshot never requires the ObservationSet to be re-evaluated

CurveModelDescriptor (sealed class)   // mirrors HarmonicModelDescriptor
	FamilyId, ModelTypeId, SchemaVersion, CapabilityIds (evaluate.scalar/evaluate.batch),
	CoordinateSystemId, CoefficientConventionId, RequiredFeatures, Current constant

CurveFitProvenance (sealed class)     // mirrors HarmonicFitProvenance
	AlgorithmDescriptor, SampleCount, ParameterCount, NumericalRank, RankTolerance,
	ConditionNumber, IllConditioningPolicy, SolverName, SolverVersion, Warnings

CurveFitResult.ToModelSnapshot() -> CurveModelSnapshot   // bridge
```

## 6. Evaluation surface (T7.1 scalar/batch; T7.3 derivatives + extrapolation)

```
CurveModelEvaluator (sealed class)
	NumericResult<double> Evaluate(CurveModelSnapshot model, double x,
								   NumericContext context, CurveEvaluationOptions? options = null)
	NumericResult<CurveEvaluationResult> EvaluateMany(CurveModelSnapshot model,
								   ReadOnlyList<double> xs, NumericContext context,
								   CurveEvaluationOptions? options = null)
	NumericResult<double> EvaluateDerivative(CurveModelSnapshot model, double x,
								   int order, NumericContext context,          // order in {1,2}
								   CurveEvaluationOptions? options = null)     // T7.3

CurveEvaluationOptions (sealed record)
	bool AllowExtrapolation = false            // default reject (D-9)
	// Caller-defined alternative evaluation domains are DEFERRED (U-2); the domain is the
	// stored inclusive [TrainingXMin, TrainingXMax] of the model.

CurveEvaluationResult (sealed class)
	ImmutableArray<double> Coordinates, ImmutableArray<double> Values,
	string DependentUnit, string ModelTypeId, Version ModelSchemaVersion,
	int ExtrapolatedCoordinateCount
```

**Evaluation domain (F112):** a coordinate `x` is in-domain when `TrainingXMin ≤ x ≤ TrainingXMax` (inclusive). A non-finite `x` fails `curve.invalid_coordinate` before any domain test. Out-of-domain with `AllowExtrapolation = false` fails `curve.extrapolation_not_allowed`; with `true` it is counted in `ExtrapolatedCoordinateCount` and warned `curve.extrapolation_evaluated` (no predictive accuracy implied).

**Derivative scaling (F113/F120/D-10):** derivatives are reported in **original coordinate units**. From the normalized monomial basis, `d/dx f = f̂′(x̂)/s` and `d²/dx² f = f̂″(x̂)/s²`, where `f̂′`/`f̂″` are the normalized-Bessel evaluations. The scaling is an **overflow-aware product/quotient obligation** (mandatory T7.3 design item, F120): the implementation must not precompute `1/s` and multiply, because `1/s` can be non-representable while the quotient itself is representable. **An unrepresentable inverse scale therefore does not imply an unrepresentable derivative.** Zero-derivative cases are handled explicitly: when the derivative polynomial evaluates to exactly zero (a constant model, or `f̂′(x̂) == 0` at a stationary point), the result is exactly `0` regardless of `s` and no scaling is attempted. A non-zero derivative that is not representable in binary64 fails `curve.numerical_failure`; the fit itself is unaffected. `s²` is likewise formed overflow-aware, as `(f̂″/s)/s` rather than `f̂″/(s·s)`.

`CurveModelErrorCodes` (proposal): `curve.invalid_snapshot`, `curve.unsupported_model_type`, `curve.unsupported_schema_version`, `curve.unsupported_feature`, `curve.invalid_coordinate`, `curve.extrapolation_not_allowed`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.resource_budget_exceeded`, `curve.time_budget_exceeded`, `curve.extrapolation_evaluated` (warning), `curve.nonzero_underflow` (warning).

## 7. Invariants (all additive; existing contracts unchanged)

1. A successful `CurveFitResult` has `NumericalRank == ParameterCount`; a rank-deficient fit is a failure and never manufactures a successful result.
2. `ConditionNumberAvailable == false` never coexists with a published finite `ConditionNumber`; `+Infinity` is never published as an ordinary available metric (rank deficiency is decided before the condition division).
3. `ResidualRootMeanSquare` has a single authority; no second RMS field is added.
4. SSE, MAE, SST and R² are not fields on `CurveFitResult`. In T7.1 the only residual statistic published is `ResidualRootMeanSquare`, computed by the authoritative **coordinate-independent** path in `T7-NUMERICAL-SPEC.md` §8 — exact primitives applied directly to `ResidualValues`, with no `SampledSeries` wrapper, no synthetic `TimeAxis` and no `HarmonicFitResult` (F118). Extended goodness-of-fit (SST, R²) and source-verification integration are **T7.4** obligations with explicit coordinate, unit, ordering and identity semantics; they are not published in T7.1, and no harmonic-specific carrier (`FitQualityResult`, `HarmonicFitDiagnostics`) is reused.
5. `ExtrapolatedCoordinateCount ∈ [0, count]`; extrapolation success always carries the `curve.extrapolation_evaluated` warning and implies no predictive accuracy.
6. Derivative order is validated `∈ {1,2}`; any other order is an eager `ArgumentOutOfRange` at the call site.
7. All result/model types are `sealed`, get-only, `ImmutableArray`-backed; retained source is a reference only, never copied, never serialized.

## 8. Fit entry points and diagnostics on rejected fits (F116)

```
CurveRegressor (sealed class)
    NumericResult<CurveFitResult> Fit(ObservationSet observations,
                                      CurveFitOptions options, NumericContext context)
    CurveFitAttempt Attempt(ObservationSet observations,
                            CurveFitOptions options, NumericContext context)

CurveFitAttempt (sealed record)          // NOT a CurveFitResult
    bool Success
    CurveFitResult? Result               // populated only when Success
    CurveFitFailureStage Stage           // stage-specific API surface (F116)
    string? FailureCode                  // curve.* code when rejected
    string? FailureMessage
    ImmutableArray<NumericWarning> Warnings
    CurveFitFailureDiagnostics? FailureDiagnostics   // null for execution-control failures
```

- **Successful attempt:** `Success == true`, `Result` populated, `FailureCode == null`, `FailureMessage == null`, `FailureDiagnostics == null`; `Stage` records the last stage reached (`ResultPublication`).
- **Rejected fit with diagnostics:** `Success == false`, `FailureCode` a `curve.*` code, `FailureDiagnostics` populated exactly for the stages listed below.
- **Execution-control failures** (`curve.cancellation_requested`, `curve.time_budget_exceeded`, `curve.resource_budget_exceeded`) never carry a `FailureDiagnostics` payload (mirrors accepted `HarmonicFitAttempt`); their `Stage` is `Cancellation`, `TimeBudget` or `ResourceBudget` respectively, and that stage is required to match the code.
- One shared internal fitting implementation serves both `Fit` and `Attempt` (no second fit, no second factorization).

**T7.1 failure-stage enumeration (finalized, F126)** — `CurveFitFailureStage`, curve-specific and ordinal-stable, containing only stages that exist in T7.1:

| Ordinal | Stage | `FailureDiagnostics` published |
|---|---|---|
| 0 | `InputValidation` | no |
| 1 | `DegreeRejection` | no |
| 2 | `InsufficientSamples` | no |
| 3 | `ResourceBudget` | no (execution-control) |
| 4 | `CoordinateNormalization` | no |
| 5 | `Factorization` | no |
| 6 | `SingularValueValidation` | yes |
| 7 | `RankRejection` | yes |
| 8 | `ConditionRejection` | yes |
| 9 | `LeastSquaresSolve` | yes |
| 10 | `CoefficientRecovery` | yes |
| 11 | `FittedEvaluation` | yes |
| 12 | `ResidualAssembly` | yes |
| 13 | `DiagnosticsPublication` | yes |
| 14 | `ResultPublication` | yes |
| 15 | `Cancellation` | no (execution-control) |
| 16 | `TimeBudget` | no (execution-control) |

Harmonic-only stages (`ObservationScaling`, `PivotValidation`, `ComponentPublication`) are **not** in the T7.1 enumeration; polynomial stages are added in T7.2 and derivative/extrapolation stages in T7.3, each at its own design gate.

**Diagnostic availability (F126):** `CurveFitFailureDiagnostics` carries `NumericalRank`, `RankTolerance`, `ConditionNumber` and `ConditionNumberAvailable` only from `SingularValueValidation` onward, because those values exist only after the factorization. Before it, the diagnostics carrier is `null` — an unavailable diagnostic is never represented by a sentinel.

**Validation precedence (finalized, F126):** argument/enum validation (`ArgumentNullException`, `ArgumentOutOfRangeException`) → degree stage guard `curve.invalid_degree` (stage `DegreeRejection`) → sample-count guard `curve.insufficient_samples` (stage `InsufficientSamples`) → resource preflight `curve.resource_budget_exceeded` (stage `ResourceBudget`) → finite-input validation (`curve.missing_observation` for `NaN`, `curve.non_finite_input` for `±Infinity`) → normalization `curve.numerical_failure` (stage `CoordinateNormalization`) → factorization → non-finite singular value `curve.numerical_failure` (stage `SingularValueValidation`) → rank deficiency `curve.rank_deficient` (stage `RankRejection`) → condition number `curve.ill_conditioned` (stage `ConditionRejection`) → publication. **U-5 is resolved: the degree stage guard publishes the error code `curve.invalid_degree`, not an eager `ArgumentOutOfRange`.**

**Initial execution checkpoint (F126):** `CheckExecution(context, stopwatch, "preflight")` runs before any allocation and before the finite-input scan, so a pre-cancelled context performs no allocation and no scan.

**Stage reconciliation (F123):** T7.1 publishes degree **1 only**. `Degree` is validated `== 1` in T7.1; any other degree is rejected with the proposed code `curve.invalid_degree` (the behavior is not implemented in this stage, so it is not admitted). Degree 0 and degree ≥ 2 begin in T7.2. T7.1 does **not** publish `SingularValueRetention` (extrema/full-array retention is a T7.2 obligation), `AllowExtrapolation` (T7.3), or a `Basis` selector (never published, D-1/F113). The T7.1 option record is therefore exactly `{ Degree, IllConditioningPolicy, RetainSource }`; the fuller record in §4 above is the **final T7.2/T7.3 shape**, shown for reference and reached incrementally — each stage adds only the options whose behavior it implements.

`NumericResult<T>` carries no diagnostics payload, so a dedicated `CurveFitAttempt` entry point (proposed, T7.1) returns a `CurveFitAttempt` record that is **not** a `CurveFitResult`, with `CurveFitFailureStage`, `FailureCode`, `FailureMessage`, `Warnings`, and `CurveFitFailureDiagnostics?`. Execution-control failures (`cancellation_requested`, `time_budget_exceeded`, `resource_budget_exceeded`) never carry a diagnostics payload. One shared internal fitting implementation serves both `Fit` and `Attempt` (no second fit, no second factorization).
