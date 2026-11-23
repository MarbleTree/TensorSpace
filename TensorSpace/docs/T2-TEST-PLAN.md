# T2 Harmonic Fitting — Independent Test Plan

**Status:** T2.0 test design approved. T2.1–T2.5 test groups are implemented; see `migration-log.md` for executed results and platform coverage.

## Test principles

- Use direct analytic signal fixtures and independently specified expected parameters. Do not compute expected answers by calling the fitter, its matrix builder, its QR/SVD implementation, or the T1 FFT.
- Keep the production solver on Math.NET; tests may use closed-form expectations or fixed reference values only. Avoid copying the production design-matrix calculation to generate expected coefficients.
- State tolerance per fixture. Use a combination of absolute and relative tolerances appropriate to the signal scale; do not rely on one global epsilon. Test coefficient, amplitude, phase, reconstruction, and residual separately.
- Test deterministic repeatability with the same input/options/provider version and verify that the input and immutable results are not mutable through returned collections.
- Every failure test asserts `NumericResult.IsSuccess == false`, stable error code, and understandable message/warnings; never read `.Value` on failures.

## Independent known-answer fixtures

1. **Single phased tone, no trend:** e.g. `N=128`, `f=8/128`, `A=3`, `phiCenter=0.37`, `c=1.25`; synthesize samples directly as `c + A*cos(2*pi*f*u + phiCenter)`. Verify frequency, amplitude, phase, intercept, reconstructed values, residual RMS, and phase-origin convention.
2. **Two tones plus trend:** use nonoverlapping exact-bin frequencies and independently chosen amplitudes/phases, plus `c + beta*u`. Verify both components in caller order, fitted intercept and slope/sample, and residual RMS. Choose fixture frequencies/phases so model terms are identifiable; do not assume every cosine is orthogonal to a trend.
3. **Sampling interval and units:** repeat a tone with `DeltaT != 1` and a declared unit such as seconds. Verify fit input/output frequency remains cycles/sample and metadata carries the declared interval/unit; independently calculate physical cycles per declared unit as `f/DeltaT`.
4. **Odd/even lengths and centered origin:** use known formulas with odd and even `N`; verify `u_i`, first-sample vs center phase conversion, and preservation of the original axis.
5. **Intercept-only and trend-only:** empty frequency list fits a constant; optional trend recovers a known line. Test `N=1` intercept-only, and rank/insufficient behavior for a requested underdetermined trend.
6. **Zero-amplitude component:** include a requested component absent from the signal. Verify finite zero/near-zero amplitude, null phase at the specified tolerance threshold, and a phase-undefined warning.
7. **Noisy signal:** add deterministic, explicitly seeded/fixed noise to a known tone. Verify fit remains finite, the expected fixed frequency is used without refinement, and residual diagnostics match independent checks within declared bounds.
8. **T1 candidate integration:** construct a T1 spectral candidate list, copy only `FrequencyCyclesPerSample` values into options, and fit the original unwindowed observations. Verify no FFT result/window type is required by the fitter contract and that a deliberately windowed input is not the documented fit input.
9. **Off-bin candidate distinction:** synthesize a tone at a known fractional FFT-bin frequency. Verify T1 reports a bin frequency, handoff keeps that exact fixed frequency without refinement, and a separate fit using the independently known frequency recovers the analytic amplitude/phase more closely.
10. **Weak component and deterministic noise:** use orthogonal, unmodeled bin-centered noise terms with independently known RMS alongside a weak component and a much stronger tone. Verify both coefficients and the residual RMS without using the fitter to compute expected values.

## T2.3 reconstruction and residual tests

- Verify independently specified single- and two-tone signals (including an optional centered trend) at odd/even lengths, original-axis/unit preservation, and residual convention `original - reconstructed`.
- Verify residual RMS against a deterministic analytic noise fixture and a scaled-sum-of-squares edge case at the largest finite residual magnitude.
- Verify zero/constant signals, exactly determined `N=p` warning, finite output arrays, and explicit reconstruction/residual overflow and coefficient-underflow failures.
- Verify returned series are immutable and repeated fits return identical components, reconstruction, residual, and RMS.
- Verify reconstruction work remains inside existing cancellation/time checks and budget preflight estimate; Math.NET QR/SVD remain synchronous and are not interruptible mid-call.

## T2.4 T1 handoff and execution-hardening tests

- Discover single- and two-tone candidates with T1; copy only `FrequencyCyclesPerSample` into `HarmonicFitOptions`. Include a windowed discovery record but fit the original unwindowed series, and verify the windowed series would yield different fit amplitudes.
- Verify deterministic fitted components, reconstruction, and residuals after handoff. Reject discovered DC/Nyquist frequencies as fit candidates, and report `harmonic.insufficient_samples` when a caller transfers more candidates than a shorter fit record can support.
- Pin resource-estimate version 2 formulas and assert exact work boundary acceptance/one-unit rejection. Assert exact memory-MiB acceptance with a real large-record fit and one-MiB-below preflight rejection with `harmonic.resource_budget_exceeded`.
- Verify pre-cancellation and cancellation during sample processing, reconstruction, and result construction. Use a deterministic internal elapsed-time seam to exercise preflight, SVD/QR dispatch/completion, and final result time-budget checkpoints. Public fitting continues to use `Stopwatch`.
- Confirm the Harmonic namespace depends only on Core and Math.NET types; T1 discovery is test/caller-side and adds no finance, UI, database, network, or FFT dependency to the fitter.

## T2.2 rank and conditioning classification tests

Keep the three matrix classes separate and assert the SVD tolerance/condition values against the approved thresholds:

1. **Well-conditioned full rank:** independent centered design columns; SVD rank equals `p` and condition is below `1/sqrt(epsilon)`.
2. **Full-rank but ill-conditioned:** distinct near-colliding frequencies; SVD rank still equals `p`, condition exceeds `1/sqrt(epsilon)`, default policy rejects, explicit allow-with-warning returns only finite results.
3. **Rank deficient:** linearly dependent columns; at least one singular value is at/below `max(N,p)*epsilon*sigmaMax`, rank is less than `p`, and every policy fails with `harmonic.rank_deficient`.

## Rank, conditioning, invalid data, and edge tests

- Constructor validation: empty list accepted; NaN/infinite/negative/zero/Nyquist/>Nyquist frequencies rejected; exact duplicates rejected; caller list mutation after construction does not affect options; unknown enum rejected.
- Underdetermined `N<p` returns `harmonic.insufficient_samples` before matrix allocation.
- T2.1-focused endpoint cases use valid frequencies near (but not equal to) DC and Nyquist and verify finite known-answer coefficients without claiming a condition classification.
- A long-record fixed-frequency fixture verifies centered-coordinate phase at large sample indices without relying on FFT-bin discovery.
- Construct a small full-width design with dependent trend/harmonic columns to require `harmonic.rank_deficient`. Verify there is no dropped-column or pseudoinverse success.
- Use two distinct, extremely close frequencies to exceed the condition threshold while remaining numerically full rank. Default policy fails; explicit `AllowWithWarning` succeeds only if all outputs are finite and reports rank/condition/warning. Include a well-conditioned control.
- `NaN`, positive/negative infinity, timestamped axis, and malformed/nonuniform inputs fail explicitly and distinctly where the container permits construction.
- Test extreme finite signal magnitudes and coefficient/reconstruction/residual overflow; success may not contain NaN/infinity. Test residual RMS stability for large but representable residuals.
- Verify exact sample-axis, value-unit, and input immutability preservation; verify component frequency order follows options order.

## Budget, cancellation, and determinism

- Pin the estimator formulas in `T2-NUMERICAL-SPEC.md`; test the exact accepted `MaxIterations` boundary and one-unit-below rejection, including checked-estimate overflow.
- Test the minimum accepted integer MiB budget derived from the exact estimate and one MiB below rejection without allocating a matrix larger than the test needs; preflight must occur before large allocations.
- Pre-cancelled context fails before design allocation. Add cancellation triggered during matrix construction and after a synchronous factorization boundary using controlled test hooks only if needed; do not add production global hooks.
- Test time budget at preflight, matrix loops, and factorization boundary. Document that a library QR/SVD call cannot be preempted.
- Run identical fixed-input fits twice and compare every scalar, component, warning, reconstruction, and residual. No global/random seed use is permitted.

## T2.5 final hardening

- Verify that the normalized design's singular values and condition policy are preserved when SVD is evaluated on the thin-QR `R` factor; exercise well-conditioned, ill-conditioned, and rank-deficient controls.
- Exercise a large-record fit at the exact memory estimate and confirm it reaches a successful result without requiring an `N x N` SVD workspace.
- Independently verify off-bin candidate semantics, deterministic noisy residual RMS, weak-component recovery, centered phase, trend handling, all result warnings/errors, and repeated-fit identity.
- Run Release build/tests with warnings as errors; inspect the T1/T2 dependency boundary and configured Windows/Linux Actions results. Distinguish remote results for the latest committed SHA from earlier baseline runs.

## Exit criteria per implementation milestone

Each T2.1-T2.5 milestone in `T2-IMPLEMENTATION-PLAN.md` must pass its listed focused tests before proceeding. T2.5 additionally runs the entire solution, architecture-boundary tests, and configured Windows/Linux CI. No implementation milestone may silently loosen expected tolerances to hide a failure; specification errors must be corrected and reviewed first.
