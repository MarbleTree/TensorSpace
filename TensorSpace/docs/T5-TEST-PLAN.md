# T5 Descriptive Analysis — Scientific Test Plan

**Status:** T5.0–T5.4 are accepted and closed. T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb` passed external independent review and exact-SHA hosted Windows/Ubuntu run #55: Core 34/34, SignalProcessing 476/476, Serialization.Json 24/24 (534/534 per platform), zero failures/skips and zero build warnings/errors. This preserves the accepted 517-test T5.3 baseline. T5.5 is authorized from `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`; independent approval of its F11, numerical-reduction and resource proposals remains pending.

## Decision status

- **Accepted existing contracts:** the 405-test T0–T4 regression baseline, 37 new T5.1 SignalProcessing tests, current Core/SignalProcessing/Serialization.Json package references, .NET 10, T1–T4 units/coordinate/failure semantics, and Windows/Linux CI requirements.
- **Review decisions incorporated:** exact/rational statistics, selection-dependent availability and budgets, correctly rounded underflow, exact difference combinations, slope-only trends, signed-zero plateau values, and odd/even spectrum-band behavior are mandatory test contracts.
- **Alternatives considered:** production-as-oracle, broad shared tolerances, sleep-based cancellation, cross-platform bitwise guarantees and unmeasured speed thresholds are rejected; use independent analytical/rational expectations and deterministic checkpoints.
- **Remaining gates:** none for T5.0–T5.4; external review, approved v1 resource estimates and exact-SHA hosted validation passed. F3 and F16–F20 are resolved. T5.5 is authorized and being validated; independent approval remains required for F11, the exact conversion/capacity proof, and source-inventoried work/memory formulas. F4, F12–F15, and F21–F24 retain their assigned future gates; F25 is resolved through documentation. T5.6 has not begun.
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
| Rounded-mean versus exact-center pair `[9007199254740992, 9007199254740994]` | Exact mean `9007199254740993`, binary64 mean bits for `9007199254740992`, population/sample variance `1`/`2`, standard deviation `1`/`sqrt(2)`; rejects centering on rounded mean. |
| F9: `[0, 2^-1074]` | Population variance rounds to `+0`; RMS rounds to the least positive subnormal; population standard deviation is exactly half a subnormal and ties to `+0`; sample standard deviation rounds to the least positive subnormal. Each output is compared to its independent exact rational definition. |
| F10: default `AnalysisMetric` | Zero-initialized metric is `NotRequested` with `analysis.metric_not_requested`; unavailable `Value` throws and `TryGetValue` returns false; public callers cannot construct an inconsistent state. |
| Cancellation-preserving second difference `[2^1023, 2^-1074, -2^1023]` | Exact second difference `-2^-1073`; exact output bits prove the subnormal middle term survives cancellation. |
| Extreme finite binary64 values | `double.MaxValue`, opposite signs, adjacent representables, extreme difference/range/variance/RMS cases, unrepresentable result failures. |
| Subnormal and normal-boundary values | Mean/MAD/variance/difference underflow policies, scaled arithmetic and exact unit propagation. |
| Signed zeros | Min/max tie rules, exact-zero mean/range/variance/MAD, identity and mapping semantics. |
| Minimum-length records | N=1/2/3 requirements, unavailable sample variance, no padding, exact output counts. |

## Statistics correctness and numerical hardening

- Compare count/min/max/range/net change to exact finite lists; assert specified signed-zero tie behavior.
- Derive mean with exact rational binary64 decomposition and correctly rounded division; test cases where naive sum overflows, large terms cancel before a retained small term, and mixed magnitudes.
- Derive the mean by independent exact rational decomposition and nearest/ties-to-even conversion. For every short variance fixture, independently calculate `C=N*sum(u^2)-sum(u)^2` from rational/integer arithmetic; test the mandatory rounded-mean pair exactly. Derive standard deviation/RMS with independent rational square-root bounds and MAD about the exact rational mean.
- Exercise production rational and square-root converters against BigInteger references for deterministic random finite binary64 bit patterns, exact halfway and adjacent-near-halfway cases, even/odd significand ties, subnormal/normal transition, significand carry, maximum finite, overflow threshold, and the representable square root of an unrepresentable squared quantity.
- Test each N boundary, constant signal, zero, extreme finite, subnormal, mixed-scale, cancellation, and representable-final/unrepresentable-intermediate case.
- Assert sample variance and standard deviation are explicitly unavailable at N=1; population fields remain available. No NaN/infinity sentinel.
- Test range/net change/variance/RMS mathematically outside finite range fail deterministically; distinguish these from finite results whose naive intermediates overflow. Correctly rounded nonzero underflow to signed zero succeeds; assert the underflow warning only where the independent exact oracle proves nonzero input-result state. Test an unrequested overflowing metric cannot fail a selected finite subset.
- Assert exact `AnalysisMetric` states/reasons: Available, MathematicallyUndefined, and NotRequested; no sentinel values. Verify default All and single-/multi-metric selections, metadata-only None, invalid mask bits, and selection-dependent work/memory estimates. F10 is a required regression.

## Differential tests

- First raw/divided difference: constant, positive/negative ramp, irregular magnitude trend, known sinusoid and minimum N=2.
- Second raw/divided difference: ramp zero, quadratic constant, sinusoid response and minimum N=3.
- Validate `N-1`/`N-2` counts, no padding, sample interval and value unit, quotient units, local endpoint map, mathematical evaluation location, availability coordinate and output axis.
- Use exact signed-integer-unit stencil oracles and the mandatory cancellation/subnormal second-difference fixture. Verify exact raw conversion and direct quotient conversion by exact binary64 `h^r` even when the raw numerator or `h^r` is not representable.
- Test tiny nonzero results, correctly rounded signed underflow, cancellation, large opposite-signed samples, and arithmetic extremes independently from finite-difference truncation tolerances.
- Verify exact analytical sinusoid transfer magnitude/phase and high-frequency amplification; do not call the estimate an exact derivative. Compare T4-smoothed-then-differenced outputs to the product of the SMA and difference transfer functions only under a matching deterministic sampled fixture.
- F3 focused helper tests cover supported operand lengths/capacity, aliasing, high-zero operands, shifts, carry/borrow, failure-state behavior and exact conversion bounds before the shared converter extension.
- The T5.2 independent reference decodes binary64 values and intervals to exact BigInteger units/rationals and compares correctly rounded result bits across deterministic random ordinary/mixed/exponent-extreme inputs for all four operations.
- Verify exact work estimate equality and adjacent rejection, fixed memory estimator values and maximum valid count, whole-MiB public budget boundaries, warning aggregation/count/index, deterministic cancellation/time seams, operation-level atomic overflow, concurrent calls, and all four prefix-invariance contracts.
- Verify identity/SMA-2/SMA-3/SMA-5 composition for first and second differences, local zero-based axes, endpoint/evaluation/availability offsets, value/interval units, algorithm identities, and the product of smoothing and difference sinusoid responses.

## Trend and residual tests

- Compare global intercept/slope/residual to independently derived centered OLS; call existing T2 `HarmonicRegressor.Fit` with no frequencies and trend enabled, and cross-check slope/residual against T1 `SignalPreprocessor.DetrendLinear`; assert no independent regression implementation exists.
- Test linear ramp, constant, quadratic, mixed-scale line, large offset, non-unit `h`, endpoint slope versus OLS slope, slope/sample versus value-unit per interval, R-squared and residual RMS.
- Verify T2 source contract before reuse: empty frequencies plus trend has `p=2`, requires `N>=2`, and constant observations are accepted; compare to T1 detrending independently.
- Constant exact centered sum-of-squares returns unavailable R-squared. Compute `1-SSE/SST` from scaled/exact norms; retain negative finite R-squared with the specified warning, reject impossible values above one, and never silently clamp.
- For trailing trends, check every complete-window endpoint/center mapping, output count, direct fit oracle, append/change-future prefix invariance, window-size boundaries, and combined SMA offset.
- Validate global work v1 as `T2WorkV2(N,2)+3N+4=29N+36`, including analyzer validation plus exact source/residual passes; retain trailing `N+O*(30w+34)`. Test work-budget equality and adjacent rejection.
- Validate approved aggregate memory estimates separately from the minimum whole-MiB outer budget required by nested T2 reservations. Test public rejection at 1 MiB, acceptance at the computed minimum, actionable minimum-budget diagnostics, and a T2 workspace crossing 1 MiB (nested reservation 2 MiB; outer minimum 3 MiB). Preflight before finite-input scans or operation allocations, round available nested bytes down, and do not change Core granularity.
- Verify identity/SMA-2/3/5 global and trailing trend integration; compose original endpoints as `j+m+w-2` and centers as `j+m-1+(w-1)/2`, separately from SMA group delay. Cover piecewise increasing, flat and decreasing local slopes without direction classification, odd/even windows, w=2, w=N and standalone T2 consistency for representative windows.
- Deterministically expire the outer wall clock in a later rolling window and during source/residual moment passes. Verify the same operation-level budget is not reset for nested fits, independent calls are safe concurrently, failure after completed windows publishes no partial result, and both final checkpoints run after complete typed-result and immutable-warning construction. No sleep-based tests.
- Verify exact BigInteger endpoint references and R-squared from actual T2 residuals; test otherwise-unreachable subnormal/overflow/norm cases at helper level, and document public T2-fit limitations rather than fabricating a successful public result.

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
- Verify selection states and that unrequested metrics do not trigger overflow. Exercise exact bands `0<=lo<hi<=N*df/2`, rejection outside theoretical Nyquist, even-N Nyquist/final center equality, odd-N theoretical Nyquist versus last returned center, final-center inclusion, empty-band zero, overlapping bands, and lower-inclusive/upper-exclusive boundaries.
- Verify zero spectrum states: total power is available `+0`; relative shares/centroid are undefined for zero total; dominant bin/frequency/period undefined when all bins are zero; DC period undefined; no division-by-zero NaN. Use independently scaled arithmetic oracles for PSD integration, ratios, and centroid.
- Confirm spectral leakage, short-record resolution and window effects are reported as limitations, not automatically corrected.
- Harmonic tests preserve T2 coefficients/fit diagnostics and demonstrate that component amplitude squares need not add to record energy. Residual mean/variance agree with T5.1; RMS agrees with existing T2 result; residual values are not automatically termed noise.
- Do not add a fit R-squared test/API until matching original-series identity and coordinate contract are resolved.

## Execution, immutability and integration

- Every family: finite-only policy even under `AllowMissing`/`AllowInfinity`; timestamped rejection on spacing-dependent operations; uniform statistics accepted; stable invalid-axis/minimum-count/numerical errors.
- Cancellation before processing and deterministic mid-loop cancellation at a test checkpoint; no `Thread.Sleep` or wall-clock race. Wall-clock tests inject/use deterministic elapsed-time seams consistent with existing internal test patterns, not sleeps. T4 smoothing cancellation callback order and T4 version-1 estimates remain unchanged after accumulator extraction.
- Work/memory exact-boundary, over-budget, saturated estimate, and all-or-nothing publication. Time checkpoints at phase/sample boundaries; document non-interruptible allocation/underlying calls.
- Repeated calls deterministic within documented runtime/provider; immutable results do not expose mutable input/work buffers; no changes to input series or T4 formula/API.
- Public API integration tests compose T4 SMA, T5 analysis, T1 spectrum, T2 fit/residual and T3 local evaluator only where semantics are valid. Include units and mapping at each boundary.

## T5.4 turning-point tests

- Assert literal strict maximum/minimum and alternating-series events; exact even/odd maximum plateaus, minimum plateaus, mixed plateaus and non-extremal ascending/descending runs; compare representative sample value bits.
- Cover monotone, constant positive/negative/zero, initial/terminal/entire-record plateaus, interior extrema adjacent to excluded endpoint plateaus, finite extremes/subnormals/adjacent representables, and timestamped/short/nonfinite inputs under permissive policies.
- Compare complete events to a deterministic seeded reference that enumerates representative candidates and independently expands equal-run boundaries. Check kind, representative, bounds, original value bits, confirmation and availability.
- Prefix-compare only events with confirmation no later than the prefix endpoint; test future extensions and modifications beyond an already confirmed event. Include strict, odd/even/long plateau, multi-event, and signed-zero cases.
- Compose identity/SMA-2/3/5 using immediate transformed observations, add the upstream `m-1` offset independently to all five event coordinates, and verify causal prefix consistency through smoothing/detection. Include ramp/constant/triangular, impulse, step and sampled sinusoid behavior without assuming smoothing improves detection.
- Verify exact `4*N-4` preflight work, `2*N+2*K` realized work, zero-event preflight, work equality/adjacent rejection, `int.MaxValue` estimator arithmetic without large series allocation, runtime-size memory arithmetic, and representable whole-MiB budget boundaries.
- Deterministically test pre-cancellation/expiration, cancellation during finite validation, a long plateau, after prior event construction, and final publication; elapsed-time expiration during scan/plateau/publication; and all-or-nothing immutable results plus concurrent output equality. No sleep-based tests.
- `LocalExtremaDetectorTests` contains the accepted literal/reference/prefix/resource/execution/concurrency/smoothing coverage. External review accepted the suite and exact-SHA run #55 passed 534/534 tests per platform. F24 records additional nonblocking causality/coordinate fixtures for T5.6.

## T5.5 spectral and residual tests

- Preserve the accepted 534-test baseline. Compare total/band integrals, ratios, centroid, dominant period and residual energy against test-only BigInteger rational references using the exact supplied binary64 PSD/frequency values; production fixed-width arithmetic is never its own oracle.
- Test T1's actual rounded frequency construction sequence and use independent exact dyadic fixtures for theoretical Nyquist below/above/equality, a returned final center above exact Nyquist, exact final-center equality, and the next representable upper bound. No epsilon/ULP tolerance is allowed; retain a note that the earlier strict upper-bound contract awaits independent F11 approval.
- Cover DC/interior/Nyquist one-sided PSD behavior, even/odd records, rectangular/tapered windows, returned-coordinate order/consistency, zero spectrum, zero total and zero-frequency states, ties to lower bin, empty/final/overlapping bands, and non-interpolated center inclusion.
- Assert exact positive underflow warnings, canonical positive zero and absence of warnings for exact empty-band zero. Exercise requested overflow versus dominant-only success, relative power in `[0,1]`, centroid range, validation failures, metadata-only `None`, and immutable band ownership.
- Verify residual finite-only behavior even under permissive Core policies, timestamped T5.1 statistics, direct RMS/statistics/energy definitions, energy overflow isolation, underflow, authoritative T2 RMS reuse without nested recomputation, preserved T2/T5.1 warnings and diagnostics, and nonorthogonal harmonic components.
- Exercise deterministic cancellation/time checkpoints, nested work/memory reservation, shared outer stopwatch/token, resource diagnostics, exact work/memory estimator formulas, runtime `SpectrumBandDescription` layout, all-or-nothing failures, and output immutability. Allocation probes report cumulative allocation only and must not be presented as peak-live evidence.

## Regression and delivery gates

- Preserve the accepted 534-test baseline: Core 34, SignalProcessing 476, Serialization.Json 24 (per T5.4 accepted run); run all existing plus new tests in Release.
- T5.1 adds 37 SignalProcessing tests; its accepted complete Release results are Core 34/34, SignalProcessing 384/384, Serialization.Json 24/24 (442 total, 0 failed/skipped). T5.2 adds 22 differential tests, and F3 adds eight focused helper tests (30 added over the 442-test T5.1 baseline). Hosted run #48 passed 472/472 on both platforms: Core 34/34, SignalProcessing 414/414, Serialization.Json 24/24; zero failures/skips. T4's exact-bit fixtures and T5.1 rational/square-root rounding tests remain in the passing regression suite.
- Internal estimator tests assert exact byte counts for metadata-only, every individual metric, representative combinations, MAD, All, N=1 undefined-only requests, and maximum valid counts. The code's bounded selection mask keeps memory calculation far below `long.MaxValue`; the exact maximum work estimate for `N=int.MaxValue` is asserted. Saturation is unreachable for valid T5.1 inputs (maximum work is `4*N+2`; maximum memory uses 370 limbs plus the fixed allowance), so tests verify maximum-input non-overflow rather than fabricate an impossible saturation input. Exact in-context memory equality or adjacent rejection cannot be tested through Core's whole-MiB budget because T5.1 estimates are all below 1 MiB. Public integration tests cover the representable 1 MiB acceptance and work-budget exact-equality/over-budget rejection. Do not alter Core granularity or claim byte-level public memory boundary coverage.
- The original estimate (`512+8*L(mask)`) and measured cumulative allocations (MAD 1,944 B; All 3,624 B) motivated independent approval of `1368+8*L(mask)` (MAD 2,720 B; All 4,328 B). The 856-byte fixed allowance increase is documented in the numerical specification. Cumulative allocations do not establish peak-live memory or prove a universal upper bound; no hard allocation threshold is introduced.
- Hosted run [#45](https://github.com/MarbleTree/TensorSpace/actions/runs/45704930114) passed on Windows and Linux for T5.1 implementation SHA `722603ec1e3bc02292d2186f0315fe8a255eb3ee`: Release build, Core 34, SignalProcessing 384, Serialization.Json 24 (442 total per platform; zero failures/skips), all three packages, and scientific/external consumers. T5.2 implementation SHA `8fe4880544f4173f80341fde1deee432a52a25e5` passed hosted run [#48](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673) on Ubuntu job [139627243991](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627243991) and Windows job [139627244164](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627244164), including Release build, the 472-test suite, all three packages, and both consumers. Run #49 for the validation-documentation commit concluded successfully; its individual job logs were not independently inspected.
- The T5.3 implementation SHA `f8b347d809277627c988d8dbdadaf8b0171a8e1c` passed hosted run [#51](https://github.com/MarbleTree/TensorSpace/actions/runs/45747229699): Windows job [139666119318](https://github.com/MarbleTree/TensorSpace/actions/runs/45747229699/job/139666119318) and Linux job [139666119487](https://github.com/MarbleTree/TensorSpace/actions/runs/45747229699/job/139666119487) completed successfully. Each passed Release build with zero warnings/errors, Core 34, SignalProcessing 445, Serialization.Json 24 (503 total; zero failures/skips), all three `net10.0` packages with the unchanged dependency graph, the scientific consumer, and the isolated external NuGet consumer. The F16-F20 refinement adds 14 SignalProcessing tests; local Release results are 517/517.
- Refinement commit `76646c00fa4ff68ca2d16427d164cea6375b4712` passed exact-SHA hosted run [#52](https://github.com/MarbleTree/TensorSpace/actions/runs/45748711980): Windows job [139671007008](https://github.com/MarbleTree/TensorSpace/actions/runs/45748711980/job/139671007008) and Ubuntu job [139671007165](https://github.com/MarbleTree/TensorSpace/actions/runs/45748711980/job/139671007165) both succeeded. The external reviewer inspected the actual job logs. Per platform: Release build, 0 build warnings/errors, Core 34/34, SignalProcessing 459/459, Serialization.Json 24/24 (517/517 total; 0 failed/skipped), all three `net10.0` version 1.0.0 packages, scientific smoothing consumer, and isolated external NuGet consumer. The external consumer build had 0 warnings/errors. T5.3 adds 45 tests over the accepted T5.2 baseline. Independent acceptance found no blocking findings.
- Scientific public API example for statistics/differences/trends/extrema/spectrum/residuals; deterministic synthetic data only and no domain/forecast interpretation.
- Package all existing three production packages and run the isolated external NuGet consumer; assert `net10.0`, package IDs/versions and exact unchanged dependency IDs/versions (Core none; SignalProcessing -> Core + MathNet.Numerics 5.0.0; Serialization.Json -> SignalProcessing).
- Reproducible benchmarks only after correctness, with runtime, hardware, input sizes, warm-up/repetitions, throughput/allocation and independent correctness validation. No arbitrary latency/throughput bar before representative measurements exist.

## Accepted review and T5.6 carry-forward

T5.2 and T5.3 are accepted and closed with no blocking numerical, architectural, resource-accounting or execution-contract findings. T5.2 independent acceptance and limitations are recorded above. The T5.3 external reviewer accepted implementation SHA `76646c00fa4ff68ca2d16427d164cea6375b4712` after inspecting exact-SHA Windows/Ubuntu run #52 logs; validation-documentation SHA is `b59d1e91dbd05b4b262eebe5ba88a55442689a64`. Both platforms passed 517/517 tests, package builds and both consumers. Run #53 for the validation-documentation commit completed successfully; the external reviewer verified its workflow conclusion, not the individual job logs. T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb` has since passed external independent review and exact-SHA run #55; the reviewer inspected both platform logs and accepted all 534 tests, packages and consumers with zero failures/skips or warnings/errors. Validation-documentation SHA `501816284b2d6a9d14ee3c515c6e73a63be3930e` passed run #56; only its successful workflow conclusion was independently verified. Development-stage review remains distinguished from external independent acceptance. T5.4 is accepted and closed. T5.5 is authorized from `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`; local design/build/tests do not constitute independent acceptance, and F11, exact-conversion proof, resource formulas, and hosted validation remain open.

- **F12:** current source computes the squared interval significand per second-divided-difference output. Any T5.6 hoisting must preserve independently verified expected bits; do not assume compiler optimization.
- **F13:** the current final checkpoint precedes the bounded public typed-result construction. If T5.6 moves it, add deterministic cancellation/time tests proving the post-construction checkpoint and atomic publication behavior.
- **F14:** compare exact-conversion alternatives only with matched reproducible benchmarks and independent expected-bit tests, including raw conversion with divisor one, exact power-of-two intervals, general rational conversion, and hoisted interval-square calculation. Preserve rounding/failure behavior; no approximate mode.
- **F15:** report review source/scope separately from development-stage numerical and resource review, including the limitation that run #49 job logs were not independently inspected.
- **F21 — Allocation pressure (T5.6, nonblocking):** profile temporary strings in per-observation loops and cumulative allocations from repeated T2 fits using reproducible profiling and matched Release benchmarks; preserve exact arithmetic, T2 semantics, cancellation/time checkpoints and atomic publication. No alternative rolling solver without separate design approval.
- **F22 — Concurrent numerical-result coverage (T5.6, nonblocking):** compare complete numerical outputs, metric states, coordinates and relevant diagnostics with sequential references under the same runtime; no unsupported cross-platform T2 bitwise guarantee.

F4 additional independent literal-bit rounding fixtures remain due during T5.6. T5.3 and T5.4 are accepted and closed; F21–F24 are nonblocking T5.6 findings and F25 is resolved. T5.5 is authorized and in implementation; its F11 refinement remains provisional pending independent approval. T5.6 has not begun.

## Deferred test domains

Robust quantile estimators, irregular timestamp calculus, central/future-looking stencils, adaptive/prominence turning points, entropy/autocorrelation, advanced residual independence/whiteness claims and forecast evaluation are outside T5.1–T5.6 unless separately designed and approved.

F3 is resolved in commit `3ef00e54762189adaadf6c2599c430eb4a35d7d0`; its focused helper tests and documented supported layouts precede the T5.2 converter extension. F4: add independent literal-bit rational and square-root rounding fixtures during T5.6 while preserving BigInteger references. F11 remains a mandatory T5.5 acceptance condition: returned binary64 spectrum frequency coordinates may be rounded relative to the exact theoretical Nyquist boundary. Consumers must be able to use the returned final-bin frequency as a band boundary without contradictory domain validation.
