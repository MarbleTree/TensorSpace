# T2 Harmonic Fitting — Implementation Plan

**Status:** T2.0 approved; T2.1–T2.5 and the Windows/Linux release gate are complete. No T2 work remains. T3.0 is design-only and does not authorize T3.1 implementation.

T2 remains in the existing `TensorSpace.SignalProcessing` project and adds no project assembly or package by default. Reuse Math.NET Numerics 5.0.0 already present. T2 covers fixed-frequency harmonic fitting only; bounded frequency refinement requires a separately approved milestone. The implementation follows `T2-ARCHITECTURE.md` and `T2-NUMERICAL-SPEC.md`; the T2.5 SVD-of-`R` implementation is singular-value equivalent to the approved normalized-design SVD and does not change public or mathematical contracts.

## T2.1 — Contracts, validation, and fixed-frequency QR solve

**Work:** Add immutable `HarmonicFitOptions`, `FittedHarmonicComponent`, result/diagnostic contracts, stable error codes, and `HarmonicRegressor.Fit`. Implement centered design columns and a Math.NET thin QR solve. Validate original input axes/finiteness and fixed-frequency option rules. T2.1 options do not expose an inactive ill-conditioning policy; diagnostics contain only measured values; do not populate not-yet-computed SVD rank/condition or T2.3 reconstruction/residual fields with placeholders. No nonlinear search or T1 FFT dependency.

**Independent acceptance:** Single phased cosine with independently known coefficients; intercept-only and trend-only cases; caller-frequency ordering; odd/even lengths; non-unit intervals; near-DC/near-Nyquist frequencies; long-record phase at large indices; invalid options; `N<p`; timestamped axis; missing and infinite input; input/options immutability. Confirm Math.NET factorization mode and verify the solver does not form normal equations. The separate well-conditioned/full-rank ill-conditioned/rank-deficient classification tests belong to T2.2 and are not claimed as T2.1 coverage.

**Gate:** Contracts and single-component QR answer match reference before adding multi-component diagnostics.

## T2.2 — Scaling, rank, conditioning, and stable errors

**Work:** Add stable column norms/scaling, SVD rank and normalized condition diagnostics, strict rank-deficiency failure, the documented ill-conditioning threshold/policy, nonfinite guards, and stable phase/amplitude extraction.

**Independent acceptance:** Dependent design rank failure; near-collinear distinct frequencies fail by default and succeed only with explicit warning policy; well-conditioned control; zero-amplitude nullable phase; large/small finite scale regressions; no successful NaN/infinity. No pseudoinverse/regularization fallback.

**Gate:** Exact singular/ill-conditioning policy verified before reconstruction is exposed as complete output.

## T2.3 — Reconstruction, residuals, and units

**Work:** Compute in-sample reconstruction on the original axis, residual series, scaled residual RMS, centered intercept/trend, component amplitudes and center-referenced phases, residual degrees of freedom, and immutable diagnostics/descriptor. Use scaled compensated summation for model contributions and a compensated scaled mean for the intercept-only edge case. Return stable numerical failures for unrepresentable outputs.

**Independent acceptance:** Two-tone plus trend fixture with independently specified phases/amplitudes; odd/even phase-origin fixtures; non-unit sample interval/unit; reconstruction and residual checks; extreme residual RMS; zero degrees-of-freedom warning; phase-first-sample conversion reference.

**Gate:** Fit result is internally consistent and all returned arrays preserve axis/unit and immutability. T2.3 passes its focused and complete-solution tests before the independent review gate.

## T2.4 — T1 candidate handoff and execution limits

**Work:** Document and test candidate handoff by copying cycles/sample values from T1 peaks into options. Fit the original unwindowed observations, not the T1 windowed spectrum or windowed series. Reassess/version work and memory preflights after reconstruction, scaled-term scratch, and output-copy changes. Complete cancellation checks, remaining-time boundaries, and stage-specific error messages/warnings. Document the T2.3 intercept-only compensated-mean refinement.

**Independent acceptance:** T1 candidates map to expected known components; original-vs-windowed fixture exposes the distinction; exact work/memory budget boundaries; pre-cancellation, loop cancellation, elapsed-time checks; numerical-library factorization boundaries; stable errors for invalid data and exceeded budgets.

**Gate:** No FFT package/type is referenced by the fitter contract and no matrix allocation occurs before budget checks. T2.4 passes focused and full-solution verification before independent review.

## T2.5 — Hardening and final T2 review package

**Work:** Run all harmonic and existing tests; verify deterministic repeated fits and input immutability; review tolerance/rank thresholds, error/warning contracts, architecture boundaries, dependency graph, and all carried T1 debt. Update the main numerical/test docs, roadmap, and migration log with actual results and limitations. Run full Release build/tests and Windows/Linux CI.

**Independent acceptance:** All focused T2 tests and complete solution tests pass; build succeeds with warnings as errors; configured Windows/Linux CI is operational and current-commit platform results are reported accurately; no finance-specific dependency or T2.6/T3 scope is introduced. Record exact counts, Math.NET/runtime versions, known limitations, and commit SHA.

**Gate:** Stop for independent T2 architectural review. Do not start T3 or add frequency refinement/forecasting under this milestone.

## Cross-milestone rules

- Keep each milestone limited to its listed scope; do not begin the next while a correctness defect remains.
- Add independent fixtures before or alongside implementation, and preserve the original analytic expected values.
- Treat API or mathematical convention changes as design-review items; document compatibility effects rather than silently changing T1 APIs.
- Carry the unresolved debt list in `T2-ARCHITECTURE.md`; record whether each item was resolved, deferred, or remains open in the T2.5 migration entry.
- T2.0 itself adds documents only. No regression tests/build are required for these documentation-only changes; they are required for every implementation milestone.
