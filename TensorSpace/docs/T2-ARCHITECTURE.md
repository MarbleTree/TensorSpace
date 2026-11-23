# T2 Harmonic Fitting — Architecture Proposal

**Status:** T2.0 design proposal; implementation is blocked pending independent architectural review. No T2 code is introduced by this document.

## Goals and boundary

T2 adds deterministic fixed-frequency harmonic regression and in-sample reconstruction to `TensorSpace.SignalProcessing`. It remains a general-purpose numerical library targeting .NET 10. It has no Aetherion, finance, persistence, network, UI, or database dependency. No new project/assembly is proposed; place the API in `TensorSpace.SignalProcessing.Harmonic`.

The first implementation accepts caller-specified frequencies and solves only the linear coefficients. T2 covers fixed-frequency fitting; bounded frequency refinement is deferred to a separately approved milestone. It does not search for frequencies, select model order, forecast, or fit finance-specific models. The caller owns candidate selection and fit configuration.

## Data flow and T1 integration

1. A caller may use the T1 spectral estimator and peak detector to discover candidate bins.
2. The caller copies each candidate's `FrequencyCyclesPerSample` into `HarmonicFitOptions.FrequenciesCyclesPerSample`.
3. `HarmonicRegressor.Fit` builds its own harmonic design matrix and fits the **original, unwindowed `SampledSeries` observations**.
4. The immutable result contains fitted components, the fitted in-sample reconstruction, residuals, and diagnostics.

The fitter accepts only Core data, options, and `NumericContext`; it does not accept or reference `SpectrumResult`, `SpectrumBin`, `SpectralPeak`, an FFT interface, or window coefficients. This keeps the numerical solver independent of FFT implementation details. T1 windows are for candidate discovery; they are not applied to regression observations. The API cannot determine whether a caller has mislabeled an already-windowed series as original data, so this is a documented caller responsibility.

## Proposed public contracts

All types below are proposals, not implemented APIs.

| Contract | Responsibility |
|---|---|
| `HarmonicFitOptions` | Copies the ordered frequency list into `ImmutableArray<double>` and selects optional linear trend. Validates finite frequencies, the open interval `(0, 0.5)` cycles/sample, and exact duplicates. An empty frequency list is valid and means intercept-only or intercept-plus-trend fitting. The ill-conditioning policy option is added in T2.2, when it has operational meaning. |
| `HarmonicRegressor.Fit(SampledSeries, HarmonicFitOptions, NumericContext)` | Performs validation, resource preflight, design construction, rank/conditioning analysis, QR least squares, and reconstruction. Returns `NumericResult<HarmonicFitResult>`. |
| `FittedHarmonicComponent` | Immutable frequency in cycles/sample, cosine and sine coefficients, amplitude, and nullable phase. Phase is unavailable when amplitude is within the declared numerical phase threshold. |
| `HarmonicFitResult` | Immutable options snapshot, centered intercept, optional slope per sample, component list in caller frequency order, input-axis metadata, and diagnostics. Reconstruction/residual series are added in T2.3 when those values are computed and validated. |
| `HarmonicFitDiagnostics` | Immutable `AlgorithmDescriptor`, dimensions, center coordinate, solver identity/version, and warnings. Numerical rank/condition fields are added in T2.2 when they are computed; T2.1 must not use placeholder rank, condition, residual, or degrees-of-freedom values. |
| `IllConditioningPolicy` (T2.2) | `Reject` (default) or `AllowWithWarning`; rank deficiency is always a failure. |

Use the existing Core `NumericResult<T>`, `NumericContext`, `NumericBudget`, `NumericWarning`, `SampledSeries`, `TimeAxis`, and `AlgorithmDescriptor`. Results, option snapshots, and component collections are immutable. Invalid option values follow established constructor validation patterns; invalid input data and numerical failures are returned as explicit `NumericResult` failures.

T2.1 is intentionally incremental: its diagnostics report only measured metadata and fitted values. It does not report rank/condition analysis or reconstruction/residual metrics until the corresponding T2.2/T2.3 calculations exist. For a QR factorization that exposes an exactly zero diagonal pivot, T2.1 may reject that solve as rank deficient; this exact-zero guard is not a substitute for the SVD tolerance-based rank policy in T2.2. Near-rank-deficient systems remain a documented T2.1 limitation and must not be described as fully diagnosed.

T2.1 uses Math.NET thin QR on the centered design matrix and original observation vector without column or response scaling. This is the staged implementation boundary; scaling is reserved for T2.2. Consequently, extreme coefficient/observation scales and poorly scaled columns remain limitations in T2.1 and are not claimed to be numerically hardened.

### Input validation and error contract

- Require a uniform axis with a finite positive interval and explicit unit. Timestamped axes fail; no resampling or implicit interval inference occurs.
- Reject NaN as missing data and reject either infinity for fitting, irrespective of container allowance. Do not impute or drop observations.
- Require `N >= p`, where `p = 1 + (includeTrend ? 1 : 0) + 2*K`. Return `harmonic.insufficient_samples` otherwise.
- Reject exact duplicate frequencies, DC (`0`), and Nyquist (`0.5`) in options. DC is represented by the intercept; a full sine/cosine pair at Nyquist is not independently identifiable. Near-duplicates remain valid options but are subject to rank and conditioning policy.
- Suggested runtime failure codes: `harmonic.invalid_axis_kind`, `harmonic.missing_observation`, `harmonic.non_finite_input`, `harmonic.insufficient_samples`, `harmonic.rank_deficient`, `harmonic.ill_conditioned`, `harmonic.numerical_failure`, `harmonic.cancellation_requested`, `harmonic.resource_budget_exceeded`, and `harmonic.time_budget_exceeded`.
- Failures must name the invalid condition and include useful dimensions/rank/condition data in the message or warnings. Do not expose vendor exception text as the public diagnostic, substitute a fit, or publish partial coefficients as success. Catch only documented numerical-library exceptions at the adapter boundary and map them to the stable harmonic error codes; do not use a broad catch.

## Solver and assembly placement

Reuse the existing `MathNet.Numerics` 5.0.0 dependency in `TensorSpace.SignalProcessing`. Construct a library `DenseMatrix` through a small internal adapter; use the library's thin Householder QR factorization for the least-squares solve. Use a singular-value-only SVD of the column-normalized design matrix for numerical-rank and 2-norm condition diagnostics. Do not form `A^T A`, invert normal equations, or introduce a homegrown production QR/SVD solver. Confirm the selected Math.NET factorization modes and exception behavior in T2.1 tests before freezing the implementation.

Column normalization is internal numerical conditioning, not statistical weighting: divide each nonzero design column by its stable Euclidean norm before factorization, then unscale the solved coefficients. An exactly zero design column is rank deficient. No regularization, pseudoinverse, or silent column removal is part of T2.

## Diagnostics and result meaning

`AlgorithmDescriptor` should identify the operation as `tensorspace.signal-processing.fixed-frequency-harmonic-fit`, version `1.0.0`, capability `Fit`, with options/output schema versions `1`. Diagnostics record the Math.NET version and QR/SVD strategy. Determinism is promised for identical inputs/options and the same TensorSpace, .NET, Math.NET, and numerical-provider versions; cross-platform bitwise identity is not promised until CI fixtures establish it.

A successful result always represents a full-rank solve. `AllowWithWarning` only permits a full-rank matrix whose condition estimate exceeds the default threshold; it never allows a rank-deficient fit. The result reports the condition estimate and warning. If a component's fitted amplitude is below its phase-identifiability threshold, keep the amplitude and coefficients but return `PhaseRadians = null` and a `harmonic.phase_undefined` warning.

## Resource and cancellation contract

Preflight dense dimensions and checked work/memory estimates before allocating matrices. Reject a design whose dimensions or estimates exceed `NumericBudget`; overflow in an estimate is treated as an exceeded budget. The work estimate covers matrix construction, QR, SVD rank/condition diagnostics, reconstruction, and residual evaluation. The memory estimate includes design/scaled/factorization workspace, SVD values, and immutable output copies, but excludes the caller-owned input and process/runtime overhead.

Check cancellation and elapsed time during input validation, design construction, reconstruction, and residual passes, and before/after QR and SVD calls. Math.NET factorizations are synchronous and cannot be interrupted mid-call. Propagate `NumericContext` tolerances and token; no random procedure is planned, so the seed is recorded only as part of the execution context and does not change results.

## T1 technical debt carried forward

| Item | Status/handling in T2 |
|---|---|
| T1.1 unconditional `Math.Clamp` in scaled preprocessing calculations | Still open from the T1.2 follow-up. Review whether it masks significant out-of-range values; do not silently change T1 behavior as part of the solver. |
| T1.3 synchronous Math.NET FFT cannot be interrupted mid-transform | Remains an explicit limitation. T2 applies the same before/after boundary checks to synchronous QR/SVD calls. |
| T1.4 synchronous sort and estimated work/memory budgets | Checks bracket sorting; budget estimates are not measured operation counts or process-wide caps. T2 documents its own versioned preflight estimate. |
| T1.5 aggregate budget estimates | Existing T1 estimates remain conservative and operation-owned, not hard process-wide memory limits. T2 must not claim stronger guarantees. |
| T0.1 missing-value representation and infinity policy | Open architectural questions remain: whether to replace NaN-as-missing with an explicit mask and whether `AllowInfinity` should remain public. T2 rejects both categories. |
| Windows/Linux Actions for the latest local T1.5 commit | The T1.5 completion report records local Windows build/tests but no remote Actions run for that commit. Verify Windows/Linux CI before release/merge; this planning commit does not claim CI success. |

The T1.4 plateau-representative filtering behavior, frequency-resolution metadata check, and exact physical-frequency separation boundary were addressed in T1.5 and are not open items.

## Review decisions requested

1. Approve cycles/sample as the sole fit-option frequency unit and the centered-sample phase origin.
2. Approve strict rank-deficiency failure and default rejection of condition numbers above `1/sqrt(machine epsilon)`, with explicit `AllowWithWarning` opt-in.
3. Approve dense Math.NET QR for solving and SVD only for rank/condition diagnostics, subject to T2.1 verification of the available factorization modes.
4. Approve keeping the API in the existing SignalProcessing assembly and requiring callers to provide original, unwindowed observations.
