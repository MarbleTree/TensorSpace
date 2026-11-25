# T4 Smoothing — Numerical Specification

**Status:** T4.0 design approved. T4.1 identity has no arithmetic transformation beyond exact value reuse and positive-zero residual generation. SMA numerical strategy remains unimplemented and unvalidated; no accuracy claim is made.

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
| Exact fixed-width superaccumulator (accepted prototype direction) | Exact add/remove of finite binary64 values, no rolling drift, handles cancellation/subnormals and avoids floating intermediate overflow | More implementation complexity; fixed limb arithmetic and correctly rounded integer-mean conversion need independent review; more CPU than scalar rolling add; requires careful proven capacity bounds |

## Accepted T4.2 prototype stability strategy — validation required

Prototype a signed fixed-width exact accumulator representing every finite binary64 sample as an integer multiple of `2^-1074`. A finite double has an exact integer representation in those units; add the initial window exactly, then for each subsequent output subtract the outgoing value and add the incoming value exactly. Use a fixed-width two's-complement or rigorously bounded sign/magnitude limb representation sized for the largest supported `int` sample count (derive and unit-test the required top bit, including count growth). This yields constant-size scratch and `O(N)` sample updates, with a fixed limb-count factor; no periodic recomputation is needed for drift control.

Convert exact integer window sum divided by `w` to binary64 using explicit round-to-nearest, ties-to-even, including normal, subnormal, underflow-to-signed/unsigned zero, and exponent-boundary cases. Do not convert a huge integer to `double` and then divide if that can introduce double rounding. Reject accumulator-capacity/invariant failure as `smoothing.numerical_failure`. Since an average of finite samples is mathematically bounded by their finite max magnitude, a nonfinite average indicates an implementation defect or representational failure. Residual subtraction is performed in binary64 and must be finite; an opposite-sign extreme pair can have a mathematically unrepresentable residual and must fail atomically.

This is the accepted prototype direction, not a claim that the superaccumulator or conversion code exists or is correct. A change to this strategy requires an ADR/spec revision and explicit review. Any alternate compensated/block-recomputed method must have explicit tolerances and limitations; do not silently downgrade numerical behavior or call compensated summation exact.

Alternative scale-normalized summation may be evaluated only if its behavior is correct under mixed magnitudes and cancellation; global scaling alone is insufficient. Subnormal inputs must be retained by the exact proposed accumulator. Execution must be deterministic with fixed input/order/options and no parallel reductions or hidden state.

## Complexity and storage

For the proposed exact rolling accumulator, validation examines `N` values, initialization adds `w`, and each following output removes/adds one value and emits one mean/residual. Work is `O(N)` in sample count (fixed bounded limb work per sample), not `O(Nw)`. Working numerical state is fixed-size `O(1)`; output and residual storage are `O(N-w+1)`. Direct reference computations in tests are intentionally allowed to be `O(Nw)` for small and selected adversarial records.

The sample-operation budget is a conservative estimate, not a count of individual limb operations. T4.2 must publish its exact versioned preflight formula and bound arithmetic overflow in the estimate before implementation. Memory estimates include temporary output/residual buffers, immutable `SampledSeries` ownership copies, fixed accumulator scratch, axis/result/diagnostic overhead; they exclude input storage and process/GC overhead. See `T4-IMPLEMENTATION-PLAN.md`.

## Error and rounding behavior

- Input NaN and ±Infinity fail before arithmetic. No missing-value policy or context tolerance converts them into values.
- The exact accumulator avoids floating accumulation overflow. The averaged result is rounded once, correctly, to binary64 by the proposed conversion routine. Correct rounding is a target that must be demonstrated, not presently established.
- Residual uses the endpoint input minus rounded output; a nonfinite subtraction fails the complete operation.
- Do not clamp an output, replace NaN/Infinity, or silently use a partial window. Rounding underflow is permitted only as the correctly rounded IEEE-754 result and will be tested explicitly.
- Identity and future SMA with window size 1 preserve input bits, including signed zero and subnormals. Identity residuals are positive zero.
- For future SMA windows larger than 1, an exactly zero mathematical sum maps to positive zero. A nonzero negative mean that correctly rounds to zero maps to negative zero. The production conversion must distinguish exact zero from negative underflow.

## Independent reference and quantitative gates

Build a test-only oracle independent of production accumulator code: decode each input double into an exact rational/integer representation in separate test logic, sum each small test window exactly, divide by integer `w`, and independently round the rational to nearest-even binary64. Compare every production SMA output bitwise to this correctly rounded oracle if and only if correct rounding is implemented and independently established. Otherwise, before relaxing this gate, architecture review must approve a quantitative error contract and documented limitations.

For residuals, compute `inputEndpoint - oracleRoundedMean` in an independently expressed binary64 operation and require exact bitwise equality for finite results; separately verify nonfinite mathematical/result cases fail. Analytic constant/ramp/step and interior sinusoid checks use a mixed absolute/relative threshold: `abs(actual-reference) <= 1e-12*signalScale + 8*ulp(reference)` for ordinary non-extreme analytic fixtures, with `signalScale=max(1, max(abs(input)))` only when units/scales make that absolute floor meaningful. For subnormal/near-zero fixtures, use exact reference/ULP checks instead of a unit-sized floor. These are proposed test thresholds, not demonstrated accuracy claims; record actual worst-case errors and revise only with reviewed evidence.

The independent oracle must cover ±`double.MaxValue`, values around exponent transitions, minimum/subnormal values, cancellation (`large + opposite large + small`), alternating signs, windows of 1/N, and randomized deterministic mixtures. Long-series tests compare windows at the beginning/middle/end and report maximum ULP error/drift; do not infer safety from a short run.

## Accepted future refinement gates

- The T4.2 prototype target is a signed capacity of 2,130 bits under the int-sized input/window invariant; 34 64-bit limbs provide 2,176 bits. Independently verify the capacity proof, signed representation, and every intermediate add/remove invariant before relying on this bound.
- `BigInteger` may be evaluated for a prototype or used in the test-only independent oracle. It is not automatically selected as the production representation.
- Independently establish production round-to-nearest, ties-to-even correctness, including normal, subnormal, exact-zero, negative-underflow-to-zero, and exponent-boundary cases.
- Benchmark representative input lengths and window sizes; report measured throughput and allocations. Finalize SMA work/memory estimates before release and revise the public estimate version if the implementation differs from the planned cost model.
- T4.3 sinusoidal phase validation compares against the full complex SMA response, including positive and negative response lobes. Never assert phase at a spectral null; phase is undefined there.

## Determinism and scientific limits

Use fixed input traversal and fixed limb operations; no parallel reduction. Identity is exact value-preserving. SMA changes the signal: it attenuates frequency components and adds linear-phase delay; downstream spectral peaks/amplitudes and harmonic coefficients are not directly comparable to unsmoothed results without accounting for `H` and shortened sample count. Output axis uses local coordinates and no absolute origin. Endpoint mapping remains explicit. Smoothing is not a forecasting or missing-data operation.
