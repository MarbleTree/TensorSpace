# T2 Harmonic Fitting — Architecture

**Status:** T2.0 design approved; T2.1–T2.5 are implemented and the cross-platform release gate passed. No T2 implementation remains; T3.0 is a separate proposal.

## Goals and boundary

T2 adds deterministic fixed-frequency harmonic regression and in-sample reconstruction to `TensorSpace.SignalProcessing`. It remains a general-purpose numerical library targeting .NET 10. It has no Aetherion, finance, persistence, network, UI, or database dependency. No new project/assembly is proposed; place the API in `TensorSpace.SignalProcessing.Harmonic`.

The first implementation accepts caller-specified frequencies and solves only the linear coefficients. T2 covers fixed-frequency fitting; bounded frequency refinement is deferred to a separately approved milestone. It does not search for frequencies, select model order, forecast, or fit finance-specific models. The caller owns candidate selection and fit configuration.

## Data flow and T1 integration

1. A caller may use the T1 spectral estimator and peak detector to discover candidate bins.
2. The caller copies each candidate's `FrequencyCyclesPerSample` into `HarmonicFitOptions.FrequenciesCyclesPerSample`.
3. The caller copies only `SpectralPeak.FrequencyCyclesPerSample` values into `HarmonicFitOptions`; endpoint candidates outside the fitter's open frequency interval are rejected by options validation.
4. `HarmonicRegressor.Fit` builds its own harmonic design matrix and fits the **original, unwindowed `SampledSeries` observations**.
5. The immutable result contains fitted components, the fitted in-sample reconstruction, residuals, and diagnostics.

The fitter accepts only Core data, options, and `NumericContext`; it does not accept or reference `SpectrumResult`, `SpectrumBin`, `SpectralPeak`, an FFT interface, or window coefficients. This keeps the numerical solver independent of FFT implementation details. T1 windows are for candidate discovery; they are not applied to regression observations. The API cannot determine whether a caller has mislabeled an already-windowed series as original data, so this is a documented caller responsibility.

## Proposed public contracts

The contracts below were approved in T2.0; T2.1–T2.5 implement their stated stages.

| Contract | Responsibility |
|---|---|
| `HarmonicFitOptions` | Copies the ordered frequency list into `ImmutableArray<double>` and selects optional linear trend and the T2.2 ill-conditioning policy. Validates finite frequencies, the open interval `(0, 0.5)` cycles/sample, exact duplicates, and policy enum values. An empty frequency list is valid and means intercept-only or intercept-plus-trend fitting. |
| `HarmonicRegressor.Fit(SampledSeries, HarmonicFitOptions, NumericContext)` | Performs validation, resource preflight, design construction, rank/conditioning analysis, QR least squares, reconstruction, and residual evaluation. Returns `NumericResult<HarmonicFitResult>`. |
| `FittedHarmonicComponent` | Immutable frequency in cycles/sample, cosine and sine coefficients, amplitude, and nullable phase. Phase is unavailable when amplitude is within the declared numerical phase threshold. |
| `HarmonicFitResult` | Immutable options snapshot, centered intercept, optional slope per sample, component list in caller frequency order, immutable reconstruction/residual series on the original axis, residual RMS, residual degrees of freedom, and diagnostics. |
| `HarmonicFitDiagnostics` | Immutable `AlgorithmDescriptor`, dimensions, center coordinate, numerical rank, rank threshold, normalized-design condition number, policy, solver identity/version, and warnings. Reconstructed/residual series, RMS, and degrees of freedom are reported as measured result fields rather than diagnostic placeholders. |
| `IllConditioningPolicy` | `Reject` (default) or `AllowWithWarning`; rank deficiency is always a failure. |

Use the existing Core `NumericResult<T>`, `NumericContext`, `NumericBudget`, `NumericWarning`, `SampledSeries`, `TimeAxis`, and `AlgorithmDescriptor`. Results, option snapshots, and component collections are immutable. Invalid option values follow established constructor validation patterns; invalid input data and numerical failures are returned as explicit `NumericResult` failures.

T2.1 was intentionally incremental: its diagnostics reported only measured metadata and fitted values. T2.2 added tolerance-based SVD rank and condition analysis; T2.3 adds in-sample reconstruction and residual metrics. Rank classification is specific to the documented tolerance and normalized design, not an absolute mathematical-rank claim.

T2.2 uses stable scaled Euclidean design-column norms and maximum-magnitude response scaling before QR, then exponent-scaled product/quotient arithmetic to recover coefficients. The final T2.5 implementation applies thin QR first and computes Math.NET `Svd(computeVectors: false)` on the square triangular factor `R`, not the original tall normalized design. For `A_s = Q R` with orthonormal columns in `Q`, `A_s` and `R` have the same singular values, so the documented rank and condition policies are unchanged. This avoids provider implementations materializing an `N x N` left-singular-vector workspace when only singular values are needed. Singular-value extrema are found by scanning all returned values rather than relying on ordering.

### Input validation and error contract

- Require a uniform axis with a finite positive interval and explicit unit. Timestamped axes fail; no resampling or implicit interval inference occurs.
- Reject NaN as missing data and reject either infinity for fitting, irrespective of container allowance. Do not impute or drop observations.
- Require `N >= p`, where `p = 1 + (includeTrend ? 1 : 0) + 2*K`. Return `harmonic.insufficient_samples` otherwise.
- Reject exact duplicate frequencies, DC (`0`), and Nyquist (`0.5`) in options. DC is represented by the intercept; a full sine/cosine pair at Nyquist is not independently identifiable. Near-duplicates remain valid options but are subject to rank and conditioning policy.
- Suggested runtime failure codes: `harmonic.invalid_axis_kind`, `harmonic.missing_observation`, `harmonic.non_finite_input`, `harmonic.insufficient_samples`, `harmonic.rank_deficient`, `harmonic.ill_conditioned`, `harmonic.numerical_failure`, `harmonic.cancellation_requested`, `harmonic.resource_budget_exceeded`, and `harmonic.time_budget_exceeded`.
- Failures must name the invalid condition and include useful dimensions/rank/condition data in the message or warnings. Do not expose vendor exception text as the public diagnostic, substitute a fit, or publish partial coefficients as success. Catch only documented numerical-library exceptions at the adapter boundary and map them to the stable harmonic error codes; do not use a broad catch.

## Solver and assembly placement

Reuse the existing `MathNet.Numerics` 5.0.0 dependency in `TensorSpace.SignalProcessing`. Construct a library `DenseMatrix`; use thin Householder QR for both the least-squares solve and the equivalent singular-value analysis of its square `R` factor. `A_s` and `R` share singular values because the thin `Q` has orthonormal columns. This keeps SVD workspace dependent on parameter count rather than record length. Do not form `A^T A`, invert normal equations, or introduce a homegrown production QR/SVD solver. The implemented API calls are covered by known-answer, rank, condition-policy, and large-record memory-boundary tests.

Column normalization is internal numerical conditioning, not statistical weighting: divide each nonzero design column by its stable Euclidean norm before factorization, then unscale the solved coefficients. An exactly zero design column is rank deficient. No regularization, pseudoinverse, or silent column removal is part of T2.

## Diagnostics and result meaning

`AlgorithmDescriptor` identifies the operation as `tensorspace.signal-processing.fixed-frequency-harmonic-fit`, version `1.0.0`, capability `Fit`, with options/output schema versions `1`. Diagnostics record the Math.NET version and QR/SVD strategy. Determinism is promised for identical inputs/options and the same TensorSpace, .NET, Math.NET, and numerical-provider versions; cross-platform bitwise identity is not promised. CI runs tests independently on each platform; it does not assert cross-platform bitwise equality.

A successful result always represents a full-rank solve. `AllowWithWarning` only permits a full-rank matrix whose condition estimate exceeds the default threshold; it never allows a rank-deficient fit. The result reports the condition estimate and warning. If a component's fitted amplitude is below its phase-identifiability threshold, keep the amplitude and coefficients but return `PhaseRadians = null` and a `harmonic.phase_undefined` warning.

## Resource and cancellation contract

Preflight dense dimensions and checked work/memory estimates before allocating matrices. Reject a design whose dimensions or estimates exceed `NumericBudget`; overflow in an estimate is treated as an exceeded budget. Estimate version 2 covers scaled reconstruction/intercept accumulation and output-copy storage; exact formulas are pinned in `T2-NUMERICAL-SPEC.md` and acceptance/rejection boundaries are tested. The memory estimate includes design/scaled/thin-QR workspace, square-`R` SVD workspace, term scratch, reconstruction/residual arrays and immutable output copies, but excludes the caller-owned input, process/runtime overhead, and unrepresented numerical-provider allocations.

Check cancellation and elapsed time during input validation, design construction, reconstruction, residual passes, and result construction, and immediately before/after QR and SVD calls. Math.NET factorizations are synchronous and cannot be interrupted mid-call. Propagate `NumericContext` tolerances and token; no random procedure is planned, so the seed is recorded only as part of the execution context and does not change results. The only elapsed-time injection seam is internal to the test assembly; public execution always uses `Stopwatch`.

## T1 technical debt carried forward

| Item | Status/handling in T2 |
|---|---|
| T1.1 unconditional `Math.Clamp` in scaled preprocessing calculations | Still open from the T1.2 follow-up. Review whether it masks significant out-of-range values; do not silently change T1 behavior as part of the solver. |
| T1.3 synchronous Math.NET FFT cannot be interrupted mid-transform | Remains an explicit limitation. T2 applies the same before/after boundary checks to synchronous QR/SVD calls. |
| T1.4 synchronous sort and estimated work/memory budgets | Checks bracket sorting; budget estimates are not measured operation counts or process-wide caps. T2 documents its own versioned preflight estimate. |
| T1.5 aggregate budget estimates | Existing T1 estimates remain conservative and operation-owned, not hard process-wide memory limits. T2 must not claim stronger guarantees. |
| T0.1 missing-value representation and infinity policy | Open architectural questions remain: whether to replace NaN-as-missing with an explicit mask and whether `AllowInfinity` should remain public. T2 rejects both categories. |
| Windows/Linux Actions for the T2.5 release | GitHub Actions run [45228092470](https://github.com/MarbleTree/TensorSpace/actions/runs/45228092470) passed build and tests on `ubuntu-latest` and `windows-latest` for implementation commit `e1cda07e0eb54ad797b072e1567d3cf3ad12015b`; run [45228635883](https://github.com/MarbleTree/TensorSpace/actions/runs/45228635883) also passed after the documentation-only release-gate commit. |

The T1.4 plateau-representative filtering behavior, frequency-resolution metadata check, and exact physical-frequency separation boundary were addressed in T1.5 and are not open items.

## Approved design decisions

1. Cycles/sample is the sole fit-option frequency unit; phase uses the centered-sample origin.
2. Rank deficiency always fails; condition numbers above `1/sqrt(machine epsilon)` fail by default and may be explicitly allowed with a warning.
3. Dense Math.NET thin Householder QR solves the least-squares system; singular-value-only SVD supplies rank/condition diagnostics.
4. The API remains in the existing SignalProcessing assembly and fits caller-provided original, unwindowed observations.
5. Reconstruction evaluates the centered coefficient model at each original sample, accumulates scaled terms with compensation, and reports a failure if reconstructed/residual/RMS values are not finite. The intercept-only mean uses compensated accumulation of the scaled observations to avoid avoidable extreme-scale residual overflow.
