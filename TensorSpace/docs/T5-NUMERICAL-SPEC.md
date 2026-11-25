# T5 Descriptive Analysis — Numerical Specification

**Status:** T5.0 numerical design and T5.1 descriptive statistics are accepted. T5.1 passed independent implementation review and exact-SHA hosted Windows/Linux validation with no blocking findings. No T5.2–T5.6 production algorithm is authorized or implemented. Existing T1–T4 numerical contracts remain authoritative and unchanged.

## Decision status

- **Accepted existing contracts:** T1's unnormalized forward DFT/one-sided PSD and window metadata; T2 centered-coordinate OLS/harmonic convention, residual sign and RMS; T4 endpoint mapping, finite-only input, cancellation/resource conventions and version-1 estimates; Core binary64 `double`, units and immutable input. None is altered here.
- **Review decisions incorporated:** exact rational mean-centered moments, selected-metric evaluation, correctly rounded underflow, exact short differences, slope-only trends, and explicit spectral bounds/availability are specified below.
- **Alternatives considered:** naive/compensated/exact sums, Welford/two-pass variance, forward/central differences, prominence filters, raw squared FFT magnitudes and component-energy sums are compared and rejected/deferred in the relevant sections.
- **Remaining gates:** T5.2–T5.6 arithmetic/resource constants and tests are gated by milestone-specific instructions and reviews. T5.1 exact-SHA hosted validation and independent implementation review passed; its numeric behavior is accepted and no longer discretionary.
- **Deferred:** quantiles and robust estimators, irregular-time calculus, non-backward stencils, adaptive turning points, frequency refinement, autocorrelation/entropy, residual-noise inference and forecasting are excluded.

## 1. Input domain, units and common arithmetic policy

Statistics accept a nonempty `SampledSeries` with finite values on either existing axis kind; they do not depend on spacing. First/second differences, trends, rolling trends, turning points and a spectral record (if ever accepted directly rather than `SpectrumResult`) require a finite, positive uniform interval. Timestamped observations are not silently treated as uniformly sampled. `SpectrumResult` descriptions use only its existing declared bin frequencies and units. NaN and both infinities are rejected even when Core policies permit them. No missing-value replacement is proposed.

Retain `ValueUnit` and `SampleIntervalUnit` exactly as supplied. No unit conversion is inferred. Raw differences have value unit; an order-r divided difference has value-unit divided by sample-interval-unit to power r. A physical trend slope uses value-unit per interval unit; sample slope uses value-unit/sample. Variance and power use squared value unit. Frequencies use cycles per the declared interval unit (or cycles/sample when explicitly selected), and periods use the reciprocal unit. Units are labels, not dimensional arithmetic types.

A successful result contains only finite `double` metrics and no fabricated observations. Each metric is `Available`, `MathematicallyUndefined` with a stable reason, or `NotRequested`. A mathematically defined but overflowing requested output is `analysis.numerical_failure` for the whole operation. A nonzero mathematical result that correctly rounds to signed zero is permitted; it is not a failure. Do not clamp, return infinity, silently omit a requested defined metric, or use NaN/infinity/zero as an unavailable sentinel. A failed operation publishes no partial result. Metrics not requested are not evaluated and cannot cause failure.

Use exponent/mantissa-scaled operations where a mathematical result may be representable although an intermediate sum, difference, square, or product is not. Preserve IEEE-754 binary64 input information; do not claim exact real arithmetic after output rounding. Correct rounding is nearest, ties-to-even. Warn with `analysis.nonzero_underflow` only when exact state proves a nonzero requested result rounded to zero; scaled approximations that cannot prove this do not emit the warning. Upstream T1 bins already rounded to zero are treated as the supplied zero values. Tolerances are fixture-specific and derived independently, not one global accuracy promise.

### Competing accumulation approaches

- **Naive sum / sum of squares:** rejected for means, variance and RMS; avoidable intermediate overflow and catastrophic cancellation.
- **Scaled compensated sum:** a useful existing T1 pattern for mean removal; may lose very small scaled terms before large cancellation.
- **Exact binary64 superaccumulation:** selected for the mean and exact short differences, with deterministic final rounding and cancellation preservation. Extract T4's accumulator and mean converter into internal `TensorSpace.SignalProcessing.Numerics`; never make them public. Extraction is permitted only with unchanged T4 updates, zero/sign semantics, cancellation checkpoints, bit fixtures and budget v1.
- **Welford/Chan online variance:** avoids raw-moment subtraction and supports streaming, but update error and extreme range require scaled state and analytical validation.
- **Rounded-mean two-pass variance:** rejected as the primary definition; the correctly rounded mean need not equal the exact rational mean and can bias variance even for adjacent large inputs.
- **Shifted-coordinate variance:** considered; it reduces scale problems but still needs exact mean-offset and central-square accumulation to meet the required fixture. It is not selected over exact rational central moments.
- **Exact rational central moment:** selected. Treat each finite input as integer units `u=x*2^1074`; accumulate exact `S=sum(u)` and `Q=sum(u^2)`, then form `C=NQ-S^2`. This computes variance around the mathematical mean without floating subtraction of nearly equal moments. Round only the final rational output.
- **Scaled norm conversion:** selected for standard deviation and RMS. Convert the exact nonnegative rational squared norm as normalized mantissa/exponent and take its square root directly; never first materialize a possibly underflowed/overflowed variance or raw sum of squares as `double`.

No single accumulator is appropriate for every metric. T4's extracted 34-limb accumulator supports exact binary64 sums through `N<=int.MaxValue` and passes all 347 SignalProcessing regression tests after namespace extraction. The capacity proof is: each decoded magnitude `|u|<2^2098`; `|S|<=N*max|u|<2^2129`; `Q=sum(u²)<N*2^4196<2^4227`; `NQ<2^4258`; `S²<2^4258`; and Cauchy-Schwarz gives `0<=C=NQ-S²<=NQ<2^4258`. Thus 34 limbs (2176 bits) hold `S`, and 67 limbs (4288 bits) hold Q, NQ, S² and C. For MAD, each term is at most `N|u|+|S|<2^2130`, so `A<N*2^2130<2^2161`, within 34 limbs. The exact denominator products `N²` and `N(N-1)` are below `2^62`.

Conversion bounds are separately proven rather than inferred from the accumulator sizes. Binary64 candidate units have at most 53 significant bits and a shift no larger than 2045; a rational candidate comparison multiplies by a denominator below `2^62` and shifts by at most 3119 bits, remaining below 3234 bits. Midpoint significands require at most 54 bits. Square-root candidate comparisons have at most 106 significand-square bits, plus fewer than 62 denominator bits and a 4090-bit shift; midpoint comparisons remain below 4260 bits. The maximum overflow-threshold comparisons therefore fit 67 limbs. The fixed converter rejects invalid lengths and checked carry/borrow overflow; no intermediate is truncated. `UInt128` holds 53x53-bit input squares, 53x62-bit rational factors, and the fixed product primitive verifies the 3-limb 106x62-bit square-root factor.

## 2. Descriptive statistic definitions and numerical behavior

For ordered finite observations `x[0..N-1]`, define exact real-valued reference quantities and the internal integer-unit representation `u[i]=x[i]*2^1074`:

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

For `N=1`, population variance/std, RMS, MAD and net change are defined; sample variance/std are mathematically undefined because `N-1=0`. `N=0` is rejected. Constant inputs yield exact zero variance/std/MAD/range; RMS equals the absolute constant. For zero-valued extrema ties, minimum chooses `-0` if any tied zero is negative; maximum chooses `+0` if any tied zero is positive; if all tied zeros have one sign, preserve it. Exact zero for range, variance, both standard deviations, RMS, MAD, and exact-cancellation mean/net change is canonical `+0`. A nonzero negative mean that rounds to zero preserves `-0`; a nonzero positive mean that rounds to zero is `+0`. Nonnegative variance/std/RMS/MAD underflow is always `+0`. Net change uses exact dyadic subtraction; numerically equal endpoints yield `+0` regardless of zero sign bits.

The exact mean is `(S/N)*2^-1074`, converted by the extracted T4 mean converter with round-to-nearest/ties-to-even. For variance, use exact `C=NQ-S^2 >= 0`: population `C/N^2 * 2^-2148`; sample `C/[N(N-1)] * 2^-2148`. For standard deviations take the scaled square root of those exact rational quantities, not the square root of a rounded variance. RMS is `sqrt(Q/N)*2^-1074`. Exact-mean absolute deviation uses `A=sum(abs(N*u[i]-S))` in a second pass and `A/N^2 * 2^-1074`. Independent exact-rational references are mandatory.

Range and net change use exact dyadic subtraction. A selected final result outside finite binary64 range fails; a mathematically representable result must survive intermediate scaling. If an exact nonzero mean, variance, standard deviation, RMS, MAD or difference correctly rounds to zero, return zero with the sign rules above; emit the nonzero-underflow warning only when the exact numerator proves nonzero. Correctly rounded underflow is not an unavailable metric. Avoidable intermediate underflow that erases a representable final answer is a numerical defect.

Mandatory fixture `[9007199254740992, 9007199254740994]`: exact mean `9007199254740993`, correctly rounded binary64 mean `9007199254740992`, population variance `1`, sample variance `2`, population standard deviation `1`, sample standard deviation `sqrt(2)`. Variance must use the exact rational center, not the rounded mean.

Numerical validation covers mean cancellation after large terms, binary64 extremes, subnormals, mixed magnitudes, near-constant large-offset values, and output representability. The production converters binary-search the monotonically ordered positive finite binary64 encodings. Each comparison is against exact integer units; rational ties compare the exact target with the exact sum of adjacent values, while square-root ties compare the exact rational square with the squared adjacent-value midpoint. The retained low significand bit selects ties-to-even. Overflow is checked against the exact midpoint beyond `double.MaxValue`; correctly rounded nonzero underflow is allowed. No rounded mantissa plus `Math.Sqrt` is used. Independent BigInteger tests cover normal/subnormal boundaries, even/odd ties, near ties, significand carry, maximum finite, overflow, and the F9 fixture. Any change to the selected mathematics requires a new design approval.

## 3. Finite differences versus derivatives

For samples `x[i]` with constant positive interval `h`:

- Raw backward first difference: `d1[i] = x[i]-x[i-1]`, `i=1..N-1`.
- First divided difference: `v[i] = (x[i]-x[i-1])/h`; this is a finite secant-slope estimate, not an exact derivative.
- Raw backward second difference: `d2[i] = x[i]-2*x[i-1]+x[i-2]`, `i=2..N-1`.
- Second divided difference: `a[i] = (x[i]-2*x[i-1]+x[i-2])/h^2`; this is a finite second-derivative estimate, not exact acceleration.

Separate raw-difference APIs from divided-difference APIs so a raw difference outside finite range does not unnecessarily prevent a representable derivative estimate (and vice versa). Each operation returns only its requested finite-valued series; no hidden NaN padding. Required counts are 2 for first and 3 for second. Output counts are `N-1` and `N-2`.

For local output index `j`, first difference maps to input endpoint `j+1`, is available at observation `j+1`, and represents the secant on `[j,j+1]` at mathematical coordinate `j+1/2`. Second difference maps to endpoint `j+2`, is available there, and has mathematical evaluation coordinate `j+1`. The interval and units are unchanged in the output axis; output series indices are local zero-based indices. Diagnostics must state the input endpoint mapping, evaluation offset and availability offset. No coordinate shift is encoded in `TimeAxis`. Exact cancellation in a raw or divided stencil returns canonical `+0`; a nonzero negative result that correctly underflows retains `-0`, and a positive underflow returns `+0`.

For a smooth function sampled every `h`, the first secant is centered at the interval midpoint and has `O(h^2)` derivative truncation error at that midpoint; if interpreted at the right endpoint, its error is first order. The three-point second difference is centered at the middle observation and has `O(h^2)` truncation error for a sufficiently smooth function. Floating-point subtraction/cancellation and input quantization add rounding error. Form each raw stencil as an exact dyadic short linear combination before one final conversion. For divided differences, convert the exact numerator divided by the exact binary64 `h^r` directly to a finite binary64 result; do not require the raw numerator or `h^r` to be representable. Never form `2*x`, `h*h`, or an unscaled quotient first. Final overflow fails; correctly rounded nonzero underflow to signed zero is permitted.

Mandatory second-difference fixture `[2^1023, 2^-1074, -2^1023]` has exact result `-2^-1073`. Exact accumulation must preserve the subnormal middle term through cancellation; exponent scaling that discards it is incorrect.

For a sinusoid with angular frequency `omega=2*pi*f` radians/sample, backward first-difference response is `(1-exp(-i*omega))/h`, magnitude `2*abs(sin(omega/2))/h`; second-difference response is `(1-exp(-i*omega))^2/h^2`, magnitude `4*sin(omega/2)^2/h^2`. Both amplify some high-frequency content; differencing is not a denoiser. For independent white measurement noise of variance `tau^2`, the raw first/second difference noise variances are `2*tau^2` and `6*tau^2` respectively; these are illustrative assumptions, not a generic residual classification. Applying T4 trailing SMA first changes amplitude, phase, warm-up, sample count and coordinates. It does not make derivative estimates exact or universally less noisy.

Forward differences need future samples relative to the left output location; centered first differences need a future sample relative to their center; higher-order stencils widen the dependency. They are deferred. No method is labeled causal unless its availability point includes every input used.

## 4. Trend definitions and rank/conditioning

For `N>=2` finite uniform observations, use centered sample coordinate `u[i]=i-(N-1)/2`. Global OLS is `x_hat[i]=c+beta*u[i]`; `c` is the record-center intercept and `beta` is value-unit/sample. Reuse `HarmonicRegressor.Fit` with an empty frequency list and linear trend enabled; source verification confirms parameter count `p=2`, minimum count `N=2`, centered coordinates, and no constant-input rejection in this path. Preserve the T2 rank/conditioning behavior and errors. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check, not another solver. Physical slope is `beta/h`; endpoint slope is exact endpoint net change divided by `(N-1)` or `(N-1)h`, and is distinct from OLS slope. Do not classify slopes; Up/Down/Neutral is deferred.

Reuse T2 residual RMS. Define `R2=1-SSE/SST`, with `SSE=sum(r[i]^2)` from the supplied T2 binary64 residuals and `SST=sum((x[i]-mean_exact)^2)` from exact rational central moments; convert the ratio with scaled norms, not raw double square sums. Exact `SST=0` makes R-squared unavailable (`analysis.constant_observations`). Do not clamp. Retain a finite negative value from `1-SSE/SST` and add `analysis.r_squared_below_zero` warning; the T2 residuals are rounded binary64 outputs and may not preserve the exact OLS orthogonality identity. A computed value above one is impossible for nonnegative SSE/SST and is `analysis.numerical_failure`. R-squared does not measure forecast reliability.

For trailing window `w>=2`, apply the same centered OLS to each complete slice `x[j..j+w-1]` through the existing T2 `HarmonicRegressor.Fit` with no frequencies and trend enabled; output `j` is available at endpoint `j+w-1`, with local fit center `j+(w-1)/2`. Count is `N-w+1`. The initial reuse-per-window approach is O(Nw), O(N) retained output and O(w) peak per-window scratch; estimate the aggregate T2 v2 fit work over all windows plus T5 R-squared passes, not one window's work. Preflight retained outputs plus the largest single T2 workspace, and pass a shared token/remaining wall-clock limit to every reused fit. It may be revised only after independent stability/performance review. Prefix-stability requires already emitted windows remain identical when future observations are appended/changed.

Direction classification and thresholds are deferred. The T5.3 public contract exposes numerical slopes with explicit sample or physical units only.

## 5. Turning-point definitions and causal availability

Representative location is `a+floor((b-a)/2)` (lower middle for even width), and result includes `[a,b]` boundaries. Report the exact input bit pattern at that representative index; in particular, a mixed `-0`/`+0` plateau's reported value is the original signed zero at the representative, not a canonicalized comparison value.

Strict point at `i`: location `i`, confirmation and earliest availability `i+1`. Plateau `[a,b]`: location representative, confirmation and earliest availability `b+1`. First/last sample or plateau lacking both outer neighbors is not an extremum. Minimum successful input count is three. Results are ordered by location, then maximum before minimum only if a representable degenerate input ever produces a same-location tie (ordinary comparisons cannot); deterministic code must not depend on collection sort instability.

Every event exposes input-local location, plateau bounds if any, confirmation coordinate, and availability coordinate. If an earlier transformation has offset `q` from its local coordinates to original observations, map each coordinate by adding `q`; do not confuse the event's historical location with the later confirmation/availability. Exact comparisons are intentional; tolerance-based equality would change plateau boundaries and requires a separately approved policy.

Strict/plateau detection is linear time, constant auxiliary memory apart from the immutable result. At observation `t`, only candidates whose right neighbor is observed are confirmed. Appending future observations cannot change earlier confirmed events. Whole-record endpoint candidates can become confirmable only after an extra observation, so retrospective full-record output and streaming availability differ exactly as stated. No thresholds are included initially. A future absolute magnitude threshold would be measured in value units and the candidate rule requires both side excursions to meet it; a relative threshold needs an explicit finite positive reference scale in value units and is dimensionless. A whole-record range is not an implicit relative scale because it changes as records grow. Classic prominence depends on surrounding bases and may be retrospective. A causal minimum-separation rule would use integer sample distances and could suppress a later event only; it could not replace an earlier confirmed event. All are deferred; no unobserved peak is predicted.

## 6. Spectrum, harmonic and residual metrics

### Existing spectrum convention (accepted T1)

T1 computes an unnormalized forward DFT `X[k]=sum x[n]w[n] exp(-i2*pi*k*n/N)` and returns one-sided bins `k=0..floor(N/2)`. Existing PSD is `P[k]=q[k]*h*|X[k]|^2/E`, `E=sum(w[n]^2)`, where `q=1` for DC and even-N Nyquist and `q=2` otherwise. Frequency spacing is `df=1/(Nh)` in reciprocal declared interval units. This is the existing contract; T5 must not recalculate/relabel arbitrary squared magnitudes.

By Parseval, `sum_k P[k]*df = sum_n (x[n]w[n])^2 / E`, a window-energy-normalized mean square. For rectangular `w[n]=1`, it is `sum x[n]^2/N`, not unnormalized total energy. PSD unit is value-unit squared per frequency unit; integrated bin mean-square has unit value-unit squared. Name the metric `TotalWindowEnergyNormalizedMeanSquare` (and each band metric `BandWindowEnergyNormalizedMeanSquare`), not physical energy. `SpectrumResult` has no input value-unit field; the API takes a caller-declared value-unit string and does not change T1.

A band uses finite bounds `0<=lower<upper<=f_Nyquist`, where theoretical Nyquist is defined from the exact declared binary64 interval as `1/(2h)` and is compared in scaled arithmetic. The identity `N*df/2` is mathematical, not an instruction to multiply rounded binary64 metadata and treat it as exact. Bin centers are the existing T1 returned centers in `SpectrumResult.FrequencyUnit`. Lower is inclusive and upper exclusive, except the final returned center is included if `upper` equals that center. For even N, the final returned center equals theoretical Nyquist; for odd N it is `floor(N/2)*df`, strictly below theoretical Nyquist. A band may therefore be within the theoretical support yet contain no returned bins; its band mean-square is available `+0`, and its relative power is available `+0` when the exact supplied-bin total is positive, even if the total metric rounds to zero. Overlapping bands are allowed. No interpolation or partial-bin weighting. Invalid/nonfinite/out-of-support bounds fail deterministically.

Total and band integrations use exponent-scaled positive sums/products; relative power uses scaled numerator/denominator ratios; centroid uses scaled weighted-mean arithmetic. Calculate only selected metrics. An unrequested unrepresentable total or band integral cannot fail a request for dominant frequency alone. Correctly rounded nonzero underflow is allowed; power/relative power/centroid are nonnegative and zero is `+0`. Warn only if supplied nonzero bins prove underflow. If T1 already returned zero bins, T5 describes those zeros without claiming the original pre-FFT quantity was nonzero. Dominant ties choose the lower bin; DC period is unavailable. Window-energy-normalized mean-square units and leakage limitations remain as previously specified. The caller supplies the value-unit label because `SpectrumResult` has none; T1 is not changed.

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

All estimates are preflight estimates of operation-owned resources, not hard process-wide caps. Do not modify T4 resource estimate v1 or T4 equality/cancellation behavior. Work units are logical sample/bin/term/result visits; fixed-limb arithmetic is a fixed per-visit cost, as T4's exact accumulator is already treated. Proposed resource-estimate versions are v1 within each new T5 algorithm. Work estimates are saturating and equality passes.

| Algorithm | Proposed work estimate shape | Retained/output memory |
|---|---|---|
| Statistics | explicit per-pass observation visits; O(N) | O(1) scratch plus fixed immutable result |
| Difference order r | validation and arithmetic visits proportional to N plus output copy | O(N) output arrays |
| Global trend | existing T2 harmonic-fit estimate v2 with p=2, plus summary passes | existing T2 output/scratch estimate plus fixed summary |
| Trailing trend | aggregate sum of per-window T2 v2 estimate plus summary; O(Nw) initial | O(N) retained metrics plus largest O(w) T2 workspace |
| Turning points | constant number of scans, O(N) | O(K) event output, O(1) scan state |
| Spectrum description | O(BK) for B bands and K bins; one total reduction plus one bin scan per band | O(B) requested band results, O(1) reduction scratch |
| Residual description | O(N) metric passes | O(1) scratch; reuse immutable residual |

Version-1 work-unit formulas:

- Statistics: `N + E*N + A*N + D*N + 2*G`, where `E` means min/max/range selected, `A` means at least one requested defined aggregate metric (mean, variance/std, RMS, or MAD), `D` means MAD selected, and `G` means net change selected. Validation is the first N; extrema share one pass; exact sum and square accumulation share one pass; MAD adds its exact-center pass; net change reads two endpoints. At N=1, undefined-only sample-variance/SD requests add no aggregate pass. Formulas use saturating arithmetic.
- Difference order r (`K=N-r`): `N + (T_r+4)*K`, with `T_1=2` and `T_2=4` exact signed term updates; the additional four units are final conversion, output write, immutable copy, and `SampledSeries` finite validation. Divided conversion is one logical conversion and does not materialize the raw numerator.
- Global trend: `T2WorkV2(N,p=2) + 2*N + 4`, with the T2 v2 estimate retained unchanged; two N passes account for source centered norm and residual norm/R-squared, plus two endpoint reads and two result visits.
- Trailing trend, `O=N-w+1`: `N + O*(T2WorkV2(w,p=2)+4*w+2)`. Per window, `2w` counts source-window copy and immutable `SampledSeries` validation, T2 v2 accounts for its own validation/fit, `2w` counts T5 source/residual metric visits, and 2 counts retained-record construction and immutable publication. The full saturated aggregate is preflighted once.
- Turning points, with `K` reported extrema: `2*N+2*K` sample/event visits for finite validation, scan, and immutable result publication.
- Spectrum description, `B` bands and `K` bins: `K + K*I_total + K*I_dominant + K*I_centroid + B*K*I_bands + 2*B*I_bands`, where `I_total=1` if total mean-square or relative-band power is selected, `I_dominant=1` if dominant frequency or period is selected, `I_centroid=1` if centroid is selected, and `I_bands=1` if absolute or relative band metrics are selected. Each is zero otherwise. Validate K bins once; relative-band selection includes a total-power denominator pass even if the total metric itself is not requested. This is O((B+1)K); no hidden sort.
- Harmonic amplitudes/frequencies/phases are already immutable T2 fields. Residual summary reuses the selected Statistics v1 formula; optional energy shares its squared-magnitude pass when possible, otherwise adds one N pass. No fit R-squared is included.

Additional memory is estimated in bytes. Statistics memory estimate version 1 is finalized as `1368+8*L(mask)`, replacing the earlier unfinalized `512+8*L(mask)` proposal; no version-2 estimate is required. `L` sums selected buffers: `S` 34 limbs when mean/range/net/MAD/central moments need exact signed accumulation; `Q` 67 limbs for RMS/central moments; `P` and `C` (two 67-limb buffers) for central product and `NQ-S^2`; `A` 34 limbs for MAD; `T` 34 limbs for exact term scratch; and one conversion buffer (67 limbs for rational/square-root outputs, otherwise 34 limbs for mean/range/net-change). A buffer is reused across requested metrics; unselected buffers are omitted. The fixed allowance is increased by 856 bytes: 664 bytes reflects the largest measured cumulative non-limb managed allocation, including the benchmark's outer timing stopwatch; 544 bytes accounts for the exact accumulator's simultaneous 34-limb term and difference stack buffers; and 160 bytes is reserved for selected underflow-warning diagnostics. The diagnostic inventory is a `NumericWarning`, the one-element source array, immutable warning storage, and the unchanged result wrapper; the 160-byte allowance is a source-based estimate, not a runtime-independent object-size guarantee. The managed-allocation measurements include the analyzer stopwatch/accumulator objects, array headers, result and `NumericResult` objects and benchmark timing overhead, but are cumulative rather than peak-live. The measured discrepancy motivated the approved adjustment and is not proof that the original formula was below peak-live memory. The approved value is an engineering estimate, not a process-wide cap or proven universal upper bound. The actual workspaces accounted for are the exact-sum accumulator, selected `Q/P/C/A/T` buffers, one conversion workspace, 34-limb accumulator stack temporaries, smaller fixed-width multiplication/conversion stack spans, result construction and warning diagnostics; production arithmetic remains fixed-width and contains no per-observation result buffer. The public selection mask and `int` count bound all estimator operands well below `long.MaxValue`; saturating add/multiply remains defensive, while the maximum-valid-count fixture verifies exact non-overflowing results rather than an unreachable saturation case. No further allowance increase is implied; report any newly discovered material discrepancy. The reviewed estimate table is:

| Metric selection | Original proposal (bytes) | Measured cumulative allocation (bytes) | Approved estimate v1 (bytes) |
|---|---:|---:|---:|
| Mean | 1,328 | 792 | 2,184 |
| Mean + RMS | 2,128 | 1,912 | 2,984 |
| Variance + SD | 3,200 | 3,032 | 4,056 |
| MAD | 1,864 | 1,944 | 2,720 |
| All | 3,472 | 3,624 | 4,328 |

Measurements were rerun after approving v1, using N=1,000,000 with deterministic ordinary-scale and mixed-scale datasets on Windows 11 Pro 10.0.26300 x64, 16 logical processors, Intel Core i7-1360P (Family 6 Model 186), .NET SDK 11.0.100 and .NET runtime 10.0.15; 3 warm-ups and 7 measured iterations, medians. Ordinary/mixed median time (ms) and throughput (observations/s) were Mean 81.199/81.800 and 12,315,362/12,224,909; Mean+RMS 87.314/90.043 and 11,452,917/11,105,743; Variance+SD 87.144/89.806 and 11,475,325/11,135,051; MAD 183.830/197.239 and 5,439,809/5,069,999; All 208.157/221.962 and 4,804,057/4,505,280. The updated harness reports both `EstimatedAdditionalMemoryBytes` and cumulative allocation per call; allocation totals were unchanged from the earlier run, while estimated values now reflect v1. Cumulative allocation is not peak-live memory, includes benchmark timing overhead, and does not prove a universal bound. Existing `NumericBudget` uses whole-MiB limits, while every valid T5.1 estimate is below one MiB, so exact memory equality and one-byte-below rejection cannot be tested through the public API. The internal estimator is tested exactly, and public budget integration tests cover the representable minimum 1 MiB acceptance and work-budget equality/rejection. Core and T4 resource contracts remain unchanged.

Preflight counts additions/multiplications with saturating wide arithmetic; overflow means over-budget. Work is compared to `NumericBudget.MaxIterations`; estimated bytes are compared to `MaxMemoryMegabytes * 1024^2`; equality is allowed. Check cancellation and elapsed time during finite validation, each major pass and before output construction/publication. Global trend uses the existing T2 fit, which checks around synchronous QR/SVD calls; those numerical library calls cannot be interrupted mid-call. Rolling trend must not reset the overall wall-clock budget for each window: check one outer stopwatch and give each fit the shared cancellation token and remaining time. No other T5 design requires a non-interruptible bulk numerical-library call. A scalar `Math.Sqrt`/`Math.SinCos`, one managed allocation, or a runtime/GC operation cannot be preempted; check at the next documented boundary. No sorting or parallel reduction is proposed.

Use checked/saturating work/memory arithmetic and equality acceptance, consistent with current conventions. Work units are pass visits, bin visits, frequency-band checks, or component visits as specified above; do not imply equal-cost instructions. Wall-clock checks use elapsed budget, never sleeps in tests. No production async APIs or hidden shared mutable state.

Stats/differences/turning/spectrum reductions are deterministic sequential loops unless review approves a reproducible parallel reduction. Existing T1 FFT and T2 numerical-provider behavior stay as-is; do not promise cross-platform bitwise equality beyond existing contracts.

### Initial versus approved-estimate benchmark comparison (F1/F2)

For each metric set, the implementation amendment benchmark was approximately 3.2–4.4 times faster than the initial recorded benchmark (typically about 3.5–4 times). Ratios below are initial median time divided by the approved-estimate rerun median time; ordinary-scale/mixed-scale order is consistent in each pair.

| Metric selection | Initial median ms | Approved-estimate rerun median ms | Ratio |
|---|---:|---:|---:|
| Mean | 309 / 303 | 81.199 / 81.800 | 3.81x / 3.70x |
| Mean + RMS | 353 / 399 | 87.314 / 90.043 | 4.04x / 4.43x |
| Variance + SD | 349 / 288 | 87.144 / 89.806 | 4.00x / 3.21x |
| MAD | 653 / 677 | 183.830 / 197.239 | 3.55x / 3.43x |
| All | 812 / 790 | 208.157 / 221.962 | 3.90x / 3.56x |

Both reports use N=1,000,000 deterministic ordinary/mixed-scale signals, 3 warm-ups and 7 measured iterations. The initial record lists Windows `10.0.26300`, 16 logical processors and CPU Family 6 Model 186, but does not disambiguate its `.NET SDK/runtime 10.0.15` label. The later report specifies Windows 11 Pro `10.0.26300`, an Intel Core i7-1360P (same family/model and logical processor count), SDK 11.0.100 and runtime 10.0.15. The SDK versions and initial OS/CPU detail are not fully matched, and run conditions were not controlled for host load or process state. Therefore these figures are not a controlled before-and-after performance comparison. No cause for the difference is established; it must not be attributed to the memory-estimate amendment. A matched rerun is optional and may be deferred to T5.6. Corrected initial throughput units are recorded in `migration-log.md` as million observations per second.

## 9. Implementation status and remaining numerical review gates

1. T5.1 design decisions, fixed-width arithmetic bounds, exact candidate/midpoint rounding, metric availability, selection, underflow, work formula and approved v1 memory formula are implemented/tested and independently accepted with no blocking findings. F9 and F10 are resolved. `FixedBinary64Math` operations are bounded fixed-width; the exact T4 accumulator remains internal. Local Release and package/consumer validation pass. Exact implementation commit `722603ec1e3bc02292d2186f0315fe8a255eb3ee` passed hosted Windows/Linux run [#45](https://github.com/MarbleTree/TensorSpace/actions/runs/45704930114); run #46 for the validation documentation commit also concluded successfully.
2. Benchmark allocation/timing methodology, the original estimates, measured cumulative allocations and final v1 estimates are tabulated in Section 8; corrected initial throughput and comparison caveats are recorded above and in the migration log. Do not infer peak-live memory from allocated bytes or treat estimates as hard limits.
3. F3 (before T5.2): document each shared fixed-width helper's supported operand sizes, destination capacity, permitted aliasing, shift assumptions and failure-state semantics before extending it. Add targeted tests for helper behavior required by T5.2; do not assume arbitrary operand layouts are supported.
4. F4 (during T5.6): add independently derived literal-bit rational and square-root rounding fixtures while preserving the BigInteger reference tests. F11 spectral boundary rounding remains a mandatory T5.5 acceptance condition.
