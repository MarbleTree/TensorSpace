# T4 Smoothing — Numerical Specification

**Status:** T4.0/T4.1 are approved. T4.2 commit `6f816be0af597a5791940944530fed6dc37590dd` passed independent numerical and implementation review. T4.3 validates the accepted accumulator through analytical smoothing, FFT, harmonic fitting, evaluation, and serialization without changing production numerical code. Focused integration and example measurements are recorded below; complete Release, package, and Windows/Linux CI evidence remains pending. Performance evidence below is from the Windows Release benchmark and does not imply a performance threshold.

## Definition and response

For finite real `x[n]`, positive integer `w`, and `j=0..N-w`, trailing SMA is `y[j]=(1/w) sum(r=0..w-1, x[j+r])`. It is right-endpoint labeled at original input index `n=j+w-1`. Residual is `e[j]=x[j+w-1]-y[j]`. There is no padding, and only complete windows are valid. The output interval and value units are unchanged; output count is `N-w+1`.

For angular frequency `ω` radians/sample, the LTI boxcar transfer function is

`H(e^(iω)) = (1/w) sum(r=0..w-1, e^(-iωr)) = e^(-iω(w-1)/2) * sin(wω/2)/(w*sin(ω/2))`.

At removable singularities use the finite-sum limit. Magnitude is `|sin(wω/2)/(w sin(ω/2))|`. Nulls occur at `ω=2πm/w` where the denominator is nonzero. The ideal linear-phase delay is `(w-1)/2` samples wherever the response is nonzero and phase is differentiable; phase jumps at response zeros. Endpoint labeling does not remove this signal delay: a sinusoid at endpoint `n` is attenuated by `|H|` and delayed by `(w-1)/2` samples. For `w=1`, `H=1` and delay is zero. At Nyquist for even `w`, the alternating component is a null. These equations assume infinite/interior uniform input; finite output is restricted to valid complete windows.

## Numerical method options

| Method | Advantages | Risks/limitations |
|---|---|---|
| Re-sum each window directly | Simple, easy to audit; each window independent; no accumulated rolling drift | `O(Nw)`; direct sums can overflow although the average is finite; order-dependent cancellation; large-window cost |
| Naive rolling sum `s += incoming - outgoing` | `O(N)` and small scratch | Error accumulates with output length; update cancellation; sum can overflow; periodic correction does not itself solve overflow or extreme cancellation |
| Compensated rolling updates | `O(N)`, better low-order retention in add/remove updates | Kahan/Neumaier compensation is not exact; subtract/add order and compensation state can drift; compensation does not guarantee representable intermediate sum or recover terms lost to scale underflow |
| Globally scaled compensated rolling sum | Avoids sum overflow for inputs with similar scales | Dividing tiny terms by global maximum can underflow to zero; if large opposite terms later cancel, lost small contributions can determine the correct answer |
| Periodically re-summed rolling windows | Bounds some drift; deterministic checkpoint reset | Worst-case cost becomes `O(N + (N/w)w)` if recomputing every `w` outputs, still linear; local resummation remains vulnerable to overflow/cancellation unless it uses a robust accumulator |
| Exact fixed-width superaccumulator (implemented) | Exact add/remove of finite binary64 values, no rolling drift, handles cancellation/subnormals and avoids floating intermediate overflow | More implementation complexity and a large fixed-limb constant; independent review of conversion and capacity/update proofs remains required; slower than a naive rolling baseline |

## Implemented T4.2 exact accumulation and capacity proof

The production accumulator is signed-magnitude fixed-width storage with 34 little-endian 64-bit limbs. Each finite binary64 is decoded into an exact integer multiple of `2^-1074`: subnormals use the fraction field at shift zero; normals add the hidden significand bit and shift by exponent-field minus one. The initial window is added exactly. Each later window removes its outgoing sample before adding the incoming sample, so every intermediate state contains no more than `w` active terms. Sign/magnitude add, subtract, compare, carry, and borrow operations are deterministic and use no floating arithmetic.

Capacity proof: `double.MaxValue` is `(2^53-1)*2^2045` units of `2^-1074`, with bit length 2,098. Since `w <= N <= int.MaxValue < 2^31`, the absolute sum of at most `w` terms is strictly less than `2^2129`; therefore 2,129 magnitude bits suffice, with the sign represented separately. The implementation allocates 34 limbs = 2,176 magnitude bits, exceeding the specified 2,130-bit signed capacity. Initialization cannot exceed `w` terms; each rolling update first reduces the active count from `w` to `w-1`, then restores it to `w`. Tests independently decode the accumulator into BigInteger units and exercise maximum-magnitude bounds, multi-limb carry/borrow, cancellation, and active counts. The invariant depends on remove-before-add and the validated `w <= N <= int.MaxValue` contract.

Mean conversion divides the exact nonnegative magnitude by `w` into integer quotient `q` and remainder `r`, then rounds the exact rational `(q+r/w)*2^-1074` directly. If `q` fits in 53 bits, the quotient remainder determines ties-to-even at the integer-unit resolution; otherwise the converter retains the top 53 bits and uses the next bit, all lower quotient bits, and `r != 0` as guard/sticky information. This avoids converting the large integer sum to binary64 before division and handles subnormal/normal transitions, carry into the next exponent, exact cancellation, and signed underflow-to-zero. The converter has no path to a nonfinite mean for a valid finite-window average; conversion/invariant failure maps to `smoothing.numerical_failure`.

The exact accumulator, converter, and proof are implemented, but evidence is bounded rather than exhaustive: independent BigInteger rational-oracle comparisons report zero bit mismatches for the recorded analytical, boundary, deterministic randomized, and selected long-series cases. Independent numerical/implementation review remains required. A change to the strategy requires an ADR/spec revision and explicit review. Any alternate compensated/block-recomputed method must have explicit tolerances and limitations; do not silently downgrade numerical behavior or call compensated summation exact.

Alternative scale-normalized summation is not used; global scaling alone is insufficient under mixed magnitudes and cancellation. The implemented exact accumulator retains subnormal inputs. Execution is deterministic with fixed input/order/options and no parallel reductions or hidden state.

## Complexity and storage

For the implemented exact rolling accumulator, validation examines `N` values, initialization adds `w`, and each following output removes/adds one value and emits one mean/residual. Work is `O(N)` in sample count (fixed bounded limb work per sample), not `O(Nw)`. Working numerical state is fixed-size `O(1)`; output and residual storage are `O(N-w+1)`. Direct reference computations in tests are intentionally allowed to be `O(Nw)` for small and selected adversarial records.

The version-1 sample-visit budget is `8*N` for `w=1`, and `N+U+8*O` for `w>1`, where `O=N-w+1` and `U=w+2*(O-1)`. It counts validation visits, each accumulator add/remove, each mean conversion, residual/output work, and output-series copy/validation visits; it is a deterministic coarse operation estimate, not a CPU-instruction bound. Each fixed-limb update/conversion visit can inspect up to four 34-limb passes (136 limb visits), so actual time is approximately linear in N with a constant implementation-dependent factor. The version-1 additional-memory estimate is `32*O+2048` bytes, including temporary output/residual buffers, immutable `SampledSeries` ownership copies, fixed accumulator/conversion scratch, axis/result/diagnostic overhead; it excludes input storage and process/GC overhead. Estimates use saturating arithmetic, are not process-wide enforcement, and are checked before output allocation; exact budget equality succeeds. See `T4-IMPLEMENTATION-PLAN.md`.

## Error and rounding behavior

- Input NaN and ±Infinity fail before arithmetic. No missing-value policy or context tolerance converts them into values.
- The exact accumulator avoids floating accumulation overflow. The averaged result is rounded once, ties-to-even, by the implemented integer-rational converter; targeted independent oracle tests pass bit-for-bit. The proof and test scope are stated above; independent review remains pending.
- Residual uses the endpoint input minus rounded output; a nonfinite subtraction fails the complete operation.
- Do not clamp an output, replace NaN/Infinity, or silently use a partial window. Rounding underflow is permitted only as the correctly rounded IEEE-754 result and is covered by the independent oracle tests.
- Identity and SMA with window size 1 preserve input bits, including signed zero and subnormals. Identity residuals are positive zero.
- For SMA windows larger than 1, an exactly zero mathematical sum maps to positive zero. A nonzero negative mean that correctly rounds to zero maps to negative zero. The converter distinguishes exact zero from negative underflow.

## Independent reference and quantitative gates

The test-only oracle is independent of production accumulator and conversion code: it decodes each input double into exact integer units, sums each window directly, divides by integer `w`, and independently rounds the rational to nearest-even binary64. Production results are required to match bitwise. This is independently derived reference validation, not exhaustive proof over all binary64 arrays; retain oracle tests and independent review for changes to either implementation.

For residuals, compute `inputEndpoint - oracleRoundedMean` in an independently expressed binary64 operation and require exact bitwise equality for finite results; separately verify nonfinite mathematical/result cases fail. Analytic constant/ramp/step and interior sinusoid checks use a mixed absolute/relative threshold: `abs(actual-reference) <= 1e-12*signalScale + 8*ulp(reference)` for ordinary non-extreme analytic fixtures, with `signalScale=max(1, max(abs(input)))` only when units/scales make that absolute floor meaningful. For subnormal/near-zero fixtures, use exact reference/ULP checks instead of a unit-sized floor. These are proposed test thresholds, not demonstrated accuracy claims; record actual worst-case errors and revise only with reviewed evidence.

Validation covers ±`double.MaxValue`, representable means whose naive sums overflow, exponent transitions, minimum/subnormal values and means, positive/negative zero, ties-to-even at subnormal and normal boundaries, cancellation (`large + opposite large + small`), alternating signs, windows of 1/N, 300 deterministic random finite input series, 3,000 deterministic random accumulator-to-mean cases, and selected windows at the beginning/middle/end of a 100,000-sample rolling record. All compared output bits matched the independent reference (0 mismatches; maximum observed ULP error 0). Expected residual overflow cases fail with `smoothing.numerical_failure`. These are measured test results, not exhaustive enumeration of all possible windows.

## Release benchmark results

Windows Release benchmark host: Windows 11 Pro `10.0.26300`, x64; LG Electronics `16Z90R-A.ADC8U1`, Intel 13th Gen Core i7-1360P (12 cores/16 logical processors), 32 GiB RAM. Target runtime: .NET 10.0.15; SDK used: 11.0.100. Data are deterministic moderate-scale sinusoid mixtures. Each case had 3 warm-ups and 7 timed executions; median elapsed time and managed bytes allocated per call (measured with `GC.GetAllocatedBytesForCurrentThread`) are reported. Throughput is output samples divided by median elapsed time. The baseline uses a naive double rolling sum, calculates means/residuals, and constructs both output `SampledSeries`; it is performance context only and omits the production cancellation/time/budget checks and diagnostics.

| N | w | Exact SMA median (ms) | Exact throughput (outputs/s) | Exact allocated bytes | Rolling baseline median (ms) | Baseline throughput (outputs/s) | Baseline allocated bytes |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 2 | 3.582 | 278,887 | 33,320 | 0.057 | 17,650,177 | 32,968 |
| 1,000 | 3 | 3.616 | 275,965 | 33,288 | 0.036 | 28,033,708 | 32,936 |
| 1,000 | 5 | 3.445 | 289,131 | 33,224 | 0.037 | 26,918,919 | 32,872 |
| 10,000 | 2 | 4.551 | 2,197,100 | 321,320 | 0.077 | 129,186,047 | 320,968 |
| 10,000 | 5 | 3.902 | 2,561,829 | 321,224 | 0.070 | 143,209,169 | 320,872 |
| 10,000 | 20 | 3.879 | 2,573,152 | 320,744 | 0.062 | 159,696,000 | 320,392 |
| 10,000 | 100 | 4.093 | 2,418,831 | 318,184 | 0.058 | 169,537,671 | 317,832 |
| 100,000 | 2 | 37.516 | 2,665,496 | 3,201,320 | 0.775 | 128,981,040 | 3,200,968 |
| 100,000 | 5 | 39.278 | 2,545,840 | 3,201,224 | 0.756 | 132,322,350 | 3,200,872 |
| 100,000 | 100 | 39.054 | 2,558,042 | 3,198,184 | 0.710 | 140,784,949 | 3,197,832 |
| 100,000 | 1,000 | 37.553 | 2,636,309 | 3,169,384 | 0.787 | 125,715,556 | 3,169,032 |
| 1,000,000 | 2 | 361.997 | 2,762,449 | 32,001,320 | 7.314 | 136,733,301 | 32,000,968 |
| 1,000,000 | 5 | 381.215 | 2,623,182 | 32,001,224 | 6.525 | 153,258,441 | 32,000,872 |
| 1,000,000 | 100 | 385.285 | 2,595,227 | 31,998,184 | 7.536 | 132,690,297 | 31,997,832 |
| 1,000,000 | 1,000 | 385.771 | 2,589,620 | 31,969,384 | 7.261 | 137,582,598 | 31,969,032 |

For larger records, throughput is approximately 2.5–2.8 million outputs/s and scales with N with only modest observed dependence on w, consistent with the fixed-limb `O(N)` design. The exact strategy is roughly 50–60 times slower than this deliberately simple baseline at 100k–1M samples, with a larger ratio at tiny sizes due to fixed per-call/cancellation/budget/metadata overhead. Allocation tracks the required two output buffers plus immutable copies at about 32 bytes/output; exact SMA adds about 352 measured bytes/call over the baseline. This overhead is significant and is recorded for review; no arbitrary performance threshold was imposed. These measurements are machine/runtime-specific and should be repeated on Linux/CI-class hardware before performance generalization.

## Accepted future refinement gates

- The T4.2 implementation uses a signed 2,130-bit bound and 34 64-bit limbs (2,176 bits); see the explicit derivation and tested active-count/update invariants above. Independent numerical review must verify the proof and implementation.
- `BigInteger` may be evaluated for a prototype or used in the test-only independent oracle. It is not automatically selected as the production representation.
- Production round-to-nearest, ties-to-even conversion passed the independent reference tests, including normal, subnormal, exact-zero, negative-underflow-to-zero, and exponent-boundary cases; independent review remains required.
- Representative input lengths/window sizes were benchmarked and version-1 SMA work/memory estimates finalized. Revisit estimates/versioning if implementation changes.
- T4.3 sinusoidal phase validation compares against the full complex SMA response, including positive and negative response lobes. Never assert phase at a spectral null; phase is undefined there.

## Determinism and scientific limits

Use fixed input traversal and fixed limb operations; no parallel reduction. Identity is exact value-preserving. SMA changes the signal: it attenuates frequency components and adds linear-phase delay; downstream spectral peaks/amplitudes and harmonic coefficients are not directly comparable to unsmoothed results without accounting for `H` and shortened sample count. Output axis uses local coordinates and no absolute origin. Endpoint mapping remains explicit. Smoothing is not a forecasting or missing-data operation.

## T4.3 analytical and integration evidence

### Analytical fixture and tolerances

The focused scientific tests use deterministic binary64 tones `x[n]=A*cos(2*pi*f*n+phi)` with output count 256, amplitude `A=1.7` (negative-lobe tests use `1.25`), phase `phi=0.37` (negative-lobe fixture `-0.42`), and coherent frequencies `f=k/256`. For each window in `{1,2,3,5,11,16,31}`, the first coherent positive response lobe with `|sin(pi*w*f)/(w*sin(pi*f))|>0.05` is tested; for `{3,5,11,16,31}`, the first negative lobe meeting the same magnitude bound is tested. For the negative-lobe test, the response's real finite-sum factor is negative and the complex phase includes its additional pi shift. The expected local centered phase includes the output endpoint offset and center; no phase is asserted for null fixtures.

Expectations are derived independently using `R=sin(pi*w*f)/(w*sin(pi*f))`, `H=R*(cos(pi*f*(w-1))-i*sin(pi*f*(w-1)))`, expected amplitude `A*sqrt(Re(H)^2+Im(H)^2)`, and expected centered model phase `wrap(2*pi*f*(w-1+(O-1)/2)+phi+arg(H))`. The test's response calculation does not call the production smoother. The absolute amplitude/phase bound is `2e-12` for the unit-scale fixtures, justified by the existing analytic comparison target (`1e-12*signalScale + 8 ulp`) and the independent binary64 tone generation plus QR harmonic-fit rounding. The coherent FFT attenuation comparison uses the same limit. The null amplitude limit is `2e-12`; phase is undefined at nulls. Even-window Nyquist cancellation is asserted at exact output zero, with the exact accumulator's positive-zero behavior. No tolerance was relaxed after test execution.

Additional analytical values use SMA-3: constant `[4,4,4,4,4]` yields `[4,4,4]` with zero residual; ramp `[0,2,4,6,8]` yields `[2,4,6]` and endpoint residual `[2,2,2]`; impulse `[0,0,12,0,0]` yields `[4,4,4]`, residual `[8,-4,-4]`; step `[0,0,9,9,9]` yields `[3,6,9]`, residual `[6,3,0]`. These pin endpoint labeling, warm-up, and endpoint subtraction.

### FFT methodology and measurement

The FFT isolation fixture has input `N=256`, SMA-5 output `O=252`, coherent tone `A=2.4`, `f=7/252`, phase `0.23`, and `dt=0.25 seconds`. The smoothed output is compared with the equally sized original endpoint record `x[4..255]`. Both are analyzed with a rectangular window and the same bin `k=7`, so their resolution is exactly `1/(252*0.25)=1/63` cycles/second; the amplitude ratio isolates the filter response rather than comparing unequal FFT bins or record lengths. The separately tested shortened FFT uses its own `N-w+1` count and resolution. A spectral bin from a noncoherent multitone finite record is only descriptive: leakage, rectangular-window response, and bin mismatch are not misreported as pure-tone filter attenuation.

| Fixture | Independent expected | Public-API measurement | Error |
|---|---:|---:|---:|
| Coherent SMA-5 FFT attenuation, `f=7/252`, `dt=0.5 s` | `|H|=0.9698001495192465` | Same-length public FFT amplitude ratio `0.9698001495192461` | Absolute error `4.440892098500626e-16`; relative error `4.579182732341384e-16`. |
| Output resolution, `O=252`, `dt=0.5 s` | `1/126 = 0.007936507936507936` cycles/s | Both aligned spectra report `0.007936507936507936` cycles/s | Exact same-length comparison; no assumption that original N=256 bins match. |
| Additional estimator unit fixture, `O=252`, `dt=0.25 s` | `1/63 = 0.015873015873015872` cycles/s | Both aligned spectra report `1/63` cycles/s | Confirmed by the focused integration test; coherent same-bin ratio agrees with `|H|` within `2e-12`. |

Identity and SMA-1 are also compared bin-by-bin through the public FFT API; sample count and frequency resolution match, and amplitudes/PSD agree to 13/12 decimal places. The integration tests verify original input immutability, unchanged interval/units, output count, and changed-record FFT resolution.

### Reproducible consumer run

`samples/TensorSpace.Scientific.Smoothing.Consumer` uses `N=100`, `dt=0.5 seconds`, baseline 1.25, centered trend slope 0.012/sample, and tones `(A,f,phi)=(1.4,0.04,0.31)`, `(0.65,0.18,-0.22)`, and deterministic perturbation `(0.025,0.27,0.51)`. It executes identity, SMA-2, SMA-3, SMA-5 through public APIs and serializes/restores the SMA-5 model. On the recorded run, maximum component amplitude error against the independent response expectation was `6.661338147750939e-16`; maximum wrapped phase error was `6.755707104844078e-14`; largest reconstruction RMS was `3.240705123665367e-15`. These are measured results for this fixture, not general guarantees. At SMA-5, output count 96, local center 47.5, offset 4, original-coordinate center 51.5, and theoretical delay 2 samples. The JSON snapshot restores training count 96 and local center 47.5; its output does not store smoothing metadata.

Representative SMA-5 fitted harmonic values from that run:

| Tone | `H` (real, imaginary) | Expected amplitude | Measured fit amplitude | Absolute error | Relative error | Expected centered phase | Measured phase | Wrapped phase error |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| low, `f=0.04` | `(0.8219370527145805,-0.4518637185394548)` | `1.313138311056597` | `1.3131383110565977` | `6.661338147750939e-16` | `5.072e-16` | `0.18433629385640898` | `0.18433629385640807` | `9.159339953157541e-16` |
| high, `f=0.18` | `(-0.07352183477959458,-0.08887263146965307)` | `0.07497237847225958` | `0.0749723784722594` | `1.8041124150158794e-16` | `2.406e-15` | `-0.7854866776461642` | `-0.7854866776461652` | `9.992007221626409e-16` |
| perturbation, `f=0.27` | `(0.2301029676071212,-0.05908040047261743)` | `0.0059391639469293525` | `0.005939163946929655` | `3.0270924655795284e-16` | `5.097e-14` | `-0.3382300164692288` | `-0.33823001646929635` | `6.755707104844078e-14` |

The relative errors are amplitude absolute error divided by expected amplitude; phase error is wrapped in radians. SMA-5 aligned residual RMS was `0.6879078657522498`, with maximum absolute residual `1.3231571257815538`. The residual's fitted low/high/perturbation amplitudes were respectively `0.6799551289044125`, `0.7001762691798012`, and `0.01930401406131894`; it contains structured signal and is not classified as noise. The measured nearest-FFT-bin amplitudes in the same example are deliberately not used to estimate the analytic attenuation because its lengths/frequencies are noncoherent and multiple tones leak between bins.

### Harmonic coordinates, persistence, residuals, and causality

For `N=100,w=5`, public-API integration confirms output `N=96`, valid endpoints `4..99`, offset 4, local training center 47.5, and mapped original center 51.5. Model snapshots/evaluators retain transformed local coordinates; consumers apply `originalIndex=localIndex+offset` and inverse mapping explicitly. Fractional local evaluation at 47.5 is supported. Local 96 maps to original index 100 but is out of the model's `[0,95]` training interval; default evaluation rejects it and the existing explicit extrapolation option succeeds with the existing warning. No delay compensation is performed. Evaluation before/after JSON roundtrip agrees, and snapshots do not claim original-input coordinates or contain smoothing fields.

Residual tests verify exact binary64 subtraction `input[j+w-1]-smoothed[j]`, output-aligned count/interval/units, and reconstruction within a tolerance based on binary64 subtraction/addition; bitwise reconstruction is not required. Prefix tests compare bit patterns for successful identity, SMA-1, SMA-2, SMA-3, SMA-5, and SMA-11 operations across ordinary, mixed-scale, subnormal, and signed-zero fixtures. Appending or changing future values preserves every prior valid smoothed and residual bit. This does not bypass all-or-nothing input/execution failure behavior.

### Resource-accounting decision and T4.4 review items

SMA work-budget units represent versioned logical algorithm operations, not equivalent scalar arithmetic. Initialization/sliding updates and exact integer division/rounding can visit up to 34 limbs per pass and four passes (136 64-bit limb visits), with carry/borrow propagation across limbs. Correctly rounded mean conversion includes exact integer division, quotient/remainder handling, guard/sticky-bit selection, ties-to-even, and subnormal/normal exponent handling. The `32*O+2048`-byte additional estimate accounts for two temporary `double[O]` buffers, two immutable output copies, accumulator/conversion scratch, and fixed result/axis overhead. It excludes input/runtime/GC overhead and is an estimate checked before allocation, not a hard runtime/process limit. Version-1 formula and behavior are unchanged. T4.4 should evaluate whether the current logical-unit formula is sufficiently conservative in view of fixed-limb operation cost; no silent formula adjustment or approximate SMA path is authorized.

T4.4 must retain the separately documented exact-bit rounding fixtures, halfway boundary cases (above/below and negative), non-power-of-two windows, significand carry across exponents, reproducible benchmark harness, final work/memory review, clean external NuGet consumer, and final Windows/Linux release validation. Provisional independent review additionally records these nonblocking T4.4 test/documentation items: direct FFT attenuation fixtures for SMA-2 and SMA-3 plus a spectral-null fixture; direct original-versus-smoothed harmonic-fit comparisons transformed to a common original-coordinate reference; automated residual harmonic amplitude and phase assertions against the complex response `1-H(f)`; and explicit fixture-specific analytical tolerances. These are backlog only and are not implemented in T4.3.
