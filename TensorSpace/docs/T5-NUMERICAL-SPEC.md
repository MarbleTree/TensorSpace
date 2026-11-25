# T5 Descriptive Analysis — Numerical Specification

**Status:** Proposed mathematical and numerical conventions for independent T5.0 review. No T5 algorithm is implemented. Existing T1–T4 numerical contracts remain authoritative and unchanged.

## Decision status

- **Accepted existing contracts:** T1's unnormalized forward DFT/one-sided PSD and window metadata; T2 centered-coordinate OLS/harmonic convention, residual sign and RMS; T4 endpoint mapping, finite-only input, cancellation/resource conventions and version-1 estimates; Core binary64 `double`, units and immutable input. None is altered here.
- **Proposed T5 decisions:** definitions/denominators, numerical algorithms and failure policies in Sections 1–8 are for approval and may not be coded until accepted.
- **Alternatives considered:** naive/compensated/exact sums, Welford/two-pass variance, forward/central differences, prominence filters, raw squared FFT magnitudes and component-energy sums are compared and rejected/deferred in the relevant sections.
- **Unresolved:** exact accumulator reuse, variance error bound, underflow/availability shape, final thresholds/API, and estimate constants are listed in Section 9 and must be resolved at review.
- **Deferred:** quantiles and robust estimators, irregular-time calculus, non-backward stencils, adaptive turning points, frequency refinement, autocorrelation/entropy, residual-noise inference and forecasting are excluded.

## 1. Input domain, units and common arithmetic policy

Statistics accept a nonempty `SampledSeries` with finite values on either existing axis kind; they do not depend on spacing. First/second differences, trends, rolling trends, turning points and a spectral record (if ever accepted directly rather than `SpectrumResult`) require a finite, positive uniform interval. Timestamped observations are not silently treated as uniformly sampled. `SpectrumResult` descriptions use only its existing declared bin frequencies and units. NaN and both infinities are rejected even when Core policies permit them. No missing-value replacement is proposed.

Retain `ValueUnit` and `SampleIntervalUnit` exactly as supplied. No unit conversion is inferred. Raw differences have value unit; an order-r divided difference has value-unit divided by sample-interval-unit to power r. A physical trend slope uses value-unit per interval unit; sample slope uses value-unit/sample. Variance and power use squared value unit. Frequencies use cycles per the declared interval unit (or cycles/sample when explicitly selected), and periods use the reciprocal unit. Units are labels, not dimensional arithmetic types.

A successful result contains only finite `double` metrics and no fabricated observations. A mathematically undefined metric is explicitly unavailable with a reason; a mathematically defined but unrepresentable requested output, or a nonzero result rounded to zero where the contract requires nonzero representation, is `analysis.numerical_failure` for the whole operation. Do not clamp, return infinity, silently omit a defined metric, or replace it with a finite sentinel. A failed operation publishes no partial result.

Use exponent/mantissa-scaled operations where a mathematical result may be representable although an intermediate sum, difference, square, or product is not. Preserve IEEE-754 binary64 input information; do not claim exact real arithmetic after output rounding. Tolerances are fixture-specific and derived independently, not one global accuracy promise.

### Competing accumulation approaches

- **Naive sum / sum of squares:** rejected for means, variance and RMS; avoidable intermediate overflow and catastrophic cancellation.
- **Scaled compensated sum:** a useful existing T1 pattern for mean removal; may lose very small scaled terms before large cancellation.
- **Exact binary64 superaccumulation:** promising for mean and exact two-term/short fixed coefficient sums, with deterministic final rounding and extreme cancellation support. T4 already has a private exact SMA accumulator. Reuse requires independent internal extraction/review, compatibility tests and no change to T4 behavior or budget v1. Otherwise T5 must justify a new exact primitive rather than duplicate one casually.
- **Welford/Chan online variance:** avoids raw-moment subtraction and supports streaming, but update error and extreme range require scaled state and analytical validation.
- **Two-pass centered variance:** preferred initial direction after a stable mean: compute centered deviations and a scaled sum of squares. It avoids subtracting nearly equal large raw moments. Mean rounding, exponent scaling and final rescaling require explicit error/boundary tests.
- **Scaled sum-of-squares (LASSQ-style):** preferred for RMS, centered squared deviations and residual norms; stores scale and normalized sumsq instead of directly squaring or summing huge magnitudes.

No single accumulator is appropriate for every metric. Exact accumulation does not eliminate output range limits; compensated summation does not establish exactness; a finite answer is not by itself evidence of adequate accuracy.

## 2. Descriptive statistic definitions and numerical behavior

For ordered finite observations `x[0..N-1]`, define real-valued reference quantities:

- Count: `N`.
- Minimum/maximum: numeric extrema over all observations.
- Range: `max(x)-min(x)`.
- Arithmetic mean: `mu = (1/N) * sum(i=0..N-1,x[i])`.
- Population variance: `sigma2 = (1/N) * sum((x[i]-mu)^2)`.
- Sample variance: `s2 = (1/(N-1)) * sum((x[i]-mu)^2)`, only for `N >= 2`.
- Population/sample standard deviation: nonnegative square roots of their corresponding variances.
- RMS: `sqrt((1/N) * sum(x[i]^2))`.
- Mean absolute deviation about the arithmetic mean: `(1/N) * sum(abs(x[i]-mu))`; the center is specifically the arithmetic mean, not median.
- Net change: `x[N-1]-x[0]`; it is not range or a fitted slope.

For `N=1`, population variance/std, RMS, MAD and net change are defined (variance/std/MAD/net change are positive zero except RMS is absolute input magnitude); sample variance/std are unavailable because `N-1=0`. `N=0` is rejected. Constant inputs yield zero variance/std/MAD and range, and RMS equals absolute constant magnitude. Signed-zero rule: numeric minimum chooses `-0` if any zero input is negative; numeric maximum chooses `+0` if any zero input is positive (if all inputs are `-0`, maximum remains `-0`); exact zero for range, variance, standard deviation, MAD and exact-cancellation mean is canonical `+0`. RMS is nonnegative `+0`. Net change uses a correctly rounded difference; if endpoints compare numerically equal, return `+0` irrespective of their zero sign bits.

The mean must not overflow merely because an unscaled sum overflows. Proposed approach is exact/faithfully scaled accumulation followed by correctly rounded division by N. Variance must not use `E[x^2] - E[x]^2`; it uses centered deviations and scaled sum-of-squares, then exponent-scaled division by N/N-1 and square root. RMS similarly uses scaled sum-of-squares. MAD uses scaled absolute deviations from the specified mean. Range and net change use scaled subtraction so an unscaled intermediate is not formed first. If the requested final range, variance, sample variance or other metric is outside binary64 finite range, fail explicitly; if it is mathematically representable despite a naive intermediate overflow, return the computed finite value. A tiny metric that cannot be represented nonzero is not silently rounded to a misleading zero.

Numerical validation must cover mean cancellation after large terms, binary64 extremes, subnormals, mixed magnitudes, near-constant large-offset values, and output representability. Error bounds and the exact implementation strategy remain a T5.1 approval gate.

## 3. Finite differences versus derivatives

For samples `x[i]` with constant positive interval `h`:

- Raw backward first difference: `d1[i] = x[i]-x[i-1]`, `i=1..N-1`.
- First divided difference: `v[i] = (x[i]-x[i-1])/h`; this is a finite secant-slope estimate, not an exact derivative.
- Raw backward second difference: `d2[i] = x[i]-2*x[i-1]+x[i-2]`, `i=2..N-1`.
- Second divided difference: `a[i] = (x[i]-2*x[i-1]+x[i-2])/h^2`; this is a finite second-derivative estimate, not exact acceleration.

Separate raw-difference APIs from divided-difference APIs so a raw difference outside finite range does not unnecessarily prevent a representable derivative estimate (and vice versa). Each operation returns only its requested finite-valued series; no hidden NaN padding. Required counts are 2 for first and 3 for second. Output counts are `N-1` and `N-2`.

For local output index `j`, first difference maps to input endpoint `j+1`, is available at observation `j+1`, and represents the secant on `[j,j+1]` at mathematical coordinate `j+1/2`. Second difference maps to endpoint `j+2`, is available there, and has mathematical evaluation coordinate `j+1`. The interval and units are unchanged in the output axis; output series indices are local zero-based indices. Diagnostics must state the input endpoint mapping, evaluation offset and availability offset. No coordinate shift is encoded in `TimeAxis`.

For a smooth function sampled every `h`, the first secant is centered at the interval midpoint and has `O(h^2)` derivative truncation error at that midpoint; if interpreted at the right endpoint, its error is first order. The three-point second difference is centered at the middle observation and has `O(h^2)` truncation error for a sufficiently smooth function. Floating-point subtraction/cancellation and input quantization add rounding error. Use exponent-scaled linear combinations and quotient arithmetic; avoid forming `2*x` or `h*h` if it can overflow although the final requested estimate is representable. If the requested final result is nonfinite or a nonzero result underflows to zero, fail explicitly.

For a sinusoid with angular frequency `omega=2*pi*f` radians/sample, backward first-difference response is `(1-exp(-i*omega))/h`, magnitude `2*abs(sin(omega/2))/h`; second-difference response is `(1-exp(-i*omega))^2/h^2`, magnitude `4*sin(omega/2)^2/h^2`. Both amplify some high-frequency content; differencing is not a denoiser. For independent white measurement noise of variance `tau^2`, the raw first/second difference noise variances are `2*tau^2` and `6*tau^2` respectively; these are illustrative assumptions, not a generic residual classification. Applying T4 trailing SMA first changes amplitude, phase, warm-up, sample count and coordinates. It does not make derivative estimates exact or universally less noisy.

Forward differences need future samples relative to the left output location; centered first differences need a future sample relative to their center; higher-order stencils widen the dependency. They are deferred. No method is labeled causal unless its availability point includes every input used.

## 4. Trend definitions and rank/conditioning

For `N >= 2` uniform observations, use centered sample coordinate `u[i]=i-(N-1)/2`. Global OLS is the least-squares fit `x_hat[i]=c+beta*u[i]`, with intercept at record center, `beta` in value-unit/sample, and residual `r[i]=x[i]-x_hat[i]`. Reuse `HarmonicRegressor.Fit` with no harmonic frequencies and `includeLinearTrend: true`; this T2 model is already defined as the centered intercept-plus-trend linear least-squares problem. Do not form normal equations or build an independent regression solver. T1 `SignalPreprocessor.DetrendLinear` is an independent validation reference, although its exposed intercept convention is at sample index zero. Physical slope is `beta/h`, in value-unit per interval unit, calculated with scaled division. Endpoint slope is `(x[N-1]-x[0])/(N-1)` per sample or divided by `(N-1)h` per interval unit; distinguish it from OLS slope. Endpoint change/slope are whole-record summaries.

Residual RMS uses existing `LinearDetrendResult`/scaled RMS convention. `R2 = 1 - SSE/SST`, where `SSE=sum(r^2)` and `SST=sum((x-mean(x))^2)`; compute a scaled norm ratio, not raw squared sums. If `SST=0`, R-squared is unavailable (`ConstantObservations`), even if the fit is exact. Roundoff may put the computed result slightly outside `[0,1]`; do not clamp silently. A documented, justified error bound may treat tiny residual roundoff as zero, otherwise fail if the computed result is not representable/valid. Poor in-sample fit is descriptive; R-squared does not measure forecast reliability.

For trailing window `w>=2`, apply the same centered OLS to each complete slice `x[j..j+w-1]` through the existing T2 `HarmonicRegressor.Fit` with no frequencies and trend enabled; output `j` is available at endpoint `j+w-1`, with local fit center `j+(w-1)/2`. Count is `N-w+1`. The initial reuse-per-window approach is O(Nw), O(N) retained output and O(w) peak per-window scratch; estimate the aggregate T2 v2 fit work over all windows plus T5 R-squared passes, not one window's work. Preflight retained outputs plus the largest single T2 workspace, and pass a shared token/remaining wall-clock limit to every reused fit. It may be revised only after independent stability/performance review. Prefix-stability requires already emitted windows remain identical when future observations are appended/changed.

A thresholded direction is `Up` if slope > threshold, `Down` if slope < -threshold, and `Neutral` otherwise (inclusive `abs(slope)<=threshold`); threshold units must exactly match the selected sample/physical slope. A threshold of zero is valid. Classification is unavailable unless threshold is supplied and valid; it is descriptive only. No bullish/bearish/trading vocabulary.

## 5. Turning-point definitions and causal availability

Use local extrema over exact finite numeric values. A strict maximum at `i` requires `x[i]>x[i-1]` and `x[i]>x[i+1]`; strict minimum reverses both comparisons. A maximal equal-valued plateau `[a,b]`, `a<b`, is a maximum if both outside neighbors exist and are strictly lower; minimum if both are strictly higher. Exact `double` equality defines plateau membership; signed zeros compare equal. Representative location is `a+floor((b-a)/2)` (lower middle for even width), and result includes `[a,b]` boundaries.

Strict point at `i`: location `i`, confirmation and earliest availability `i+1`. Plateau `[a,b]`: location representative, confirmation and earliest availability `b+1`. First/last sample or plateau lacking both outer neighbors is not an extremum. Minimum successful input count is three. Results are ordered by location, then maximum before minimum only if a representable degenerate input ever produces a same-location tie (ordinary comparisons cannot); deterministic code must not depend on collection sort instability.

Every event exposes input-local location, plateau bounds if any, confirmation coordinate, and availability coordinate. If an earlier transformation has offset `q` from its local coordinates to original observations, map each coordinate by adding `q`; do not confuse the event's historical location with the later confirmation/availability. Exact comparisons are intentional; tolerance-based equality would change plateau boundaries and requires a separately approved policy.

Strict/plateau detection is linear time, constant auxiliary memory apart from the immutable result. At observation `t`, only candidates whose right neighbor is observed are confirmed. Appending future observations cannot change earlier confirmed events. Whole-record endpoint candidates can become confirmable only after an extra observation, so retrospective full-record output and streaming availability differ exactly as stated. No thresholds are included initially. A future absolute magnitude threshold would be measured in value units and the candidate rule requires both side excursions to meet it; a relative threshold needs an explicit finite positive reference scale in value units and is dimensionless. A whole-record range is not an implicit relative scale because it changes as records grow. Classic prominence depends on surrounding bases and may be retrospective. A causal minimum-separation rule would use integer sample distances and could suppress a later event only; it could not replace an earlier confirmed event. All are deferred; no unobserved peak is predicted.

## 6. Spectrum, harmonic and residual metrics

### Existing spectrum convention (accepted T1)

T1 computes an unnormalized forward DFT `X[k]=sum x[n]w[n] exp(-i2*pi*k*n/N)` and returns one-sided bins `k=0..floor(N/2)`. Existing PSD is `P[k]=q[k]*h*|X[k]|^2/E`, `E=sum(w[n]^2)`, where `q=1` for DC and even-N Nyquist and `q=2` otherwise. Frequency spacing is `df=1/(Nh)` in reciprocal declared interval units. This is the existing contract; T5 must not recalculate/relabel arbitrary squared magnitudes.

By Parseval, `sum_k P[k]*df = sum_n (x[n]w[n])^2 / E`, a window-energy-normalized mean square. For rectangular `w[n]=1`, it is `sum x[n]^2/N`, not unnormalized total energy. PSD unit is value-unit squared per frequency unit; integrated bin power is value-unit squared. T5's metric name must state `WindowEnergyNormalizedMeanSquare` (or equivalently precise name), not physical energy. SpectrumResult currently does not appear to retain an input value-unit field; final API must either accept a caller-declared value unit, or T1 must separately propose an additive metadata change. T5.0 prefers an explicit parameter and does not change T1 contracts.

A requested band includes bins by center frequency in `SpectrumResult.Frequency` units: lower bound inclusive, upper bound exclusive, with final spectrum endpoint included only when the upper edge equals that endpoint. No interpolation or partial bins. Overlap is permitted. Band power is sum over selected bin `P[k]*df`; relative band power is band power / total. Dominant bin uses maximum one-sided PSD, ties choose lowest bin. Spectral centroid is `sum(f[k]*P[k]*df)/total`; use scaled weighted means. Zero total power: relative bands and centroid unavailable; all-zero dominant bin/frequency unavailable. DC dominant frequency is zero and its period unavailable. Period is `1/f` in the matching declared reciprocal unit. One-sided DC/Nyquist treatment is as above. Band power depends on the selected window and record length; leakage and coarse FFT resolution remain; no inference of a continuous true frequency. Since `SpectrumResult` does not carry the original value-unit label, callers supply it explicitly; T5 does not change the T1 schema.

### Harmonics and residuals

Report fitted `FittedHarmonicComponent` amplitudes/phase/frequency as independent fitted coefficients and preserve T2 conditioning warnings. Do not sum `amplitude^2` or component powers as total energy unless finite-record orthogonality has been proved. Windowing and noninteger periods can make components non-orthogonal.

T2 `HarmonicFitResult.ResidualSeries` means observed minus reconstruction and `ResidualRootMeanSquare` is already defined by T2. T5 may reuse it and apply the specified statistics to residual observations for residual mean/variance/MAD. Residual energy, when requested, is explicitly `sum(r[i]^2)` in value-unit squared (not RMS); it may be unrepresentable when RMS is finite and then fails rather than clamping. Residuals are not presumed random noise. Autocorrelation, whiteness tests and residual spectrum are deferred.

A fit goodness-of-fit `R2` needs the matched original observation series and full-record SSE/SST with the conventions in Section 4. T2 fit result does not retain source identity; same-shaped input is not proof of being the data fitted. T5.0 leaves such an overload unresolved and excludes it from initial contracts until an independent source/alignment validation proposal is approved. No metric implies predictive skill.

## 7. Coordinates, temporal scope and prefix rules

Keep these coordinates distinct in docs/results:

1. Input-local index: index into the immediate `SampledSeries`.
2. Output-local index: zero-based index of a returned series/list.
3. Original-observation index: mapped to the source before transforms.
4. Mathematical evaluation coordinate: where a finite-difference/trend estimate is interpreted.
5. Availability/confirmation coordinate: latest observation required to compute/report it.

For a T4 trailing SMA window `w`, output local `j` maps to its original endpoint `j+w-1`. Its input offset is `w-1`. Then a backward first difference adds one output warm-up/endpoint offset: original endpoint `j+w`; evaluation at original `j+w-1/2`. A backward second difference adds two endpoint offsets: original endpoint `j+w+1`; evaluation at original `j+w`. These equations compose by addition, not by padding or altering `TimeAxis`.

Examples (indices are zero-based):

- Original to d1: output count `N-1`; output `j` maps to input/availability `j+1`, evaluation `j+0.5`.
- SMA-2 to d1: count `N-2`; T4 offset 1 plus d1 offset 1 = original endpoint `j+2`; evaluation `j+1.5`.
- SMA-5 to d2: count `N-6`; T4 offset 4 plus d2 endpoint offset 2 = original endpoint `j+6`; evaluation `j+5`.
- SMA to rolling trend `w`: after SMA offset `s-1`, rolling output `j` maps to endpoint `j+(w-1)+(s-1)` in original; OLS center is `j+(w-1)/2+(s-1)`.
- SMA to turning points: add the SMA inherited offset to location, plateau bounds, confirmation and availability independently.
- Harmonic reconstruction/residual: T2 uses transformed-series local coordinates and same local residual alignment; the consumer retains the SMA offset. Do not alter T3 snapshot or T2 residual axis to claim original coordinates.

Global statistics and whole-record OLS/FFT are retrospective: appending observations can legitimately change their values. Pointwise and trailing results are prefix-consistent. Delayed extrema compare only events confirmed by each prefix endpoint. A full record's retrospective output must not be relabeled as an earlier historical feature.

## 8. Resource, cancellation and reproducibility

All estimates are preflight estimates of operation-owned resources, not hard process-wide caps. Do not modify T4 resource estimate v1 or T4 equality/cancellation behavior. Proposed work units:

| Algorithm | Proposed work estimate shape | Retained/output memory |
|---|---|---|
| Statistics | explicit per-pass observation visits; O(N) | O(1) scratch plus fixed immutable result |
| Difference order r | validation and arithmetic visits proportional to N plus output copy | O(N) output arrays |
| Global trend | existing T2 harmonic-fit estimate v2 with p=2, plus summary passes | existing T2 output/scratch estimate plus fixed summary |
| Trailing trend | aggregate sum of per-window T2 v2 estimate plus summary; O(Nw) initial | O(N) retained metrics plus largest O(w) T2 workspace |
| Turning points | constant number of scans, O(N) | O(K) event output, O(1) scan state |
| Spectrum description | O(BK) for B bands and K bins; one total reduction plus one bin scan per band | O(B) requested band results, O(1) reduction scratch |
| Residual description | O(N) metric passes | O(1) scratch; reuse immutable residual |

Provisional version-1 work-unit shapes (constants/field layout must be pinned and boundary-tested before implementation):

- Statistics: `5*N` sample visits for finite validation, extrema, mean accumulation, centered moments/MAD, and RMS passes. The exact mean accumulator's fixed-limb work is deliberately a logical per-observation visit, as in T4's versioned logical estimates, not an instruction count.
- Difference of order r (`K=N-r`): `N+3*K` sample visits for input validation, calculation, immutable output copy, and `SampledSeries` finite-value validation. Separate raw and divided methods have separate descriptors/estimates.
- Global trend: existing T2 harmonic-fit estimate v2 with `p=2`, plus `2*N` T5 sample visits for centered total/residual sum-of-squares and R-squared. Do not replace T2's own estimate.
- Trailing trend with `O=N-w+1`: `O*(T2WorkV2(w,p=2)+2*w+3)` work units: per-window T2 fit, source/residual R-squared passes, and rolling result visits. Saturating sum is preflighted once for the whole operation.
- Turning points, with `K` reported extrema: `2*N+2*K` sample/event visits for finite validation, scan, and immutable result publication.
- Spectrum description, `B` requested bands and `K` bins: `K+B*K+2*B` bin/band/result visits using one total reduction and one explicit bin-center scan per band. This is O(BK); no hidden sort.
- Harmonic amplitudes/frequencies/phases are already immutable T2 fit-result fields; T5 adds no copy/summary algorithm. Residual summary reuses Statistics' `5*N` estimate.

Provisional additional-memory units are bytes and account for temporary plus immutable copies: statistics use fixed scratch/result overhead; a difference output uses `16*K` bytes plus axis/result overhead (mutable `double[K]` and immutable copy); a global trend retains T2 v2 fit outputs/diagnostics and adds only fixed wrapper overhead; a rolling trend adds the largest T2 v2 workspace for one window plus a provisional `128*O` bytes for temporary and immutable summary records; turning points reserve at most `2*(N-2)*sizeof(TurningPoint)` for builder plus immutable events and fixed overhead; B spectral band results use `2*B*sizeof(SpectrumBandMetric)` plus fixed overhead. Harmonic summaries reuse existing immutable T2 fields and require no new storage. Inputs and runtime/GC allocations are excluded. The concrete object sizes, fixed overhead constants, and whether builder capacity exactly reaches the bound must be measured/validated during implementation design; do not treat these provisional formulas as accepted T4-compatible formulas.

Preflight counts additions/multiplications with saturating wide arithmetic; overflow means over-budget. Work is compared to `NumericBudget.MaxIterations`; estimated bytes are compared to `MaxMemoryMegabytes * 1024^2`; equality is allowed. Check cancellation and elapsed time during finite validation, each major pass and before output construction/publication. Global trend uses the existing T2 fit, which checks around synchronous QR/SVD calls; those numerical library calls cannot be interrupted mid-call. Rolling trend must not reset the overall wall-clock budget for each window: check one outer stopwatch and give each fit the shared cancellation token and remaining time. No other T5 design requires a non-interruptible bulk numerical-library call. A scalar `Math.Sqrt`/`Math.SinCos`, one managed allocation, or a runtime/GC operation cannot be preempted; check at the next documented boundary. No sorting or parallel reduction is proposed.

Use checked/saturating work/memory arithmetic and equality acceptance, consistent with current conventions. Work units are pass visits, bin visits, frequency-band checks, or component visits as specified above; do not imply equal-cost instructions. Wall-clock checks use elapsed budget, never sleeps in tests. No production async APIs or hidden shared mutable state.

Stats/differences/turning/spectrum reductions are deterministic sequential loops unless review approves a reproducible parallel reduction. Existing T1 FFT and T2 numerical-provider behavior stay as-is; do not promise cross-platform bitwise equality beyond existing contracts.

## 9. Remaining numerical review questions

1. Exact mean accumulation: safely extract T4 internal accumulator vs implement a separately proved accumulator vs adopt scaled compensation with a stated error envelope.
2. Variance method and rounding/error bound for binary64 mean-centered two-pass computation at extreme scales.
3. Whether a mathematically defined but unrepresentable one metric fails the complete statistics result (proposed) or may be represented as a distinct numeric-unavailable state; do not conflate with statistical undefinedness.
4. Signed-zero min/max and outputs are proposed above and need accepted tests.
5. Slope direction threshold units/default-free option and whether to defer classification.
6. Whether center-frequency spectral band integration and explicit value-unit argument are acceptable.
7. Whether residual R-squared can be safely exposed without fit source identity.
8. Exact algorithm IDs, resource estimate formulas and applicable-operation checkpoint granularity.

Independent review should resolve these before T5.1. No algorithm should be implemented by interpreting unresolved choices locally.
