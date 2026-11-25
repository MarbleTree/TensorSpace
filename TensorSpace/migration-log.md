# TensorSpace Migration / Development Log

## 2026-11-22 — Design baseline v0.1
- Architecture and research plan drafted; **no implementation claimed**.
- Next action: T0 foundation, tests, contracts and CI.

## 2026-11-23 — T0 foundation implementation
- Created `.NET 10` TensorSpace solution (`TensorSpace.slnx`) with `TensorSpace.Core` and `TensorSpace.Core.Tests`.
- Added shared build settings (`Directory.Build.props`), `.editorconfig`, and CI workflow for Windows/Linux restore/build/test.
- Implemented immutable core foundation types for T0: `TimeAxis`, `SampledSeries`, `NumericContext`, `NumericBudget`, `AlgorithmDescriptor`, `NumericResult<T>`, and warnings/policies/capabilities metadata.
- Added synthetic deterministic cosine fixture generator and known-answer tests.
- Added architecture boundary tests to ensure TensorSpace.Core remains independent from finance/infrastructure domains.
- Validation complete: `dotnet build TensorSpace.slnx` succeeded and `dotnet test TensorSpace.slnx -c Release` passed (23/23 tests).

## 2026-11-23 — T0.1 foundation hardening
- Clarified missing-data semantics in `SampledSeries` by separating `MissingValuePolicy` (NaN/missing observation handling) from new `InfiniteValuePolicy` (infinite numerical value handling).
- Strengthened `NumericResult<T>` access semantics: success/failure payloads are now guarded (`Value` only on success, `ErrorCode/ErrorMessage` only on failure) with `TryGetValue`/`TryGetError` helpers.
- Hardened `TimeAxis` accessors to prevent silent misuse: `SampleInterval`/`SampleIntervalUnit` now throw for timestamped axes; `TryGetUniformSampleInterval` added for explicit branching.
- Added explicit enum validation for all public enum inputs in `SampledSeries`, `NumericContext`, and `AlgorithmDescriptor`.
- Expanded deterministic synthetic fixture tests to cover frequency units, Nyquist boundary behavior, zero amplitude, and invalid parameter rejection.
- Updated numerical/test documentation with reproducibility, seed, and tolerance policies.

### T0.1 compatibility note (breaking behavior)
- `MissingValuePolicy` enum values changed from non-finite semantics to missing-observation semantics (`RejectMissing` / `AllowMissing`).
- Callers that previously used `AllowNonFinite` for infinity acceptance must now set `InfiniteValuePolicy.AllowInfinity` explicitly.
- `TimeAxis` timestamped axes no longer expose sentinel uniform values; uniform-only properties now throw when misused.
- `NumericResult<T>` no longer exposes success/failure fields interchangeably; misuse now throws explicit `InvalidOperationException`.

### Validation
- Local build: `dotnet build TensorSpace.slnx` ✅
- Local tests: `dotnet test TensorSpace.slnx -c Release` ✅ (34/34 passed)
- GitHub Actions TensorSpace CI: ✅ active workflow, latest run successful on both `windows-latest` and `ubuntu-latest`.

### Architectural questions for review
- Should missing observations remain represented by `double.NaN` in v0.1, or should TensorSpace adopt an explicit observation-mask type in a future milestone?
- Should `InfiniteValuePolicy.AllowInfinity` remain supported in Core, or be removed/restricted to avoid undefined downstream numerical behavior?

## 2026-11-23 — T1.1 preprocessing implementation
- Added new project `TensorSpace.SignalProcessing` and test project `TensorSpace.SignalProcessing.Tests` with dependency boundary `SignalProcessing -> Core`.
- Implemented T1.1 preprocessing APIs in `TensorSpace.SignalProcessing.Preprocessing`:
  - `SignalPreprocessor.RemoveMean(...)`
  - `SignalPreprocessor.DetrendLinear(...)`
  - Result contracts: `MeanRemovalResult`, `LinearDetrendResult`
  - Error contract constants: `PreprocessingErrorCodes`
- Implemented numerically stable linear detrending using centered coordinates (without normal-equation inversion).
- Added explicit diagnostics in results (sample count, sampling interval/unit, residual RMS, trend coefficients, centered-coordinate usage).
- Enforced explicit failures for invalid axis kind, non-finite inputs, cancellation, and resource-budget limits.
- Fixed synthetic fixture sample-interval validation before reusing fixtures for T1 tests.

### T1.1 validation
- Build: `dotnet build TensorSpace.slnx` ✅
- Tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 15 passed
  - Total: 49 passed, 0 failed

### T1.1 status
- Completed T1.1 only. Did not start T1.2 window functions.

## 2026-11-23 — T1.1 numerical hardening
- Replaced direct Kahan summation of unscaled values with maximum-magnitude scaling and compensated summation; the mean is then rescaled. This avoids overflow in intermediate sums when the mean is representable.
- Replaced direct residual squaring with scaled, compensated sum-of-squares RMS calculation.
- Rescaled the centered-coordinate linear fit and residual calculation to avoid overflow in covariance and intermediate trend subtraction; intercept, slope, residual, and RMS outputs are checked for finiteness.
- Added `preprocessing.numerical_failure` and `preprocessing.time_budget_exceeded` error codes. Unrepresentable derived values fail explicitly rather than producing a successful non-finite result.
- `MaxIterations` is now defined as an upper bound on scalar sample visits per operation; preprocessing conservatively preflights 5*N for mean removal and 6*N for linear detrending.
- `MaxMemoryMegabytes` is enforced against estimated additional output storage (residual temporary + immutable copy + fixed overhead). `MaxWallClockTime` is checked at sample and phase boundaries. Documented that managed allocations/runtime overhead cannot be interrupted or measured as a process-wide hard cap.
- Cancellation is checked throughout validation, fitting, residual generation, RMS evaluation, and before returning results.
- Added regressions for `double.MaxValue` mean/RMS cases, unrepresentable residual failure, extreme linear trends, one/two-sample behavior, and iteration/memory/time budget boundaries.

### T1.1 hardening validation
- Build: `dotnet build TensorSpace.slnx` ✅ (warnings treated as errors)
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 22 passed
  - Total: 56 passed, 0 failed, 0 skipped

### Numerical limitations
- Input-double quantization limits recovery of trends smaller than the representable spacing at the signal's magnitude; centered/scaled fitting cannot restore information absent from input samples.
- Derived intercepts or residuals outside the finite `double` range return `preprocessing.numerical_failure` rather than being clipped.
- Memory budgeting is an estimate of operation-owned output buffers, not a hard process memory limit; time budgets are observed at loop/phase boundaries and cannot preempt a single allocation/runtime operation.

### Review status
- T1.1 numerical hardening complete; stopped before T1.2.

## 2026-11-23 — T1.2 window functions
- Documented exact Rectangular, Hann, Hamming, and Blackman coefficient formulas in `docs/NUMERICAL-SPEC.md`, with explicit symmetric (`D=N-1`) and periodic (`D=N`) denominator conventions.
- Documented explicit N=1 unit-coefficient behavior and exact N=2 coefficient vectors for every window/convention combination before implementing the API.
- Implemented `TensorSpace.SignalProcessing.Windows.WindowFunction.Create`, immutable `WindowDefinition`, and `WindowFunction.Apply` returning `NumericResult<WindowApplicationResult>`.
- Exposed coefficient vectors, type/convention, coefficient sum, coherent gain, window energy, and mean-square energy metadata.
- Application multiplies by sample index, preserves the original axis and input, rejects non-finite samples explicitly, and enforces cancellation, iteration, estimated memory, and wall-clock budgets.
- Added independent four-sample coefficient fixtures for both conventions; tested N=1/N=2 edge behavior, metadata, deterministic results, immutability, mismatched lengths, enum/length validation, non-finite samples, and resource/cancellation limits.
- No FFT or spectral analysis was implemented.

### Low-priority T1.1 follow-up
- Review unconditional `Math.Clamp` calls in the scaled mean, linear fit, and RMS calculations. Determine whether each clamp only corrects harmless floating-point roundoff or could conceal a significant out-of-range intermediate; add diagnostics/tests or remove the clamp as appropriate. This is recorded for review and was not changed in T1.2.

### T1.2 validation
- Build: `dotnet build TensorSpace.slnx` ✅ (warnings treated as errors)
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 47 passed
  - Total: 81 passed, 0 failed, 0 skipped

### Review status
- T1.2 implementation complete; stopped before T1.3 for architectural review.

## 2026-11-23 — T1.3 spectral estimation
- Documented the exact forward DFT sign (`exp(-i*2*pi*k*n/N)`), unnormalized scaling, one-sided bin mapping, coherent-gain amplitude scaling, DC/even-N Nyquist factors, physical frequency units, and one-sided PSD definition in `docs/NUMERICAL-SPEC.md` before implementation.
- Added `MathNet.Numerics` version `5.0.0` as the vetted FFT dependency. `SpectralEstimator` uses `Fourier.Forward(..., FourierOptions.NoScaling)` over a complex buffer with zero imaginary input; no production FFT implementation was written in-house.
- Added immutable spectral output contracts: `SpectrumBin`, `SpectrumResult`, and `DftScalingConvention.UnnormalizedForward`.
- Implemented one-sided real-input estimation with bins `0..floor(N/2)`, cycles/sample and cycles per declared sample-interval unit, frequency resolution, DFT components/magnitude, coherent-gain-corrected amplitude, and window-energy-normalized one-sided power spectral density.
- Added explicit failures for timestamped axes, length mismatch, non-finite values, unrepresentable outputs, zero coherent gain, zero energy, cancellation, and exceeded iteration/memory/time budgets. When a window has both zero gain and zero energy, the primary failure identifies zero gain and includes a zero-energy warning; no window is silently changed.
- Added independent known-answer tests for bin-centered and two-frequency cosines, odd/even lengths and Nyquist, constant/zero signals, non-unit sample intervals, DFT sign, PSD integration and amplitude distinction, window leakage versus Hann, zero-normalization N=2 windows, invalid inputs, determinism, immutability, and resource boundaries.
- No peak detection, harmonic fitting, or forecasting was implemented.

### T1.3 validation
- Build: `dotnet build TensorSpace.slnx` ✅ (warnings treated as errors)
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 66 passed
  - Total: 100 passed, 0 failed, 0 skipped

### T1.3 limitations for review
- Coherent-gain amplitude is a bin-centered estimate, not an unbiased amplitude estimator for off-bin signals; leakage and short-window limitations remain.
- Sample interval units are carried through as declared. The estimator does not infer a conversion to seconds/Hz.
- Iteration and memory budgets use documented preflight estimates. The synchronous Math.NET FFT call cannot be interrupted mid-transform; cancellation and elapsed-time limits are checked immediately before and after the call.
- Symmetric Hann/Blackman windows of length two remain valid window definitions but cannot produce normalized spectra because both coherent gain and energy are zero; these are reported explicitly without changing the window.

### Review status
- T1.3 implementation complete; stopped before T1.4 peak detection for architectural review.

## 2026-11-23 — T1.3 spectral numerical hardening
- Replaced the PSD chain `(|X|/sqrt(E))*sqrt(DeltaT*q)` followed by squaring with exponent-scaled product/quotient evaluation for `q*DeltaT*|X|^2/E`; coherent-gain amplitude normalization uses the same scaled approach for `q*|X|/C`.
- The scaled calculation avoids avoidable intermediate overflow/underflow and explicitly fails if a nonzero amplitude/PSD rounds to zero or exceeds finite `double` range. No values are clamped, no windows are substituted, and DFT/amplitude/PSD conventions are unchanged.
- Added checks for nonzero window products that underflow to zero, plus retained finite checks for DFT coefficients, magnitude, frequencies, amplitude, and PSD.
- Verified the exponent-scaled frequency-resolution calculation at `double.MaxValue`; too-small positive intervals whose reciprocal resolution is not representable return `spectral.numerical_failure`.
- Added independent regressions for large/small finite sample magnitudes and sample intervals, small Hamming and larger rectangular coherent-gain/energy values, representable PSD despite extreme intermediate scales, and explicit PSD/frequency overflow and underflow failures.

### T1.3 hardening validation
- Build: `dotnet build TensorSpace.slnx` ✅ (warnings treated as errors)
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
	- `TensorSpace.SignalProcessing.Tests`: 74 passed
  - Total: 108 passed, 0 failed, 0 skipped

### Numerical limitations for review
- This hardening guarantees finite published outputs and avoids intermediate range loss for amplitude/PSD factor chains; FFT implementation rounding and input quantization remain governed by IEEE-754 double precision.
- A zero PSD is valid for an exactly zero transform coefficient; a positive PSD too small to produce a nonzero `double` is reported as numerical failure.
- The Math.NET transform remains synchronous and cannot be interrupted mid-call; cancellation/time checks remain at FFT dispatch/completion boundaries.

### Review status
- T1.3 numerical hardening complete; stopped before T1.4.

## 2026-11-23 — T1.4 spectral peak detection
- Added immutable peak-detection options, candidate, and result contracts plus deterministic candidate detection over the existing `SpectrumResult`; no FFT, interpolation, frequency refinement, harmonic regression, or forecasting was added.
- Documented the exact adjacent-bin neighborhood, equal-valued plateau handling (lowest-index representative, strict superiority over outside neighbors), inclusive physical-frequency range, bin/frequency separation semantics, endpoint policy, ranking, and deterministic tie-break in `docs/NUMERICAL-SPEC.md` before implementing detection.
- Default ranking is one-sided amplitude; PSD ranking is selectable. Candidates are greedily retained in descending ranking-value then ascending-bin order, rejecting candidates strictly closer than the configured separation. DC and even-length Nyquist are excluded by default; excluded endpoints still participate in local-maximum comparisons.
- A zero spectrum, flat multi-bin spectrum, or absence of eligible candidates returns a successful empty result with a distinct warning. A nonzero singleton is eligible only as DC when DC inclusion is enabled. Results carry bin index, both frequency representations, amplitude, PSD, ranking metadata, and sample/window/scaling metadata. Input spectra remain immutable.
- Options and spectrum metadata are validated explicitly; cancellation, estimated iteration/memory limits, and elapsed-time limits are checked. Updated `docs/TEST-STRATEGY.md` for peak-specific known-answer, option, immutability, cancellation, and budget coverage.
- Numerical/API limitations: candidates identify existing FFT bins only and are bounded by spectrum resolution; exact-value plateaus are based on exact `double` equality. Iteration and memory limits use conservative preflight estimates, not measured operation counts or process-wide memory. Sorting is synchronous and cannot be interrupted mid-sort; cancellation/time checks bracket it.

### T1.4 validation
- Focused detector tests: `dotnet test tests/TensorSpace.SignalProcessing.Tests/TensorSpace.SignalProcessing.Tests.csproj -c Release --filter FullyQualifiedName~SpectralPeakDetectorTests` ✅ (16/16 passed).
- Full build: `dotnet build TensorSpace.slnx -c Release` ✅ (0 warnings, 0 errors; warnings treated as errors by project settings).
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 90 passed
  - Total: 124 passed, 0 failed, 0 skipped

### Review status
- T1.4 implementation complete; stopped before T1.5 for architectural review.

## 2026-11-23 — T1.5 diagnostics and integration
- Added `SignalProcessingPipeline.Analyze` with immutable options/results and explicit preprocessing selection (`None`, mean removal, or linear detrending), window type/convention, and peak options. The pipeline composes existing stages and passes `WindowApplicationResult` directly to a new spectral-estimator overload so the window is applied exactly once.
- Added immutable cross-stage `SignalProcessingDiagnostics`: sample count/interval/units, preprocessing method and applicable mean/trend/RMS values, window type/convention/coherent gain/energy, DFT scaling, frequency resolution, selected peaks, ordered warnings, effective options, and the Core `AlgorithmDescriptor` (algorithm version `1.0.0`, options/output schema `1`). Successful `NumericResult` warnings match diagnostics; stage failures preserve codes/warnings and name the failing stage in the message.
- Pipeline cancellation is shared across stages; remaining wall-clock budget is passed into each stage and checked at boundaries. Added aggregate work and memory preflights in addition to existing per-stage checks. Estimates are documented as conservative operation-owned resource estimates, not process-wide hard limits; synchronous FFT, window generation, sorting, and runtime work cannot be interrupted mid-call.
- Hardened window application to fail explicitly if a nonzero sample/coefficient product underflows to zero, matching the spectral estimator's numerical policy and preserving failure visibility when operating on windowed results.
- Addressed T1.4 follow-ups: documented that frequency filters/end-point rules apply to the lowest-index plateau representative (a plateau is dropped if that representative is excluded); detector now validates frequency resolution against sample count and sample interval; added exact physical-frequency separation-boundary tests.
- Added integration fixtures for two known tones and physical units, periodic Hann amplitude normalization, trend removal, deterministic bounded noise, zero/constant/one-sample/missing/infinite/irregular inputs, warning/error propagation, reproducibility, immutability, cancellation, wall-clock, and aggregate budget boundaries. No new package or financial-domain dependency was added. Updated architecture, numerical/test strategy, and roadmap docs.
- Limitations: candidates remain FFT-bin locations; leakage, aliasing, and coarse resolution for short records remain. Aliasing cannot be inferred or corrected without source-band/anti-alias metadata; missing values are rejected rather than imputed; irregular axes are not resampled.

### T1.5 validation
- Focused pipeline integration tests: 15 passed, 0 failed.
- Full Release build: `dotnet build TensorSpace.slnx -c Release` ✅ (0 warnings, 0 errors; warnings treated as errors).
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 109 passed
  - Total: 143 passed, 0 failed, 0 skipped

### Review status
- T1.5 implementation complete; T1 is ready for final milestone review. No T2 work was started.

## 2026-11-23 — T2.0 harmonic-fitting architecture and numerical design
- Reviewed the accepted Core/SignalProcessing boundaries, numerical contracts, test strategy, roadmap, API sketch, migration history, and T1.1–T1.5 APIs. T2 remains within `TensorSpace.SignalProcessing`; no new assembly or package is proposed.
- Created `docs/T2-ARCHITECTURE.md`, `docs/T2-NUMERICAL-SPEC.md`, `docs/T2-TEST-PLAN.md`, and `docs/T2-IMPLEMENTATION-PLAN.md`. Updated the shared numerical baseline, roadmap, and this log.
- Proposed fixed-frequency least squares with centered sample coordinates, cycles/sample inputs, intercept plus optional trend, immutable components/results/diagnostics, Math.NET Numerics 5.0.0 thin QR solve and SVD rank/condition diagnostics. T1 peaks hand off only frequency values; fitting uses original unwindowed observations and has no FFT contract dependency.
- Specified strict rank-deficiency failure, default ill-conditioning rejection at `conditionNumber > 1/sqrt(machine epsilon)` with explicit warning-only opt-in, phase-unavailable threshold, reconstruction/residual convention, and aggregate work/memory/time/cancellation estimates. No T2 implementation or T2.1 work was started.
- Carried open T1 items forward: review T1.1 unconditional clamps; synchronous FFT/sort/factorization cancellation limits; estimated rather than process-wide resource limits; T0.1 missing-mask/infinity policy questions; and remote Windows/Linux Actions verification for the latest local T1.5 commit. T1.4 plateau, metadata-consistency, and physical-separation follow-ups are recorded as resolved in T1.5.
- No build or test run was needed for this documentation-only design change. T2.1 is explicitly blocked until independent review approves the T2.0 decisions.

## 2026-11-23 — T2.1 fixed-frequency harmonic regression
- Implemented immutable `HarmonicFitOptions`, `FittedHarmonicComponent`, `HarmonicFitResult`, and `HarmonicFitDiagnostics`, stable `harmonic.*` errors, and `HarmonicRegressor.Fit` in the existing `TensorSpace.SignalProcessing.Harmonic` namespace. No assembly, package, FFT, finance, UI, database, or network dependency was added.
- Fit uses Math.NET Numerics 5.0.0 thin Householder QR without forming normal equations. The model uses centered sample coordinates, an intercept, optional slope per sample, and caller-supplied fixed frequencies in cycles/sample. Results preserve caller frequency order and report sample interval/unit; phase follows the center-referenced `atan2(-b,a)` convention.
- Validated finite open-interval frequencies, exact duplicates, uniform axes, minimum sample count, finite observations, and distinct missing (`NaN`) versus infinite input failures. Options, components, diagnostics, and result collections are immutable. Fitted coefficients and amplitudes are checked for finiteness; phase uses the documented absolute-plus-relative threshold and produces a warning when unavailable.
- Enforced the versioned T2 work estimate `N*p + 2*N*p^2 + 4*p^3 + 12*N` and memory estimate `(3*N*p + 8*p^2 + 2*N + 16*p + 128)*sizeof(double)` before workspace allocation. Checked cancellation and elapsed time during validation, design/basis construction, QR boundaries, coefficient/component processing, and result construction. Synchronous Math.NET factorization/solve calls cannot be interrupted mid-call.
- Added independent analytic tests for a phased cosine, intercept-only including N=1, intercept plus centered trend, multiple frequencies in caller order, odd/even records, non-unit sampling intervals, near-DC/near-Nyquist frequencies, large sample indices, zero-amplitude phase warnings, invalid/duplicate frequencies, insufficient observations, missing/infinite samples, timestamped axes, immutability, deterministic repeats, and iteration/memory/time/cancellation boundaries.
- T2.1 intentionally does not implement SVD rank/condition diagnostics or T2.2 policy, and does not expose T2.3 reconstruction/residual fields. It rejects exact zero QR pivots only; near-rank-deficient designs are not classified. Per the staged implementation plan, this T2.1 QR solve is unscaled; extreme observation scales and poorly scaled columns remain limitations for T2.2 rather than being represented as fully hardened here. No placeholders are published.

### T2.1 validation
- Focused harmonic tests: 18 passed, 0 failed.
- Full Release build: `dotnet build TensorSpace.slnx` ✅ (warnings treated as errors).
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 127 passed
  - Total: 161 passed, 0 failed, 0 skipped
- Remote Windows/Linux Actions were not run for this local T2.1 commit.

### Review questions and limitations
- Confirm that the staged unscaled QR solve and exact-zero-pivot-only guard are acceptable for T2.1, with scaling/SVD rank classification remaining gated to T2.2.
- Confirm the T2.1 result shape should continue to omit reconstruction, residual, RMS, degrees-of-freedom, and rank/condition fields until those calculations are implemented in T2.2/T2.3.
- Carried T1/T0 technical debt remains: review T1.1 unconditional clamps; consider explicit missing-observation masks and the Core infinity policy; verify remote Windows/Linux Actions for the latest local milestone commits.
- Numerical limitations: fixed frequencies are not refined; phase near zero amplitude is undefined; near-collinear designs may return inaccurate finite coefficients until SVD classification/scaling; sample resolution, leakage, aliasing, and input quantization remain. The QR provider call is synchronous and the estimate is not a process-wide resource cap.

### Review status
- T2.1 implementation complete and stopped for independent review. No T2.2 work was started.

## 2026-11-23 — T2.2 numerical hardening
- Added validated `IllConditioningPolicy` options with `Reject` as the default and `AllowWithWarning` as the only opt-in. The existing two-argument `HarmonicFitOptions` construction remains source-compatible.
- Replaced the unscaled solve with scaled Euclidean column norms, in-place column normalization, and right-hand-side scaling by maximum absolute observation. Coefficients are restored using exponent-scaled product/quotient arithmetic; an unrepresentable or nonzero-underflow coefficient returns `harmonic.numerical_failure`.
- Added Math.NET Numerics 5.0.0 singular-value-only SVD (`Matrix.Svd(computeVectors: false)`) of the normalized design. Numerical rank uses `max(N,p) * 2^-52 * sigmaMax`, with strict `singularValue > rankTolerance`; condition is `sigmaMax/sigmaMin`; ill-conditioning is `condition > 1/sqrt(2^-52)`. Rank deficiency is rejected under either policy, and full-rank ill-conditioned fits are rejected or warning-enabled according to policy.
- Extended immutable diagnostics with numerical rank, rank tolerance, condition number, policy, and the QR/SVD strategy. Failures for rank deficiency and rejected ill-conditioning include actionable numeric warnings. No normal equations, regularization, column dropping, pseudoinverse, or T2.3 reconstruction/residual outputs were introduced.
- Verified the Math.NET 5.0.0 API documentation and tests for thin Householder QR and singular-value-only SVD. The installed package XML describes an ordering for `S`, but observed `Svd(false)` results in the target runtime did not match that ordering; the implementation scans all singular values for minimum/maximum rather than depending on order. No vectors are requested or consumed.
- Added independent regressions for a well-conditioned full-rank fit, close distinct frequencies above the ill-conditioning threshold (default reject and explicit warning path), near-duplicate distinct frequencies below the numerical-rank threshold under both policies, very small/large finite observations, a large trend-column norm, zero observations/component amplitude, coefficient recovery after scaling, and explicit unrepresentable-coefficient failure. Existing T2.1 analytic, validation, determinism, budget, cancellation, and immutability tests remain passing.

### T2.2 validation
- Focused harmonic regression tests: 27 passed, 0 failed.
- Full Release build: `dotnet build TensorSpace.slnx -c Release` ✅ (0 warnings, 0 errors; warnings are treated as errors).
- Complete tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 136 passed
  - Total: 170 passed, 0 failed, 0 skipped

### T2.2 limitations and review status
- Numerical rank remains tolerance- and normalized-matrix-dependent. `AllowWithWarning` permits finite full-rank coefficients but does not guarantee scientific identifiability or high accuracy for nearly collinear basis columns.
- Maximum-magnitude response scaling can lose contributions far below the representable ratio of the dominant observations; coefficients that cannot be represented after rescaling fail explicitly. Phase may still be unavailable under the existing absolute-plus-relative threshold.
- Synchronous Math.NET QR and SVD calls cannot be interrupted mid-call; elapsed-time and cancellation checks run around the calls and through surrounding loops. Resource estimates remain operation-owned estimates, not process-wide caps.
- T2.3 reconstruction/residual metrics, bounded frequency refinement, model-order selection, forecasting, and T3 contracts remain out of scope. T2.2 is complete and stopped for independent review.

## 2026-11-23 — T2.3 reconstruction and residual diagnostics
- Extended immutable `HarmonicFitResult` with reconstructed and residual `SampledSeries`, residual RMS, and residual degrees of freedom. Both output series reuse the original immutable axis and value unit; residuals are `input - reconstruction`.
- Added centered-model reconstruction using scaled terms and compensated accumulation, with finite-result checks for each prediction, residual, and scaled sum-of-squares RMS. Unrepresentable values return `harmonic.numerical_failure`; no clamping or substituted coefficients are used.
- Added `harmonic.no_residual_degrees_of_freedom` as a success warning when `N == p`. Residual degrees of freedom are `N-p`; residual RMS uses denominator `N`, including exactly determined fits.
- For intercept-only fits, compensated summation of the scaled observations replaces QR's scalar intercept to prevent roundoff from turning an exact zero mean at extreme magnitudes into a huge nonzero coefficient and overflowing residual. This preserves the same least-squares model and QR/SVD rank and conditioning validation; nonzero coefficient underflow still fails explicitly.
- Added independent regressions for two tones plus trend, odd/even records, non-unit interval and axis/unit preservation, deterministic residual RMS, zero degrees of freedom, maximum finite residuals, reconstruction/residual overflow, subnormal coefficient recovery/underflow, and immutable outputs. Focused harmonic tests: 38 passed, 0 failed.

### T2.3 validation
- Full Release build: `dotnet build TensorSpace.slnx -c Release` ✅ (0 warnings, 0 errors; warnings are treated as errors).
- Complete Release tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 147 passed
  - Total: 181 passed, 0 failed, 0 skipped

### T2.3 limitations and review status
- Reconstruction is limited to the original training samples; no prediction/forecast API is added. RMS reports the population residual RMS `sqrt(sum(r^2)/N)`; degrees of freedom are reported separately as `N-p`.
- Scaled compensated model accumulation avoids unscaled intermediate overflow, but contributions too small to survive alignment to the largest term may be rounded away. Arbitrary-precision summation is not provided.
- Synchronous Math.NET QR/SVD calls remain uninterruptible mid-call; cancellation/time checks bracket those calls and run through sample and reconstruction work. Budget values remain conservative operation estimates, not process-wide caps.
- T2.3 is complete and stopped for independent review. T2.4 candidate handoff/execution-limit work and all later milestones remain unstarted.

## 2026-11-23 — T2.4 T1 handoff and execution hardening
- Added integration tests for T1 spectral peak discovery followed by fixed-frequency fitting. Handoff copies only `FrequencyCyclesPerSample`; DC and Nyquist candidates are rejected by `HarmonicFitOptions`. A periodic-Hann discovery fixture fits the original unwindowed samples and confirms fitting the windowed values changes amplitudes. Single-/two-tone results, caller ordering, deterministic reconstruction/residuals, and insufficient sample counts are covered.
- Kept production assembly boundaries unchanged: `TensorSpace.SignalProcessing.Harmonic` references no Spectral, Windows, FFT, or finance-specific types; no project or package dependency was added.
- Versioned the resource preflight estimates as v2. Work is `2*N*p + 2*N*p^2 + 4*p^3 + 14*N`; memory is `(3*N*p + 8*p^2 + 6*N + 18*p + 128) * sizeof(double)`. The work increment budgets reconstruction/compensated accumulation and the intercept-only mean pass; memory now explicitly budgets observations, scaled observations, reconstruction/residual arrays and immutable copies, plus scaled-term scratch. Overflow still saturates to an exceeded budget. Resource errors identify estimate version 2.
- Added exact work acceptance/one-unit rejection and memory-MiB acceptance/one-MiB-below rejection tests. The memory acceptance test verifies preflight reaches the SVD dispatch boundary; it uses the internal deterministic elapsed-time seam to stop before provider allocation. Added deterministic elapsed-budget tests at preflight, SVD/QR dispatch/completion, and result construction, plus cancellation while processing, reconstructing, and finalizing output.
- Documented that intercept-only fits use the T2.3 compensated scaled mean while retaining QR/SVD rank and conditioning validation; an independent well-conditioned fixture matches the ordinary least-squares arithmetic mean.

### T2.4 validation
- Focused harmonic and T1-to-T2 integration tests: 53 passed, 0 failed.
- Full Release build: `dotnet build TensorSpace.slnx -c Release` ✅ (0 warnings, 0 errors; warnings are treated as errors).
- Complete Release tests: `dotnet test TensorSpace.slnx -c Release` ✅
  - `TensorSpace.Core.Tests`: 34 passed
  - `TensorSpace.SignalProcessing.Tests`: 162 passed
  - Total: 196 passed, 0 failed, 0 skipped
- `git diff --check` passed; Harmonic source inspection confirmed no T1 spectral/window/FFT references.

### T2.4 limitations and review status
- Cancellation and elapsed-time checks cover loops and bracket synchronous Math.NET QR/SVD operations; the provider calls themselves cannot be interrupted. The internal elapsed-time seam exists only for deterministic tests; production uses `Stopwatch`.
- Version-2 work and memory formulas remain conservative operation estimates, not process-wide caps; runtime and numerical-provider allocations not represented by the estimator are excluded.
- T2.4 is complete and stopped for independent review. T2.5 hardening remains unstarted; no frequency refinement, model-order selection, forecasting, or T3 contract was added.

## 2026-11-23 — T2.5 final numerical validation and hardening
- Audited T2.1–T2.4 against the numerical specification, regression plan, architecture boundaries, and public error/warning/result contracts. No finance/application dependency or new project/package was introduced; fixed-frequency, centered-phase, immutable-result, and error-code contracts are unchanged.
- Hardened SVD workspace usage: Math.NET singular-value-only SVD is now applied to the square `R` factor returned by the existing thin QR, rather than to the tall normalized design matrix. Since `A_s = Q R` with orthonormal `Q`, the singular values and documented rank/condition thresholds are unchanged. This avoids an implementation-dependent `N x N` left-singular-vector workspace when `computeVectors:false`; the selected provider and version remain Math.NET Numerics 5.0.0.
- Replaced the prior synthetic memory-boundary timeout fixture with an actual 50,000-sample fit accepted at the exact version-2 estimated memory boundary; the one-MiB-below case still fails in preflight. Added independent off-bin handoff validation showing the FFT peak remains a fixed bin frequency (no refinement), and deterministic weak-component/noise validation with analytically known coefficients and residual RMS.
- Updated the numerical specification, architecture, test plan, implementation plan, and roadmap to document SVD-of-`R` equivalence, off-bin candidate limits, new regression fixtures, and final T2 review status. No public mathematical convention or frequency-refinement capability was added.

### T2.5 validation
- Focused harmonic and T1-to-T2 integration tests: 55 passed, 0 failed.
- Full Release solution build: `dotnet build TensorSpace\TensorSpace.slnx -c Release` succeeded with 0 warnings and 0 errors; repository build settings treat warnings as errors.
- Complete Release solution tests: `dotnet test TensorSpace\TensorSpace.slnx -c Release --no-build` passed: `TensorSpace.Core.Tests` 34, `TensorSpace.SignalProcessing.Tests` 164; total 198 passed, 0 failed, 0 skipped.
- `git diff --check` passed. The T2.4 GitHub Actions run (`45226742774`, commit `edfabc7`) passed both `ubuntu-latest` and `windows-latest` Release build/test jobs. The T2.5 worktree changes are not pushed, so no remote CI result is claimed for the T2.5 commit. Local Linux execution was unavailable (WSL contains only Docker distributions without .NET).

### T2.5 limitations and review status
- The SVD-of-`R` replacement preserves singular values mathematically; numerical rank remains tolerance- and scaling-dependent, and near-collinear full-rank fits may be inaccurate even when explicitly allowed with a warning.
- Fixed candidate frequencies are not refined. Off-bin spectral candidates may bias fitted coefficients and residuals. Aliasing, leakage, input quantization, and short-record identifiability remain intrinsic limitations.
- Synchronous Math.NET QR/SVD calls cannot be interrupted mid-call. Version-2 work and memory budgets are estimates, not process-wide caps; caller input, CLR/runtime overhead, and unrepresented provider allocations are excluded.
- Carried T1/T0 technical debt remains: review T1.1 unconditional clamping; synchronous FFT and peak-sort interruption/budget limits; explicit missing-value mask and Core infinity-policy questions. Harmonic fitting itself rejects NaN and infinity distinctly.
- T2.5 local validation was complete and the cross-platform release gate was pending at that point; the successful Windows/Linux run is recorded in the follow-up entry below. No T3, frequency refinement, model-order selection, or forecasting was started.

## 2026-11-23 — T2 cross-platform release gate
- Confirmed commit `e1cda07e0eb54ad797b072e1567d3cf3ad12015b` is present on `origin/main` and tested by GitHub Actions workflow run [45228092470](https://github.com/MarbleTree/TensorSpace/actions/runs/45228092470).
- Both Release matrix jobs passed against that exact SHA: [Windows job](https://github.com/MarbleTree/TensorSpace/actions/runs/45228092470/job/137879932903) (`windows-latest`) and [Linux job](https://github.com/MarbleTree/TensorSpace/actions/runs/45228092470/job/137879933515) (`ubuntu-latest`). Each built the complete .NET 10 solution with 0 build warnings and 0 errors, then passed all tests: Core 34/34 and SignalProcessing 164/164 (including harmonic regression), total 198/198; 0 skipped.
- The Actions workflow completed successfully. Hosted action setup emitted non-failing Node.js deprecation warnings; no project build/test warning or failure was reported.
- T2 release gate is closed. Fixed-frequency-only behavior, tolerance-dependent conditioning, uninterruptible synchronous numerical-library calls, and estimated (non-process-wide) resource budgets remain limitations. T3 remains unstarted and requires separate approval.

## 2026-11-23 — T3.0 model contract architecture and specification
- Reviewed accepted `docs/ADR/0001-core-boundaries.md`; Core result/data/context/budget/descriptor contracts; T2 harmonic options, fitted components/results/diagnostics and numerical/test/implementation documents; dependency graph, package references, .NET 10 warnings-as-errors configuration, and Windows/Linux CI workflow. Existing production dependencies remain Core <- SignalProcessing, with Math.NET Numerics 5.0.0 only in SignalProcessing; no prior T3-specific ADRs existed.
- Created `docs/T3-ARCHITECTURE.md`, `docs/T3-MODEL-CONTRACTS.md`, `docs/T3-EVALUATION-SPEC.md`, `docs/T3-SERIALIZATION-SPEC.md`, `docs/T3-IMPLEMENTATION-PLAN.md`, `docs/T3-TEST-PLAN.md`, and four proposed ADRs under the existing case-sensitive `docs/ADR/` directory.
- Recommended Option C: keep harmonic-specific descriptors, snapshots, and evaluation in the existing SignalProcessing assembly; defer a generic Models assembly until another model family justifies it; keep any JSON serializer in an optional adapter package. Model schema version is separate from the existing algorithm implementation version. Model parameters, fit provenance/diagnostics, and training artifacts are separate concepts; snapshots need no observations and exclude reconstruction/residual arrays by default.
- Proposed sample-index-from-training-start coordinates with T2 center semantics, fractional evaluation, in-range-by-default bounds, and explicit mathematical extrapolation opt-in (not forecasting). Specified stable model IDs, compatibility/unknown-feature rules, finite-value import validation, neutral JSON, cancellation/budget policy, deterministic serialization goals, and T3.1–T3.4 scopes and test gates.
- Clarified that evaluation reports out-of-training-range coordinate counts and an explicit extrapolation warning, while schema and format versions use major/minor fields independent of algorithm version.
- Updated the roadmap and architecture/API overview; aligned T2 document status with the completed release gate. **No production code, project references, package references, or APIs changed.**
- Documentation consistency checks: verified all six required T3 documents and four ADRs exist; reviewed cross-document IDs, equations, version distinctions, assembly recommendation, milestone dependencies, examples, and unresolved questions; `git diff --check` passed. No build/tests were required for this documentation-only milestone.
- T3.0 is complete as a proposal and stopped for independent architectural review. Open decisions include approval of Option C and identifiers, extrapolation default, provenance layering, serializer compatibility policy/package, and payload limits. T3.1 has not started.

## 2026-11-23 — T3.1 model descriptors and immutable snapshots
- Implemented `HarmonicModelDescriptor`, `HarmonicModelComponent`, `HarmonicModelParameters`, `HarmonicFitProvenance`, and `HarmonicModelSnapshot` in the existing `TensorSpace.SignalProcessing.Harmonic` namespace. The descriptor contains mandatory model identity and exact schema `1.0` support; algorithm identity is separate and optional in fit provenance. Unknown types, schema versions, conventions, capabilities, and required features fail explicitly.
- Chose a portable immutable projection of every current T2 `HarmonicFitDiagnostics` value rather than retaining that T2 type. The projection preserves the actual `AlgorithmDescriptor`, sample/center metadata, rank/threshold/condition/policy, solver metadata, and copied warnings. Manually authored parameters have no provenance by default; callers can only supply provenance explicitly.
- Added `HarmonicFitResult.ToModelSnapshot()` as an extension method, preserving all T2 members and behavior. It copies coefficients bit-for-bit in caller order and metadata/provenance values, and retains no references to the fit result, original observations, reconstruction, or residual series.
- Added 26 focused tests for identity/version/convention compatibility, valid/invalid units and numerical parameters, odd/even centers, component order and exact coefficient-bit preservation, immutable copies, optional/actual provenance (including a real conditioning warning), fit conversion independence, and forbidden assembly references.
- Validation on Windows: focused tests 26/26 passed; full Release build succeeded with 0 warnings and 0 errors; full Release tests passed Core 34/34 and SignalProcessing 190/190 (total 224/224, 0 skipped). Linux CI was not run for this T3.1 change; cross-platform final validation is planned for T3.4.
- Updated T3 architecture/model/serialization/implementation/test specifications, ADRs, roadmap, and this log. No T2 APIs/algorithms, project references, package references, or production assembly boundaries changed. At this T3.0 checkpoint, T3.2 evaluation and T3.3 serialization had not started.
- T3.1 is complete and stopped for independent review. Remaining limitations: only descriptor schema 1.0 is accepted; schema 1.0 has no supported required-feature IDs; provenance is caller-trusted when manually supplied; serializer import/export and cross-platform CI remain future work.

## 2026-11-23 — T3.2 harmonic model evaluation
- Implemented `HarmonicModelEvaluator` scalar and batch APIs, immutable evaluation options/results, stable `model.*` failures, caller-order preservation, and all-or-nothing batch semantics. Evaluation uses the original centered T2 equation at explicit zero-based sample-index coordinates; fractional coordinates are accepted, while extrapolation requires explicit opt-in and returns a warning that no predictive accuracy is implied.
- Implemented cycle reduction before `Math.SinCos`, conservative rejection at `abs(cycles) >= 2^52`, finite/unrepresentable output failures, and streaming exponent-scaled compensated accumulation. Snapshot coefficients and frequency conventions are not changed; no fitting/refinement/forecasting was added.
- Enforced cancellation, elapsed-time checks, and version-1 preflight budgets: `work_v1 = M * (2 + 8*K + (hasTrend ? 1 : 0))`; `memory_v1 = (2*M + 64) * sizeof(double)`. Equality is accepted; fixed overhead and runtime/provider memory remain estimates, and synchronous trigonometric calls cannot be interrupted.
- Added 23 focused evaluator tests for independent equation fixtures, odd/even centers, non-unit interval metadata, fractional coordinates, training boundaries and adjacent representable values, extrapolation warnings, nonfinite coordinates, empty and immutable results, scalar/batch parity and repeatability, phase threshold, zero/subnormal/maximum finite values, overflow, cancellation/time budgets, and exact work/memory boundaries.
- Validation on Windows: focused evaluator tests passed 23/23; full Release build succeeded with 0 warnings and 0 errors; complete solution tests passed Core 34/34 and SignalProcessing 213/213 (total 247/247, 0 skipped). GitHub Actions run [19](https://github.com/MarbleTree/TensorSpace/actions/runs/45271721057) passed Windows and Linux Release build/tests for commit `baac297dbe5ace7e524e92b61eedcaa965aa44e7`; each platform passed 247/247 tests with 0 skipped. The workflow emitted only an upstream Node.js 20 deprecation warning for GitHub Actions; no compiler warnings/errors were reported.
- Updated the evaluation specification, T3 test/implementation plans, roadmap, and this log. T0–T2 contracts and algorithms, project/package references, and assembly boundaries are unchanged. No finance, database, network, serializer, forecasting, or T3.3 work was introduced.
- T3.2 is complete and stopped for independent review. Remaining limitations: phase is conservatively rejected at the `2^52` cycle limit and is not guaranteed accurate immediately below it; runtime/platform trigonometric implementations may differ in low bits; resource estimates exclude provider/runtime overhead; cancellation cannot interrupt a single `Math.SinCos` call. No unresolved architectural decision was introduced; T3.4 still requires its own final release-commit validation.

## 2026-11-23 — T3.3 JSON serialization and consumer integration
- Added optional `TensorSpace.Serialization.Json` project. Dependency direction is adapter -> SignalProcessing -> Core; Core and SignalProcessing have no adapter or `System.Text.Json` references. The adapter uses only .NET 10 BCL JSON APIs and introduces no serializer NuGet dependency.
- Implemented `HarmonicModelJson.Serialize`/`Deserialize` with deterministic compact UTF-8 JSON, fixed field ordering, stable model/format IDs, independent format/model versions, sorted capability IDs, preserved harmonic order, exact finite double round trips including signed zero/subnormals, and an optional complete fit-provenance projection. No observations, reconstruction/residual arrays, CLR type names, or executable/polymorphic metadata are serialized.
- Applied approved compatibility rules: format `1.0` rejects unknown fields; newer compatible format minors may ignore unknown optional fields, while unknown required features fail; model schema support remains exactly `1.0`. Imported provenance is structurally validated metadata, not proof TensorSpace performed the fit.
- Added immutable configurable import limits: 16 MiB UTF-8 payload, depth 32, and 1,024 harmonic components by default. Payload length is checked before JSON parsing; component count is checked before model component allocation. Stable `model.*` failures cover malformed/unsupported/invalid data without returning partial snapshots or raw parser messages.
- Added 18 focused adapter tests for deterministic output, exact round trips, version/features/conventions, malformed and duplicate/missing fields, finite/unit/frequency validation, provenance, resource limits, unknown optional fields, and dependency boundaries. Added `samples/TensorSpace.Serialization.Json.Consumer`, which exercises fit -> snapshot -> JSON -> restore -> explicit evaluation through public APIs and labels extrapolation.
- Local Windows Release validation: build passed with 0 warnings/errors; tests passed Core 34/34, SignalProcessing 213/213, and Serialization.Json 18/18 (265/265 total, 0 skipped). The consumer sample built and ran. `dotnet pack` produced `TensorSpace.Serialization.Json.1.0.0.nupkg` with its included README and no packaging warnings.
- GitHub Actions run 21 ([run link](https://github.com/MarbleTree/TensorSpace/actions/runs/45276343383)) validated implementation commit `1d1a0328577df2e3515b494c67bed5d83ac3f5e2` on `windows-latest` and `ubuntu-latest`. Both Release builds passed with 0 compiler warnings/errors, and both test jobs passed Core 34/34, SignalProcessing 213/213, and Serialization.Json 18/18 (265/265 total, 0 skipped per platform). The hosted runners also emitted a Node.js 20 deprecation warning for existing GitHub Actions; it did not affect build/test results.
- Updated the serialization specification, JSON compatibility ADR, architecture, implementation/test plans, roadmap, package README, and this log. No T0–T2 APIs/algorithms or model equations changed. No finance, database, network, or application-specific dependency was introduced.
- T3.3 implementation and cross-platform validation passed independent review. T3.4 final hardening and release validation follows. Remaining limitations: only model schema `1.0` is understood; unknown optional fields are not preserved when forwarding; imported fit provenance cannot be authenticated; JSON import is bounded by configured payload/depth/component limits. No unresolved T3.3 architecture decision remains.

## 2026-11-23 — T3.4 final hardening and release validation
- Extended evaluator tests with an independent `BigInteger` exact-product remainder reference for large positive/negative coordinates and binary-inexact frequency `0.1`, precision-limit boundary checks, large opposite-sign cancellation, mixed-scale intercept/trend/harmonic terms, subnormal harmonic output, and exact scalar/batch parity. No numerical algorithm or public numerical contract changed; existing implementation passed these hardening cases.
- Added serializer regressions for duplicates at nested levels, invalid Unicode/escape sequences, oversized optional string arrays and warning collections, deep unknown compatible-minor fields, output exceeding the default import cap, and a byte-identical canonical import/export round trip. All invalid imports assert a stable failure without an accessible partial snapshot.
- Clarified serialization limits: payload/depth/component caps apply to import only; export can exceed the default import cap; unknown optional fields are not preserved; only model schema 1.0 is supported; provenance is not authenticated; extrapolation remains mathematical evaluation and is not forecast validation.
- Release package inspection initially identified missing README metadata in Core and SignalProcessing. Added README files and explicit package IDs, version 1.0.0, author, description, tags, and repository metadata for all three distributable packages. Repacked without warnings and inspected package manifests: Core has no dependencies; SignalProcessing declares Core 1.0.0 and MathNet.Numerics 5.0.0; Serialization.Json declares SignalProcessing 1.0.0. All three packages include README.md. Added the three Release pack commands to the Windows/Linux CI matrix.
- Local Release build passed with 0 warnings/errors. Complete tests passed Core 34/34, SignalProcessing 216/216, and Serialization.Json 23/23 (273/273 total, 0 skipped); focused evaluator tests passed 26/26 and adapter tests 23/23. The public-API fit -> JSON round-trip -> evaluation sample ran and labeled extrapolation. All three packages packed successfully with no packaging warnings.
- GitHub Actions run [23](https://github.com/MarbleTree/TensorSpace/actions/runs/45278695658) passed against T3.4 implementation commit `96b007f20b11090b512bc13bddfc7e228c06b628` on both `windows-latest` and `ubuntu-latest`. Each platform built Release with 0 warnings/errors, passed Core 34/34, SignalProcessing 216/216, and Serialization.Json 23/23 (273/273 total, 0 skipped), then packed all three libraries successfully. The only hosted-runner warning was upstream Node.js 20 deprecation from GitHub Actions; no compiler or package warnings occurred.
- T3.4 release validation is complete; stop for independent final T3 review. No T0–T3.3 numerical algorithms or model conventions changed. Final limitations remain: phase accuracy is not guaranteed immediately below the conservative 2^52-cycle rejection threshold; cross-runtime trigonometric low bits may vary; resource estimates are not process-wide memory caps; compatible unknown optional JSON fields are discarded; model schema 1.0 is the only supported schema; imported provenance is unauthenticated.

## 2026-11-24 — T3 accepted baseline and T4.0 smoothing design
- T0–T3 are accepted and form the baseline for T4.0. T3.4's historical validation evidence remains GitHub Actions run 23 on commit `96b007f20b11090b512bc13bddfc7e228c06b628`: Windows and Linux Release builds/tests passed (273 tests per platform) and all three packages packed. This entry records the current accepted milestone status; it does not claim an additional CI run or alter the historical test evidence.
- Reviewed current architecture/roadmap/ADRs/migration history and Core `SampledSeries`, `TimeAxis`, `NumericContext`, `NumericBudget`, `NumericResult<T>`, `AlgorithmDescriptor`; preprocessing, spectral/FFT, harmonic fitting/results, and package boundaries. Existing numerical algorithms/contracts and assembly dependencies remain unchanged.
- Created `docs/T4-ARCHITECTURE.md`, `docs/T4-SMOOTHING-CONTRACTS.md`, `docs/T4-NUMERICAL-SPEC.md`, `docs/T4-IMPLEMENTATION-PLAN.md`, `docs/T4-TEST-PLAN.md`, and proposed ADR-T4-001 through ADR-T4-004. Updated architecture, roadmap, T3 status summaries, and this log.
- Proposed immutable identity and configurable trailing SMA in `TensorSpace.SignalProcessing.Smoothing`, endpoint-labeled outputs, explicit `w-1` input-index mapping, endpoint residuals, finite/uniform input requirements, stable identifiers/errors, immutable output ownership, and cancellation/work/memory/time integration. SMA-2/3/5 remain configurations. No change to Core `TimeAxis` or other public contracts is proposed.
- Compared direct, rolling, compensated, scaled, and periodic-recompute sums. Proposed (not implemented or validated) a fixed-width exact superaccumulator with correctly rounded mean conversion; independent oracle tests and numerical review are mandatory before T4.2 release. Recorded frequency response/group delay, limits, test tolerances, work/memory estimates, and cross-platform/package test gates.
- T4.0 is documentation/design only. No production code, package, dependency, build, or test changed/run. Required documents, identifiers/equations, status consistency, and `git diff --cached --check` were verified. Independent architecture review is requested; T4.1 remains blocked until approval.

## 2026-11-24 — T4.1 smoothing foundation and identity
- Implemented the reviewed smoothing foundation in the existing SignalProcessing assembly: `ISignalSmoother`, `IdentitySmoother`, immutable `SmoothingResult`/`SmoothingDiagnostics`, and stable `SmoothingErrorCodes`. Identity preserves finite input bits and immutable series metadata, rejects timestamped/nonfinite inputs, produces positive-zero residuals, and preflights versioned work/memory estimates with cancellation/time checks. No SMA/options implementation or T4.2 work was started.
- Added 17 focused identity tests for exact preservation (including signed zero/subnormals/extreme finite values), residuals, metadata/ownership, invalid inputs, budget boundaries, cancellation/time checks, determinism, and atomic failure. Local complete Release validation passed: build 0 warnings/0 errors; 290 tests passed (Core 34, SignalProcessing 233, Serialization.Json 23), 0 failed/0 skipped.
- GitHub Actions [run 27](https://github.com/MarbleTree/TensorSpace/actions/runs/45562068118) passed against implementation commit [`b02425277c0c19f272bc2093b59bb6239d204473`](https://github.com/MarbleTree/TensorSpace/commit/b02425277c0c19f272bc2093b59bb6239d204473) on `windows-latest` and `ubuntu-latest`. Each platform built Release with 0 compiler warnings and 0 errors; each passed Core 34/34, SignalProcessing 233/233, and Serialization.Json 23/23 (290/290 total, 0 failed, 0 skipped); all three library packages packed successfully. The only CI warnings were upstream runner/action Node.js deprecations (`punycode` DEP0040 and the Node.js 20 action-runtime warning); no compiler or package warnings occurred.
- Recorded the independent architecture review decisions and accepted ADR-T4-001 through ADR-T4-004, including the T4.2 prototype validation requirements and T4.3 full-complex phase checks. Updated T4 design/status documents and roadmap with implementation and CI evidence. T4.1 now stops for independent implementation review; T4.2 remains unauthorized.

## 2026-11-24 — T4.1 independent approval and T4.2 trailing SMA implementation
- T4.1 implementation and validation commits `b02425277c0c19f272bc2093b59bb6239d204473` and `70aa4d297abcb7977577f3d1962d1f6348df35a7` passed independent implementation review. The review accepted ADR-T4-001 through ADR-T4-003 and accepted ADR-T4-004's fixed-width exact-accumulator direction subject to T4.2 correctness and performance validation. T4.2 was authorized; T4.3 remains unauthorized.
- Implemented immutable `SimpleMovingAverageOptions`, configurable trailing SMA, stable algorithm/version/schema identifiers, endpoint mapping and residual diagnostics, fixed-width exact accumulation with integer-rational ties-to-even conversion, and bounded cancellation/time/resource checks. The production implementation uses 34 `ulong` limbs and no BigInteger dependency; BigInteger is test-only. No Core contract, existing algorithm, package dependency, assembly boundary, FFT API, or harmonic API changed.
- Added an independent direct-window BigInteger oracle and tests for accumulator capacity/carry/borrow/sign/count invariants, nearest-even conversion, analytical and randomized binary64 inputs, subnormal/exponent edges, long sequences, alignment/prefix behavior, residual overflow, exact work/memory boundaries, cancellation, elapsed-time checks, and all-or-nothing failures.
- Local Windows Release validation: complete solution build succeeded with 0 warnings and 0 errors; 340 tests passed (Core 34, SignalProcessing 283, Serialization.Json 23), 0 failed/0 skipped. The focused smoothing suite passed 67/67. All three Release NuGet packages packed successfully without reported warnings.
- Benchmarked all 15 requested N/window combinations with 3 warm-ups and 7 timed executions on the recorded Windows 11 Pro / Intel Core i7-1360P / .NET 10.0.15 host. Larger cases measured about 2.5–2.8 million outputs/s; at 100k–1M samples exact SMA was about 50x slower than the rolling-sum comparison and allocated about 32 MB per call at N=1M. Full measurements and limitations are in `docs/T4-NUMERICAL-SPEC.md`; no performance threshold is asserted.
- Local correctness evidence reports zero bitwise mismatches against the independent rational oracle across 3,000 deterministic mean cases, randomized full outputs, analytical/boundary fixtures, and selected windows from a 100,000-sample series. The capacity proof assumes `1 <= w <= N <= int.MaxValue` and remove-before-add updates. This finite validation is not exhaustive; independent numerical and implementation review is still required.
- GitHub Actions run [29](https://github.com/MarbleTree/TensorSpace/actions/runs/45565959256) passed against the exact implementation commit [`6f816be0af597a5791940944530fed6dc37590dd`](https://github.com/MarbleTree/TensorSpace/commit/6f816be0af597a5791940944530fed6dc37590dd) on Windows and Linux: [Windows job](https://github.com/MarbleTree/TensorSpace/actions/runs/45565959256/job/139040689947) and [Linux job](https://github.com/MarbleTree/TensorSpace/actions/runs/45565959256/job/139040690429). Each Release build had 0 compiler warnings and 0 errors; each passed Core 34/34, SignalProcessing 283/283, and Serialization.Json 23/23 (340/340 total, 0 failed, 0 skipped); all three packages were created successfully without package warnings. Hosted action warnings were upstream: Node.js 20 deprecation on both runners and Node `punycode` DEP0040 on Linux. No project build/test warnings or errors occurred.
- T4.2 implementation and cross-platform validation are complete. Stop and request independent numerical and implementation review. Do not begin T4.3, FFT/harmonic integration, or additional smoothing algorithms until explicitly authorized.

## 2026-11-25 — T4.3 scientific integration and validation
- T4.2 implementation commit `6f816be0af597a5791940944530fed6dc37590dd` and validation commit `12d0c958359b50924331cdfdffb108e7b8a3a795` passed independent numerical and implementation review; T4.3 was authorized. T4.4 remains out of scope.
- Added public-API scientific integration tests for analytic constant/ramp/impulse/step behavior; full complex SMA response, positive/negative lobes and phase shift, nulls and even-window Nyquist cancellation; FFT output count/resolution and same-length endpoint-aligned coherent comparison; identity spectral equivalence; harmonic fit/reconstruction; local, original, and fractional coordinates; snapshot/JSON/evaluation; opt-in extrapolation; residual subtraction/alignment; and bitwise prefix invariance over ordinary, mixed-scale, subnormal, and signed-zero data.
- Added `samples/TensorSpace.Scientific.Smoothing.Consumer`, a deterministic baseline/trend/multitone example for identity, SMA-2, SMA-3, and SMA-5. It prints analytical response, spectral and harmonic diagnostics, residual characteristics, mapping, and model evaluation, and serializes/restores an SMA-5 model. Updated sample and SignalProcessing READMEs and T4 architecture/contracts/numerical/implementation/test plans, applicable ADRs, roadmap, and this migration log.
- No production numerical implementation, accepted T0–T4.2 behavior, model schema, assembly, dependency, or package boundary changed. The SMA work formula/version 1 remains unchanged. Documented its logical-operation units, fixed-limb work, temporary/immutable allocation accounting, and the T4.4 review requirement for budget conservatism. Consumers continue to own smoothing configuration and coordinate offset beside persisted harmonic models.
- Local environment: Windows 11 `10.0.26300`, .NET SDK `11.0.100`, .NET runtime `10.0.15`; target framework remains .NET 10. Release build passed with 0 warnings/0 errors. Complete suite passed 365/365 (Core 34, SignalProcessing 307, Serialization.Json 24), 0 failed/0 skipped. The focused T4.3 cases passed (SignalProcessing 24, Serialization.Json 1). All three TensorSpace NuGet libraries packed successfully.
- Scientific example parameters: N=100, dt=0.5 seconds, baseline 1.25, trend 0.012/sample, components `(A,f,phase)=(1.4,0.04,0.31)`, `(0.65,0.18,-0.22)`, `(0.025,0.27,0.51)`. Across identity/SMA-2/3/5, maximum fitted amplitude error was `6.661338147750939e-16`, maximum relative amplitude error was `5.0968326394569154e-14`, maximum wrapped phase error was `6.755707104844078e-14` radians, and maximum reconstruction RMS was `3.240705123665367e-15`. SMA-5 produced 96 outputs, offset 4, local center 47.5, original-coordinate center 51.5, and delay 2 samples. A coherent N=256, SMA-5, output N=252, `f=7/252`, `dt=0.5` FFT comparison measured attenuation ratio `0.9698001495192461` versus analytical `|H|=0.9698001495192465` (absolute error `4.440892098500626e-16`; relative error `4.579182732341384e-16`). The example labels noncoherent nearest bins as leakage-affected, not pure-tone attenuation.
- Initial independent scientific review of implementation commit [`66a63f85e6e3f9dfa72b62b3c467a2c93604ab42`](https://github.com/MarbleTree/TensorSpace/commit/66a63f85e6e3f9dfa72b62b3c467a2c93604ab42) and validation/documentation commit [`6bd455c3619f15d0f665dbdc8f09206ce98925fb`](https://github.com/MarbleTree/TensorSpace/commit/6bd455c3619f15d0f665dbdc8f09206ce98925fb) was provisional pending CI. This pending state was later superseded: T4.3 was accepted before T4.4 after runs #31 and #34 passed on both platforms; see the T4.3 closure below.
- Local evidence remains: Windows 11 `10.0.26300`, SDK `11.0.100`, runtime `10.0.15`; Release build 0 warnings/errors; tests Core 34, SignalProcessing 307, Serialization.Json 24 (365 passed, 0 failed, 0 skipped); three packages packed; example executed. These local results do not substitute for hosted validation.
- Historical access limitation at initial closure: the workflow URL/job details were unavailable during this session; MCP parameter-header errors and unauthenticated GitHub REST/web 404s prevented verification at that time. This is not the current CI status. Subsequent independent verification established runs #31 and #34 passed; T4.3 was finally accepted before T4.4.
- Nonblocking findings from the provisional review—direct FFT fixtures, common-coordinate harmonic comparison, residual `1-H(f)` assertions, and fixture-specific tolerances—were resolved in T4.4, as were the separately recorded exact-bit, benchmark, resource, and external-consumer backlog items.
- T4.3 final closure evidence: original implementation run [#31](https://github.com/MarbleTree/TensorSpace/actions/runs/45651559396) and corrected baseline run [#34](https://github.com/MarbleTree/TensorSpace/actions/runs/45658459823) passed 365/365 tests and packed all three libraries on Windows and Linux. Run [#33](https://github.com/MarbleTree/TensorSpace/actions/runs/45654810950) exposed the cancellation-test race; deterministic correction commit `9973d4b4531e60ead1ff0cf90146aa6c72829920` was verified by #34. Run #34 Windows job [139361449639](https://github.com/MarbleTree/TensorSpace/actions/runs/45658459823/job/139361449639), Linux job [139361449055](https://github.com/MarbleTree/TensorSpace/actions/runs/45658459823/job/139361449055). T4.3 was accepted before T4.4 began.

## 2026-11-25 — Deterministic harmonic-fit cancellation test
- Confirmed Windows Actions failure [run 45654810950](https://github.com/MarbleTree/TensorSpace/actions/runs/45654810950) on commit `cc4ef643145b74cd85321b2ebed04bf29341e482`, test `HarmonicRegressorTests.Fit_ObservesCancellationDuringSampleProcessing`. The old test ran fitting on `Task.Run`, signaled a `ManualResetEventSlim`, waited 5 ms, then cancelled. On a fast runner the fit could complete before the delay elapsed, so the cancellation assertion depended on scheduling and wall-clock speed; this was a test race, not a production cancellation defect.
- Replaced the async/delay test with a synchronous deterministic phase callback using the existing internal `HarmonicRegressor(Func<string, TimeSpan>)` constructor. On the fifth `"design-matrix construction"` checkpoint, the callback cancels the token and returns `TimeSpan.Zero`. Four design rows have already been processed, so failure occurs after fit work starts and is asserted as `HarmonicFitErrorCodes.CancellationRequested` during the selected phase. The fitting implementation is unchanged. Existing preflight and reconstruction/result-construction cancellation tests remain.
- Local Release validation: focused cancellation test passed once, then 20 consecutive repetitions passed (21 total focused passes). Full solution Release build succeeded with 0 warnings/0 errors. Complete suite passed Core 34/34, SignalProcessing 307/307, Serialization.Json 24/24 (365/365 total; 0 failed/0 skipped). All three 1.0.0 NuGet packages packed successfully with 0 pack warnings/errors.
- At the time this cancellation-fix entry was written, hosted validation was not yet retrieved. That historical status was superseded by corrected baseline run #34, which passed both platforms and 365 tests; the Windows/Linux job links are recorded in the T4.3 closure entry above.
- T4.4 had not begun at this point; later explicit authorization and final acceptance are recorded below.

## 2026-11-25 — T4.4 final hardening and local validation
- T4.3 was accepted before T4.4 began, based on runs #31 and #34. T4.4 was explicitly authorized. Implementation is commit `773ff39887e247f94915abdf11aeaa1e844a48ed`; this separate entry records local validation evidence.
- T4.4 local validation documentation/evidence commit: `ef205ae5b4c9505065c8f8aaf66a4090a04b36ed`. This follow-up documentation update records that exact validation commit alongside the implementation SHA.
- Added 20 literal independently derived binary64 expected-bit means and separate fixed-limb carry/borrow and rolling sign-transition cases, preserving the existing BigInteger oracle and randomized suite. Added public coherent FFT comparisons for SMA-2/3/5, negative response lobes and a spectral null; common-original-coordinate original/smoothed harmonic comparisons; and automated residual amplitude/phase checks against `1-H(f)`. Fixture-specific parameters, expected/measured values, errors, tolerance definitions, and null exclusions are documented in `docs/T4-NUMERICAL-SPEC.md`. No production numerical code or public contract changed.
- Added a standalone deterministic Release benchmark harness and an external package-consumer PowerShell script. The CI workflow now runs the scientific example and a .NET 10 package-only consumer on Windows/Linux. The consumer checks package IDs/versions, `net10.0` target, README inclusion, exact dependency sets/direction, no finance/domain dependencies, isolated restore, compilation/runtime, and representative public APIs/failure behavior. No production dependency or assembly was added.
- Local Release validation on Windows 11 Pro `10.0.26300`, SDK `11.0.100`, runtime `.NET 10.0.15`: final full solution build passed with 0 warnings/errors; tests passed Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405 total, 0 failed/0 skipped). This is the 365-test regression baseline plus 40 new SignalProcessing tests. The scientific sample ran with coherent aligned FFT attenuation error `4.440892098500626e-16`; all three 1.0.0 NuGet packages packed; external package restore/build/run passed with 0 consumer compiler warnings/errors and expected `smoothing.window_exceeds_input` behavior. Package dependency sets were Core none, SignalProcessing -> Core + MathNet.Numerics, and Serialization.Json -> SignalProcessing.
- The benchmark ran the full input/window matrix on the recorded Intel Core i7-1360P, with ordinary-integer and mixed-scale finite signals, 3 warm-ups and 7 measured iterations, explicit `int.MaxValue` work / 128 MiB / five-minute budgets, and median time/throughput/allocation. The N=1,000,000 exact-SMA medians were 895.162–1,331.836 ms (ordinary) and 1,035.241–1,631.478 ms (mixed-scale), with allocations 31,969,384–32,001,320 bytes. They are 2.3–4.5x above the historical T4.2 sinusoid benchmark range; the changed input/harness and unisolated host/runtime variation prevent attributing the difference. No threshold or production performance change was introduced. Independent review approved retaining both version-1 resource formulas. Identity's 656-byte difference is cumulative measured allocation versus its estimate, not peak additional live memory; Identity v2 is deferred, not approved or implemented.
- One attempted rebuild while the final benchmark process still held its apphost failed with file-lock retries; after the benchmark exited, the complete Release build passed cleanly with 0 warnings/errors. No source defect was implicated.
- Historical access note: when the initial local evidence entry was written, run metadata for implementation commit `773ff39887e247f94915abdf11aeaa1e844a48ed` could not be retrieved because MCP calls failed parameter-header validation and unauthenticated REST returned 404. This was superseded by independent verification of run [#35](https://github.com/MarbleTree/TensorSpace/actions/runs/45663416279): Windows job [139379036286](https://github.com/MarbleTree/TensorSpace/actions/runs/45663416279/job/139379036286) and Linux job [139379035687](https://github.com/MarbleTree/TensorSpace/actions/runs/45663416279/job/139379035687) passed restore/Release build, 405 tests, package builds, the scientific consumer, and external package consumer, with zero compiler warnings/errors. Runs #36 and #37 also concluded successfully. T4.3 is accepted from #31/#34; no historical unknown status remains current.

## 2026-11-25 — T4.4 final review corrections
- Independent final review accepted the T4.4 numerical hardening, scientific integration, benchmark infrastructure, resource review, architecture, and package consumer for implementation `773ff39887e247f94915abdf11aeaa1e844a48ed`, validation `ef205ae5b4c9505065c8f8aaf66a4090a04b36ed`, and evidence identification `4b38d92c1415f929c1d4cd8a141ce404ff0eaaa2`. Runs #35, #36, and #37 report successful hosted conclusions; #35's exact Windows/Linux jobs and 405-test/package/consumer results are documented above. T4.3 was accepted before T4.4 from runs #31 and #34; #33 was the cancellation-test race, fixed in `9973d4b4531e60ead1ff0cf90146aa6c72829920` and passed by #34. Earlier access-limit notes are historical observations, not current statuses.
- Applied the reviewed test correction: SMA-3's negative-lobe assertion now selects bin 130, while the independent spectral-null fixture remains at bin 100. Analytical tolerances and production numerical code are unchanged.
- Strengthened package metadata checks to assert exact dependency ID/version requirements (Core none; SignalProcessing -> Core `1.0.0` and MathNet.Numerics `5.0.0`; Serialization.Json -> SignalProcessing `1.0.0`). The isolated package cache, local feed, package-only consumer, target/README checks, and dependency direction remain intact; the updated script passed locally.
- Reviewed current first-party action releases and GitHub's Node 20 removal notice. Upgraded `actions/checkout` to v7 and `actions/setup-dotnet` to v6, which use Node 24; both actions passed on Windows/Linux in runs #38 and #39, and the previous Node deprecation warnings were absent. Sources: [checkout releases](https://github.com/actions/checkout/releases), [setup-dotnet releases](https://github.com/actions/setup-dotnet/releases), [GitHub Node 20 removal notice](https://github.blog/changelog/2026-09-23-node-20-is-no-longer-available-in-github-actions/).
- The independent resource review approved retaining all version-1 work and memory estimates. The proposed Identity memory estimate v2 (`16*N+2048`) is deferred. The measured 656-byte difference is cumulative per-call allocation, not peak additional live memory; no production budget formula or version changed. A matched T4.2 sinusoid benchmark comparison is recorded as optional future work, not a release gate.
- Correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` was pushed. Local validation on Windows used SDK `11.0.100` and runtime `.NET 10.0.15`: Release build passed with 0 warnings/errors; tests passed Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405, 0 failed/0 skipped); scientific consumer ran; all three NuGet packages packed; and the external consumer restored, built with 0 warnings/errors, and ran all cases. Benchmark results and fixtures remain as recorded above.
- Historical session status only: hosted Windows/Linux results for `17dc22a2a97c8c64bc5a726d143693c757f4fe85` were unavailable in that session. This was superseded by independent verification of run #38 and is not current status.

## 2026-11-25 — Final T4 acceptance
- Independent final review accepted T4.4 and closed the entire T4 milestone. All findings F1–F5 are resolved or formally deferred; no blocking findings remain. T0–T4 are accepted and complete, and T4 is accepted for downstream integration and research use by Aetherion. No T5 implementation, package publishing, or release tag is included or authorized.
- Correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed independently verified hosted run [#38](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771): Windows job [139388856092](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771/job/139388856092), Linux job [139388856705](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771/job/139388856705). Documentation commit `8116a6004dc60425ae69b4043ba71c0fb40afabc` passed run [#39](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918): Windows job [139390037344](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918/job/139390037344), Linux job [139390037925](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918/job/139390037925).
- All four hosted jobs passed restore and Release build; Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405 total, zero failures or skips); all three NuGet packages; scientific smoothing consumer; and isolated external NuGet consumer with dependency ID/version validation. Compiler warnings/errors were zero. checkout v7 and setup-dotnet v6 passed on both platforms, and prior Node.js deprecation warnings were absent.
- Final decisions: retain all version-1 work/memory estimates; defer Identity memory estimate v2; keep a matched comparison with the historical T4.2 benchmark optional. No blocking findings remain. Earlier access-limit records in this log are historical observations superseded by the hosted run evidence above.

## 2026-11-25 — T5.0 descriptive numerical analysis design
- Design baseline SHA: `2eef2cf3e4fc28171915c58e4dd97f1a4fb03cdb` (clean worktree at start). Reviewed the current TensorSpace and Aetherion README/architecture/roadmap/migration material; T0–T4 numerical contracts/specifications and ADRs; Core immutable data, execution, result and descriptor types; preprocessing, spectral, harmonic/model and smoothing APIs; tests, T4 scientific consumer, benchmark and external NuGet consumer validation. Aetherion product vision and research protocol documents are present and were reviewed; TensorSpace remains domain-neutral.
- Added T5.0 architecture, analysis contracts, numerical specification, implementation plan, test plan and six proposed ADRs. Updated shared architecture, roadmap and this migration log. The proposal uses the existing SignalProcessing assembly/namespaces; evaluates initial stats, causal differences, global/trailing trends, observed turning points, and descriptions over existing spectral/harmonic/residual outputs; defines units, finite-input/failure behavior, metric availability, numerical risks, coordinates, causality, resource estimates and validation gates. Exact open decisions are listed for independent review.
- No production algorithms, source APIs, package references/dependencies, T0–T4 behavior, T4 version-1 resource formulas, tests, or package schemas were changed. T5.1 is explicitly blocked pending independent design approval. No package publish or release tag is authorized.
- Validation on the design worktree: `git diff --check` passed; `dotnet build TensorSpace\TensorSpace.slnx -c Release` succeeded with 0 warnings/errors; `dotnet test TensorSpace\TensorSpace.slnx -c Release --no-build` passed Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405 total, 0 failed/skipped). The deterministic scientific smoothing consumer ran successfully; all three packages packed as net10.0 with the unchanged dependency sets; the isolated package-only external consumer restored, built with 0 warnings/errors, and passed its API/failure checks. No T5 code was built or tested because no T5 implementation was added.
- Hosted validation is outside this local validation record and will be reported in the completion report for the pushed T5.0 design commit. The accepted T4.4 hosted baseline remains documented above (Windows/Linux, 405 tests, packages and both consumers). No other validation limitation was encountered.

## 2026-11-25 — T5.0 independent-review refinements
- Refinement baseline: design commit `118afe5aea6bff07075acac08679fbd28437e423`; accepted T0–T4 repository baseline remains `2eef2cf3e4fc28171915c58e4dd97f1a4fb03cdb`. Incorporated all eight independent-review findings in the five T5 design documents, six T5 ADRs, shared architecture, roadmap, README and this log. No production source, tests, package references, dependencies, public APIs, or T0–T4 contracts/resource formulas changed.
- **Finding 1 — statistics arithmetic:** fixed mean to exact binary64 accumulation and correctly rounded conversion; selected exact-rational central numerator `C=NQ-S^2`, exact-mean MAD, and direct scaled RMS/standard-deviation conversions. Evaluated extracting T4's accumulator/converter internally with strict preservation gates. Added the mandatory rounded-mean fixture and independent rational-oracle requirements.
- **Finding 2 — metric selection:** specified immutable statistics selection options, default `All`, metadata-only `None`, and the immutable `AnalysisMetric` states `Available`, `MathematicallyUndefined`, and `NotRequested`. Only selected metrics are evaluated; undefined selected metrics do not invalidate neighboring results; requested defined overflow remains operation-level failure. Resource estimates depend on selected workspaces/passes.
- **Finding 3 — underflow:** documented nearest/ties-to-even conversion, permitted correctly rounded signed zero, nonnegative `+0` conventions, final finite-range overflow failure, and `analysis.nonzero_underflow` only when exact state proves a nonzero result rounded to zero. Avoidable intermediate underflow remains a defect.
- **Finding 4 — differences:** retained four separately named backward raw/divided operations and fixed exact short-combination arithmetic, direct quotient conversion without representable raw numerator requirements, signed-zero outcomes, alignment and availability. Added `[2^1023, 2^-1074, -2^1023] -> -2^-1073` as a mandatory fixture.
- **Finding 5 — trends:** verified existing T2 empty-frequency/trend fit (`p=2`, minimum N=2, centered coordinates, constant inputs accepted) and selected it for global and trailing OLS; retained T1 detrending as an independent cross-check. Direction classification is deferred. Specified scaled R-squared, constant-series unavailability, negative-value warning/no silent clamp, complete rolling resource accounting, and a shared cancellation token/remaining time budget.
- **Finding 6 — turning points:** fixed exact-equality plateaus, lower-middle representative/full bounds, strict confirmation/availability coordinates, exclusion of unconfirmed endpoints, and original representative-value bit preservation for mixed signed-zero plateaus. Thresholds, prominence, separation and prediction remain excluded.
- **Finding 7 — spectral/residual descriptions:** fixed T1 one-sided PSD and window-energy-normalized mean-square terminology, explicit caller value units, scaled reductions, bin-center band bounds, exact theoretical Nyquist distinct from odd-length final center, lower-bin tie-breaking, empty-band/zero-total availability, and metric selection. Fit R-squared remains excluded absent source identity; harmonic energy additivity and residual-noise claims remain disallowed.
- **Finding 8 — contracts/resources:** completed T5.1 API/state/error/unit/signed-zero/underflow proposals; documented existing `AlgorithmCapability` values and reused APIs, selection-dependent versioned resources, cancellation/time checkpoints, and later-milestone review gates. Serial T5.1–T5.6 order and existing three-package dependency graph remain unchanged.
- Local refinement validation: `git diff --check` passed. `dotnet build TensorSpace\TensorSpace.slnx -c Release` succeeded with 0 warnings and 0 errors. `dotnet test TensorSpace\TensorSpace.slnx -c Release --no-build` passed Core 34/34, SignalProcessing 347/347 and Serialization.Json 24/24 (405/405 total; 0 failed, 0 skipped). The Visual Studio `run_build` adapter could not identify the solution and then returned generated-target `MSB4057` errors; the direct .NET 10 solution Release build above completed successfully and is the authoritative build result. Scientific-consumer/package/external-consumer validation was not rerun because this refinement changes documentation only; prior accepted T0–T4 validation remains recorded above.
- Hosted validation passed for refined commit `1500d7fd6e57b6c206712d95aad6399f866741f2` in GitHub Actions run [#42](https://github.com/MarbleTree/TensorSpace/actions/runs/45694859328): Windows job [139489481941](https://github.com/MarbleTree/TensorSpace/actions/runs/45694859328/job/139489481941) and Linux job [139489482633](https://github.com/MarbleTree/TensorSpace/actions/runs/45694859328/job/139489482633). Both completed Release restore/build, Core 34/34, SignalProcessing 347/347 and Serialization.Json 24/24 (405/405; zero failures/skips), all three package builds, the scientific smoothing consumer, and the isolated external NuGet consumer. The external consumer verified net10.0 package targets, unchanged dependencies, package-only restore/build/run, and expected failure behavior. T5.1 remains unauthorized pending final independent T5.0 approval.

## 2026-11-25 — T5.1 descriptive statistics implementation (local; hosted verification pending)
- Implementation baseline SHA: `e8a27b5fa5881a6b7fe4c1b3d56c385790c5ca33` (the separately committed T4 accumulator extraction). This working implementation adds selection-aware immutable statistics results and diagnostics, stable errors/reasons/warnings, fixed-width exact rational statistics and square-root rounding, deterministic cancellation/time checkpoints, and 37 new SignalProcessing tests, including independent reference and resource-estimator coverage. T5.2 and later have not begun. No new production package or dependency was added.
- T5.0 acceptance and all eight independent design-review refinements remain recorded above and in the roadmap, five T5 design documents, and six T5 ADRs. T4 extraction commit `e8a27b5` is separate and preserves the 347-test SignalProcessing baseline; no T4 arithmetic or resource formula was changed.
- Local Release validation after the approved memory change: `dotnet build TensorSpace\TensorSpace.slnx -c Release` succeeded with 0 warnings and 0 errors. Focused SignalProcessing tests passed 384/384; full `dotnet test TensorSpace\TensorSpace.slnx -c Release --no-build` passed Core 34/34, SignalProcessing 384/384, and Serialization.Json 24/24 (442/442 total; 0 failed, 0 skipped). The Visual Studio build adapter's `MSB4057` result was not used; direct .NET solution commands are authoritative. The scientific smoothing consumer passed. The isolated package-validation script packed all three net10.0 packages, verified package IDs and exact dependencies, then restored, built with 0 warnings/errors, and ran an external package-only consumer exercising T5.1 mean/RMS plus existing SMA/FFT/harmonic/JSON APIs. Hosted CI has not yet been run for this implementation.
- Preliminary reproducible benchmark: Windows 10.0.26300 x64, 16 logical processors, Intel Family 6 Model 186; .NET SDK/runtime 10.0.15; deterministic ordinary-scale and mixed-scale datasets, N=1,000,000; 3 warm-ups and 7 measured iterations, median reporting. Ordinary/mixed runtime ms and throughput in thousands of observations/sec: Mean 309/303 ms and 3.24/3.30 k/s; Mean+RMS 353/399 ms and 2.83/2.51 k/s; Variance+SD 349/288 ms and 2.87/3.47 k/s; MAD 653/677 ms and 1.53/1.48 k/s; All 812/790 ms and 1.23/1.27 k/s. Median allocated bytes per call, reported once per metric set: Mean 792; Mean+RMS 1,912; Variance+SD 3,032; MAD 1,944; All 3,624. Current estimates were respectively 1,328, 2,128, 3,200, 1,864, and 3,472 bytes. No arbitrary performance gate is asserted.
- The benchmark allocation counter is cumulative per-call allocation, not peak-live measurement. It exceeds the original unfinalized `512+8*L(mask)` proposal by 80 bytes for MAD and 152 bytes for All; that does not prove the former estimate was below peak-live memory. On 2026-11-25, independent review approved the conservative engineering estimate `1368+8*L(mask)` as T5.1 memory estimate version 1, replacing the original proposal; no v2 is required. The fixed allowance's 856-byte increase accounts for up to 664 bytes of observed non-limb managed allocations, 544 bytes for the exact accumulator's maximum simultaneous 34-limb stack term/difference, and 160 bytes reserved for warning diagnostics. It is not a guaranteed process-wide cap or proven universal upper bound. Exact estimator values, selected buffer reuse, public whole-MiB budget tests, and source inventory are documented in the T5 specification/contracts. The existing Core budget API/granularity and T0–T4 resource formulas remain unchanged.
- The approval-amendment benchmark rerun used Windows 11 Pro 10.0.26300 x64, 16 logical processors, Intel Core i7-1360P (Family 6 Model 186), SDK 11.0.100/runtime 10.0.15; deterministic N=1,000,000 ordinary/mixed-scale signals; 3 warm-ups and 7 measured iterations. Estimated/measured cumulative bytes were Mean 2,184/792, Mean+RMS 2,984/1,912, Variance+SD 4,056/3,032, MAD 2,720/1,944, All 4,328/3,624. Ordinary/mixed median ms were 81.199/81.800, 87.314/90.043, 87.144/89.806, 183.830/197.239, and 208.157/221.962 respectively. The harness reports selection, estimated bytes, cumulative allocation, throughput, work and time. Cumulative allocation remains distinct from estimated operation-owned memory and peak-live memory; no threshold is asserted.
- Worktree changes are not committed or pushed. No implementation SHA, GitHub Actions run/job IDs, hosted test/package outcomes, or hosted warnings are claimed. Next gate: rerun package validation on the final implementation, commit/push, then verify hosted Windows/Linux CI for the exact implementation SHA. Stop after T5.1 and request independent implementation review; do not begin T5.2.

## Log template
Date / milestone / commit / change / tests / deviations / decisions / next steps.
