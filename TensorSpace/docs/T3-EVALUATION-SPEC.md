# T3 Model Evaluation — Numerical Specification

**Status:** T3.2 implementation. `HarmonicModelEvaluator`, immutable options/results, and scalar/batch evaluation are implemented in `TensorSpace.SignalProcessing.Harmonic`. This specification preserves T2's fixed-frequency equation and defines only explicit in-sample/out-of-sample mathematical evaluation.

## 1. Inputs and coordinate meaning

The evaluator consumes an immutable `HarmonicModelSnapshot` and caller-supplied zero-based sample-index coordinate(s) `x`, measured in **samples from the first training observation**. Coordinates are `double`, finite, and may be fractional. They are not timestamps or physical-time values.

The stored training sample count `N` fixes the center:

`centerSampleIndex = (N-1)/2`

`u = x - centerSampleIndex`.

For each stored fixed component `(f_j,a_j,b_j)`, evaluate exactly the T2 model:

`y(x) = c + beta*u + Σ(a_j*cos(2*pi*f_j*u) + b_j*sin(2*pi*f_j*u))`,

where `beta=0` when no trend is stored, `f_j` is cycles/sample, `c` is the fitted value at the centered origin, and coefficients are the T2 cosine/sine convention. The result value is in the snapshot's `ValueUnit`.

No absolute time origin is present for a uniform T2 axis. A caller needing physical timestamps must supply an explicit mapping to sample indices using its own origin and the stored interval/unit. TensorSpace must not infer timezone, calendar, trading-session, or other application semantics.

## 2. Training range and extrapolation

The training sample-index interval is closed: `[0, N-1]`. Fractional coordinates inside this interval are accepted. By default, any coordinate outside it fails with `model.extrapolation_not_allowed`.

Out-of-range coordinates are accepted only when the caller explicitly requests `AllowExtrapolation` in immutable evaluation options. This means only “evaluate the same mathematical function at this coordinate.” It is not a validated forecast, prediction, confidence interval, or claim of accuracy. There is no automatic coordinate generation.

A batch is all-or-nothing: if any coordinate is invalid, out of range without opt-in, cancelled, over budget, or numerically unrepresentable, return a failure and publish no partial values. Empty batches succeed with immutable empty coordinate/value arrays. Order and duplicate coordinates are preserved exactly.

## 3. Proposed API shape

The production API is:

```csharp
NumericResult<double> Evaluate(
	HarmonicModelSnapshot model,
	double sampleIndex,
	NumericContext context,
	HarmonicEvaluationOptions? options = null);

NumericResult<HarmonicEvaluationResult> EvaluateMany(
	HarmonicModelSnapshot model,
	IReadOnlyList<double> sampleIndices,
	NumericContext context,
	HarmonicEvaluationOptions? options = null);
```

`HarmonicEvaluationResult` should immutably expose the copied sample-index coordinates, output values, value unit, and model type/schema identity. The scalar path should share the batch numerical kernel for `M=1` so policies and formulas do not diverge. Do not expose mutable arrays or return vendor numerical-library objects.

## 4. Numerical safety

Validate all model values and coordinates as finite before computing output. For each coordinate, check subtraction from center, trend contribution, cycle/phase computation, trigonometric values, each coefficient contribution, accumulated value, and final value. Any nonfinite intermediate required by the implementation or nonfinite final value returns `model.numerical_failure`; never return success containing NaN/Infinity.

Use a streaming scaled, compensated sum for intercept, trend, and harmonic contributions consistent with the T2 reconstruction strategy. The accumulator scales each product by binary exponent and applies Neumaier compensation to normalized terms; it uses constant scratch space. A nonzero accumulated result that cannot be represented as a nonzero finite `double` is rejected; exact cancellation returns zero. Do not clamp large terms, alter coefficients, renormalize frequencies, invoke the fitter, regularize, or refine frequencies. Cancellation and elapsed-time checks cover coordinate validation, basis evaluation, accumulation, and result construction, with checks around result construction. A `Math.SinCos` call is synchronous and cannot be interrupted.

For phase evaluation, first compute a finite cycle value `q = f_j*u`. If `abs(q) >= 2^52`, fail with `model.numerical_failure`: binary64 spacing is at least one whole cycle there, so fractional-cycle phase cannot be represented reliably. Otherwise reduce the fractional cycle modulo one before multiplying by `2*pi`; do not pass an unnecessarily large unreduced angle to the trig implementation. T3.2 must test the threshold and its adjacent representable values. Exact large-index modular arithmetic is not promised.

The following limitations are explicit:

- Fractional coordinates interpolate the mathematical harmonic function, not measured observations between samples.
- At large `|x|`, floating-point subtraction/multiplication and phase reduction lose fractional-cycle precision. Finite output alone is not evidence of phase accuracy.
- A trend can grow without bound outside training coordinates, and the evaluated function can overflow even with finite parameters.
- Close/near-DC/near-Nyquist components retain their original T2 conditioning and identifiability limitations. Snapshot creation does not improve them.
- Mathematical extrapolation is not forecast validation.

## 5. Failure and warning contract

Use `NumericResult<double>` for scalar output and `NumericResult<HarmonicEvaluationResult>` for batch output. Failures use stable `model.*` codes from `T3-MODEL-CONTRACTS.md`; messages name the coordinate/index and stage without exposing raw exceptions. Invalid construction-time options follow Core argument-validation conventions. A nonzero `ExtrapolatedCoordinateCount` in the immutable batch result is accompanied by the `model.extrapolation_evaluated` success warning. Do not copy fit warnings into every evaluation result; they remain available through snapshot provenance. A warning may not turn a numerical failure into success or hide uncertainty.

## 6. Cancellation and budgets

Use the supplied `NumericContext`; do not create an implicit default context inside the evaluator. Honor cancellation before preflight/allocation, during input validation, at least once per coordinate and per component for nontrivial loops, and before returning. Check elapsed time during loops and immediately before/after output construction. A `Math.SinCos` call is not independently interruptible.

Evaluation work-estimate version 1, for `M` requested coordinates and `K` stored harmonics, is:

`work_v1 = M * (2 + 8*K + (hasTrend ? 1 : 0))` estimated scalar-work units.

The factor `2` budgets coordinate checking/base accumulation, `8` conservatively budgets each harmonic angle/trig/coefficient/accumulation, and the trend term budgets the additional product/accumulation. It is an operation estimate, not an instruction count. Use checked/saturating 64-bit arithmetic; overflow exceeds any valid `MaxIterations`; equality to `NumericBudget.MaxIterations` is accepted. T3.2 must pin exact implementation and boundary tests before API release.

Additional-memory estimate version 1 is:

`memory_v1 = (2*M + 64) * sizeof(double)` bytes.

The `2*M` accounts for copied immutable coordinates and output values; fixed scratch/object overhead is conservatively budgeted by 64 doubles. Caller-owned input coordinates and the already-owned model snapshot are excluded. This is not a process-wide cap and excludes runtime/provider overhead. Preflight occurs before output-array allocation; any estimate overflow fails as `model.resource_budget_exceeded`. Equality to the memory budget is accepted. These v1 formulas are now pinned by exact-boundary tests and must be versioned if changed.

## 7. Determinism

For the same snapshot, coordinate sequence, options, NumericContext limits, TensorSpace/.NET versions, and platform math implementation, evaluation is deterministic and uses no randomness. Repeated same-process evaluations are tested for exact equality; do not promise bitwise identical `Sin`/`Cos` outputs across runtime/platform implementations. Scalar and batch paths share the same kernel and are tested for exact equality on the same runtime. Exact coordinate ordering is preserved.
