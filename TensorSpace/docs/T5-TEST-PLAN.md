# T5 Descriptive Analysis — Scientific Test Plan

**Status:** Proposed validation plan only; no T5 production algorithm or test implementation exists. Independent T5.0 approval is required before T5.1.

## Decision status

- **Accepted existing contracts:** the 405-test T0–T4 regression baseline, current Core/SignalProcessing/Serialization.Json package references, .NET 10, T1–T4 units/coordinate/failure semantics, and Windows/Linux CI requirements.
- **Proposed:** analytical fixtures, independent oracles, tolerances, causal checks, resource boundaries and release gates below are test requirements for approved T5 behavior.
- **Alternatives considered:** production-as-oracle, broad shared tolerances, sleep-based cancellation, cross-platform bitwise guarantees and unmeasured speed thresholds are rejected; use independent analytical/rational expectations and deterministic checkpoints.
- **Unresolved:** implementation-specific variance error bounds, accumulator strategy, exact budget constants, stable error codes and API type shapes await independent T5.0/T5.x approval.
- **Deferred:** validation for quantiles, irregular timestamps, forward/central methods, prominence/adaptive peaks, entropy/autocorrelation and forecast evaluation is outside T5.1–T5.6 unless separately approved.

## Oracle principles and tolerances

- Derive expected results from exact integer/rational arithmetic, symbolic finite-difference identities, analytical least-squares equations, and Parseval identities independently of production code. Do not copy production accumulators or use them as their own oracle.
- State expected values, units, coordinate, availability point, and fixture-specific absolute/relative/ULP tolerance before implementation. Near-zero, subnormal and signed-zero assertions use exact bits or ULP criteria rather than relative error with a zero denominator.
- Separate mathematical truncation error (sampling/stencil), input-double quantization, and arithmetic rounding error. Do not hide one inside a single broad tolerance.
- Every failure test asserts stable code, no result publication, and no fabricated output. Every success test asserts finite values, immutable ownership and deterministic metadata.

## Deterministic analytical fixtures

Use deterministic hand-built fixtures for each applicable family:

| Fixture | Independent expectation / purpose |
|---|---|
| Constant and signed-zero series | Mean/extrema/variance/RMS/MAD/net change; zero trend and undefined R-squared; turning-point flatness; finite-difference zeros and sign conventions. |
| Linear ramp | Constant first raw/divided differences, zero second difference in exact arithmetic, known endpoint/global slope, expected coordinate centers. |
| Quadratic sequence | Constant second raw difference and known divided second derivative; first-difference slope varies linearly at its midpoint. |
| Bin-centered sampled sinusoid | Difference amplitude/phase responses and derivative units; known spectral bin/PSD behavior; extrema location and delayed confirmation. |
| Multi-frequency / multi-scale sinusoid | Cross-component behavior, frequency-band sums, no assumption of additive harmonic component energies. |
| Step and impulse | Edge/boundary behavior, differences, trailing alignment, extrema/plateau confirmation and spectral leakage. |
| Strict maxima/minima and monotone records | Local extrema selection, endpoints excluded, chronology, no future turning-point prediction. |
| Flat maximum/minimum plateaus (odd/even length) | Exact equality, boundaries, lower-middle representative, confirmation at right neighbor, prefix behavior. |
| Mixed-scale values and cancellation | Stable means/central moments, exact accumulation strategy, representable result despite intermediate overflow. |
| Extreme finite binary64 values | `double.MaxValue`, opposite signs, adjacent representables, extreme difference/range/variance/RMS cases, unrepresentable result failures. |
| Subnormal and normal-boundary values | Mean/MAD/variance/difference underflow policies, scaled arithmetic and exact unit propagation. |
| Signed zeros | Min/max tie rules, exact-zero mean/range/variance/MAD, identity and mapping semantics. |
| Minimum-length records | N=1/2/3 requirements, unavailable sample variance, no padding, exact output counts. |

## Statistics correctness and numerical hardening

- Compare count/min/max/range/net change to exact finite lists; assert specified signed-zero tie behavior.
- Derive mean with exact rational binary64 decomposition and correctly rounded division; test cases where naive sum overflows, large terms cancel before a retained small term, and mixed magnitudes.
- Derive population/sample centered variance as exact rational references for short fixtures; derive standard deviations/RMS/MAD at higher precision or ULP-controlled rational square-root bounds. Include near-constant large-offset input to catch raw-moment subtraction.
- Test each N boundary, constant signal, zero, extreme finite, subnormal, mixed-scale, cancellation, and representable-final/unrepresentable-intermediate case.
- Assert sample variance and standard deviation are explicitly unavailable at N=1; population fields remain available. No NaN/infinity sentinel.
- Test range/net change/variance/RMS mathematically outside finite range fail deterministically; distinguish those from a finite result with an avoidable overflowing naive intermediate.

## Differential tests

- First raw/divided difference: constant, positive/negative ramp, irregular magnitude trend, known sinusoid and minimum N=2.
- Second raw/divided difference: ramp zero, quadratic constant, sinusoid response and minimum N=3.
- Validate `N-1`/`N-2` counts, no padding, sample interval and value unit, quotient units, local endpoint map, mathematical evaluation location, availability coordinate and output axis.
- Use representable expected results where an unscaled difference, `2*x`, `h*h`, or intermediate quotient would overflow; assert scaled implementation result or explicit failure if final is not representable.
- Test tiny nonzero results, underflow, cancellation, large opposite-signed samples, and arithmetic extremes independently from finite-difference truncation tolerances.
- Verify exact analytical sinusoid transfer magnitude/phase and high-frequency amplification; do not call the estimate an exact derivative. Compare T4-smoothed-then-differenced outputs to the product of the SMA and difference transfer functions only under a matching deterministic sampled fixture.

## Trend and residual tests

- Compare global intercept/slope/residual to independently derived centered OLS; call existing T2 `HarmonicRegressor.Fit` with no frequencies and trend enabled, and cross-check slope/residual against T1 `SignalPreprocessor.DetrendLinear`; assert no independent regression implementation exists.
- Test linear ramp, constant, quadratic, mixed-scale line, large offset, non-unit `h`, endpoint slope versus OLS slope, slope/sample versus value-unit per interval, R-squared and residual RMS.
- Constant total sum-of-squares returns explicit unavailable R-squared; test exact-fit and noisy deterministic cases without treating goodness-of-fit as forecast reliability.
- For trailing trends, check every complete-window endpoint/center mapping, output count, direct fit oracle, append/change-future prefix invariance, window-size boundaries, and combined SMA offset.
- Validate aggregate work/memory preflight for all windows, before output allocation; reject budget below estimate and accept equality. Include estimate saturation and assert no partial results.

## Causality and coordinates

Use an explicit original sequence, an appended sequence, and a sequence with only future values changed. Compare only outputs already available at the same observation boundary:

- Global statistics and whole-record trends/spectra are allowed to change when input grows; any pointwise operation introduced by a separately approved scope must state its own dependency and prefix rule.
- Trailing difference/trend outputs are bitwise invariant where algorithm arithmetic is deterministic for the unchanged prefix.
- Turning points are compared only when their confirmation/availability coordinate is no later than the prefix endpoint; location alone is insufficient.
- SMA-2 -> d1: combined original endpoint offset 2; evaluation coordinate half-sample offset explicit.
- SMA-5 -> d2: combined endpoint offset 6; evaluation coordinate offset 5.
- SMA -> rolling trend: add the SMA and trend endpoint offsets; center and availability differ.
- SMA -> confirmed extrema: map event location, plateau bounds, confirmation and availability independently.
- Harmonic reconstruction/residual remain transformed-local; consumer retains SMA mapping. No T2/T3 snapshot claims original coordinates.

## Spectral/harmonic/residual tests

- Compute an independent DFT/Parseval reference for selected small deterministic arrays using direct high-precision sums in test code, not MathNet production calls.
- Verify one-sided PSD integral reproduces `sum((x*w)^2)/sum(w^2)` including DC, even-N Nyquist, odd-N highest bin, and interior factor of two. Assert it is normalized mean-square, not physical sum energy.
- Test rectangular and taper windows, non-unit sample interval units, band lower-inclusive/upper-exclusive/final-endpoint inclusion, overlapping bands, bin-center convention, frequency tie order and no interpolation.
- Verify zero spectrum availability for total, relative shares, centroid, dominant bin and period; DC period unavailable; no division-by-zero NaN.
- Confirm spectral leakage, short-record resolution and window effects are reported as limitations, not automatically corrected.
- Harmonic tests preserve T2 coefficients/fit diagnostics and demonstrate that component amplitude squares need not add to record energy. Residual mean/variance agree with T5.1; RMS agrees with existing T2 result; residual values are not automatically termed noise.
- Do not add a fit R-squared test/API until matching original-series identity and coordinate contract are resolved.

## Execution, immutability and integration

- Every family: finite-only policy even under `AllowMissing`/`AllowInfinity`; timestamped rejection on spacing-dependent operations; uniform statistics accepted; stable invalid-axis/minimum-count/numerical errors.
- Cancellation before processing and deterministic mid-loop cancellation at a test checkpoint; no `Thread.Sleep` or wall-clock race. Wall-clock tests inject/use deterministic elapsed-time seams consistent with existing internal test patterns, not sleeps.
- Work/memory exact-boundary, over-budget, saturated estimate, and all-or-nothing publication. Time checkpoints at phase/sample boundaries; document non-interruptible allocation/underlying calls.
- Repeated calls deterministic within documented runtime/provider; immutable results do not expose mutable input/work buffers; no changes to input series or T4 formula/API.
- Public API integration tests compose T4 SMA, T5 analysis, T1 spectrum, T2 fit/residual and T3 local evaluator only where semantics are valid. Include units and mapping at each boundary.

## Regression and delivery gates

- Preserve the accepted 405 baseline tests: Core 34, SignalProcessing 347, Serialization.Json 24 (per current T4.4 record); run all existing plus new tests in Release.
- Release build/tests with warnings as errors on hosted Windows and Linux; no claim of hosted results until actual workflow evidence exists.
- Scientific public API example for statistics/differences/trends/extrema/spectrum/residuals; deterministic synthetic data only and no domain/forecast interpretation.
- Package all existing three production packages and run the isolated external NuGet consumer; assert `net10.0`, package IDs/versions and exact unchanged dependency IDs/versions (Core none; SignalProcessing -> Core + MathNet.Numerics 5.0.0; Serialization.Json -> SignalProcessing).
- Reproducible benchmarks only after correctness, with runtime, hardware, input sizes, warm-up/repetitions, throughput/allocation and independent correctness validation. No arbitrary latency/throughput bar before representative measurements exist.

## Deferred test domains

Robust quantile estimators, irregular timestamp calculus, central/future-looking stencils, adaptive/prominence turning points, entropy/autocorrelation, advanced residual independence/whiteness claims and forecast evaluation are outside T5.1–T5.6 unless separately designed and approved.
