# T4 Smoothing — Numerical Specification

**Status:** T4.0 approved and T4.1 independently approved. T4.2 fixed-limb accumulation and nearest-even mean conversion are implemented. The independent BigInteger oracle and targeted tests report bitwise agreement with zero observed ULP error; independent numerical/implementation review remains required. Performance evidence below is from the Windows Release benchmark and does not imply a performance threshold.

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
