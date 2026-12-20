# T7 Public Contracts (T7.0 design — not implemented)

**Status:** T7.0 design proposal, **refined by T7.0-R1** (see `T7.0-REVIEW-REFINEMENT.md` §1/§4). No production API, no test, no package, no dependency and no schema change is claimed or implemented by this document. Nothing here authorizes T7.1. Every signature below is a **proposal pending independent review**.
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
	static ObservationSet FromSampledSeries(SampledSeries series)   // uniform axis only
```

Invariants (eager exceptions at construction): equal non-empty lengths; units non-blank; enums validated; `FromSampledSeries` requires `TryGetUniformSampleInterval` (else throws — the caller maps to `curve.invalid_axis_kind` at the fit boundary). Values may be non-finite at construction; non-finite screening is a fit-time failure, not a construction throw (mirrors `SampledSeries` policies).

## 4. Fit options and result (T7.1 / T7.2)

```
CurveFitOptions (sealed record)
	int    Degree                              // T7.1: >= 1; degree 0 admitted in T7.2 (D-3)
	// No CurveBasisKind option is published: the basis is normalized monomial only (D-1/F113).
	IllConditioningPolicy IllConditioningPolicy = Reject   // { Reject, AllowWithWarning } (D-7)
	CurveSingularValueRetention SingularValueRetention = None   // { None, Extrema, FullArray } (D-11)
	bool   RetainSource = false                // opt-in, default false (D-12)
	// No option is published for behavior not yet implemented in the current stage (F116).

CurveFitResult (sealed class)                // coordinate-aware representation (F109)
	CurveFitOptions Options
	ObservationSet Source                       // the consumed observations, retained BY REFERENCE (never copied)
	ImmutableArray<double> FittedValues         // ŷ[i], aligned to Source.IndependentValues[i], input order
	ImmutableArray<double> ResidualValues       // r[i] = y[i] − ŷ[i], same order as input (no sorting)
	double CenterX, double ScaleX               // normalization record (x0, s) (D-5)
	double TrainingXMin, double TrainingXMax    // original training coordinate bounds (F112), inclusive domain
	double ResidualRootMeanSquare               // single RMS authority (no second RMS field)
	int    ResidualDegreesOfFreedom             // N − p
	CurveFitDiagnostics Diagnostics
	CurveSolverDiagnostics? SolverDiagnostics   // opt-in retention (T7.2)
```

No uniform-axis `SampledSeries FittedSeries`/`ResidualSeries` carrier is produced: it cannot preserve arbitrary input coordinates, order or units (F109). `FittedValues`/`ResidualValues` are freshly allocated `ImmutableArray<double>` owned by the result (`2·8·N` bytes retained); `Source` is retained by reference and charged separately (mirrors the accepted `RetainSourceSeries` accounting). The residual-consistency predicate `DoubleToInt64Bits(y[i] − ŷ[i]) == DoubleToInt64Bits(r[i])` is preserved over the aligned arrays.

`CurveFitDiagnostics` (sealed class): `AlgorithmDescriptor`, `SampleCount`, `ParameterCount`, `NumericalRank`, `RankTolerance`, `ConditionNumber`, `bool ConditionNumberAvailable`, `IllConditioningPolicy`, `SolverName`, `SolverVersion`, `ImmutableArray<NumericWarning> Warnings`.

`CurveFitErrorCodes` (proposal): `curve.invalid_axis_kind`, `curve.missing_observation`, `curve.non_finite_input`, `curve.insufficient_samples`, `curve.rank_deficient`, `curve.ill_conditioned`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.resource_budget_exceeded`, `curve.time_budget_exceeded`, `curve.nonzero_underflow` (warning), `curve.ill_conditioned` (warning when `AllowWithWarning`).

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

**Derivative scaling (F113/D-10):** first derivative scales by `1/s`, second by `1/s²` from the normalized monomial basis to original coordinate units; when `1/s` or `1/s²` is not representable (tiny/subnormal `s` from adjacent or subnormal-spaced coordinates) the derivative fails `curve.numerical_failure` — the fit itself is unaffected.

`CurveModelErrorCodes` (proposal): `curve.invalid_snapshot`, `curve.unsupported_model_type`, `curve.unsupported_schema_version`, `curve.unsupported_feature`, `curve.invalid_coordinate`, `curve.extrapolation_not_allowed`, `curve.numerical_failure`, `curve.cancellation_requested`, `curve.resource_budget_exceeded`, `curve.time_budget_exceeded`, `curve.extrapolation_evaluated` (warning), `curve.nonzero_underflow` (warning).

## 7. Invariants (all additive; existing contracts unchanged)

1. A successful `CurveFitResult` has `NumericalRank == ParameterCount`; a rank-deficient fit is a failure and never manufactures a successful result.
2. `ConditionNumberAvailable == false` never coexists with a published finite `ConditionNumber`; `+Infinity` is never published as an ordinary available metric (rank deficiency is decided before the condition division).
3. `ResidualRootMeanSquare` has a single authority; no second RMS field is added.
4. SSE, MAE, SST, R² are not fields on `CurveFitResult`; they are obtained by calling the accepted exact owners over `ResidualValues`/`Source` (F110: via `ResidualDescriber`'s `SampledSeries` overload, `DescriptiveStatisticsAnalyzer`, `TrendR2Calculator`, `FixedBinary64Math` — not `FitQualityAnalyzer`).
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

- **Successful attempt:** `Success == true`, `Result` populated, `FailureCode == null`, `FailureDiagnostics == null`.
- **Rejected fit with diagnostics:** `Success == false`, `FailureCode` a `curve.*` code, `FailureDiagnostics` populated when the stage reached the factorization (rank/condition available).
- **Execution-control failures** (`curve.cancellation_requested`, `curve.time_budget_exceeded`, `curve.resource_budget_exceeded`) never carry a `FailureDiagnostics` payload (mirrors accepted `HarmonicFitAttempt`).
- One shared internal fitting implementation serves both `Fit` and `Attempt` (no second fit, no second factorization).

`NumericResult<T>` carries no diagnostics payload, so a dedicated `CurveFitAttempt` entry point (proposed, T7.1) returns a `CurveFitAttempt` record that is **not** a `CurveFitResult`, with `CurveFitFailureStage`, `FailureCode`, `FailureMessage`, `Warnings`, and `CurveFitFailureDiagnostics?`. Execution-control failures (`cancellation_requested`, `time_budget_exceeded`, `resource_budget_exceeded`) never carry a diagnostics payload. One shared internal fitting implementation serves both `Fit` and `Attempt` (no second fit, no second factorization).
