# ADR-T5-002: Define descriptive statistics and stability per metric

- **Status:** Proposed for independent T5.0 review; not accepted for implementation
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

Finite binary64 observations can have overflowing raw sums/squares, cancellation, subnormal contributions and a representable final metric. Population/sample conventions and the center for absolute deviation must be unambiguous. Existing T1 preprocessing uses scaling/compensation; T4 SMA uses a private exact fixed-limb accumulator and correctly rounded conversion.

## Decision proposed

For ordered finite `x[0..N-1]`, define mean as `sum(x)/N`, population/sample variance with denominator N/N-1 around the arithmetic mean, standard deviations as square roots, RMS as `sqrt(sum(x^2)/N)`, mean absolute deviation specifically around arithmetic mean, range as max-min, and net change as last-first. For N=1, population fields are defined (zero variance/std), sample variance/std are explicitly unavailable. Median/quantiles/MAD-about-median and higher moments are deferred.

Use a stability method matched to each operation: direct comparisons for extrema; exact or faithfully scaled accumulation plus correctly rounded division for mean; centered two-pass or scaled Welford/Chan and scaled sum-of-squares for variance/std; scaled sum-of-squares for RMS; scaled absolute deviations for MAD; exponent-scaled subtraction for range/net change. Never use raw moments `E[x^2]-E[x]^2`, naive unscaled sums/squares, arbitrary clamping, or an accuracy claim based solely on finiteness. Adopt the proposed explicit signed-zero rules in `T5-NUMERICAL-SPEC.md`, subject to review.

Reuse of T4's accumulator is conditional on a separate internal extraction/proof/regression review; its current smoothing implementation and version-1 resource formulas must not change. Otherwise, any new accumulator needs independent arithmetic/capacity proof and analytical tests.

## Alternatives

- **Naive accumulation/raw-moment variance:** reject due to avoidable overflow and catastrophic cancellation.
- **Compensated sum for every metric:** reject as a universal solution; does not by itself prevent scale loss or square overflow.
- **Exact arithmetic for every metric:** unnecessary and potentially expensive for squared moments; exact mean/short linear combinations and scaled moments have different tradeoffs.
- **Median/robust statistics initially:** defer until quantile interpolation, even-N and robust deviation definitions are reviewed.

## Consequences and unresolved questions

Metric definitions/units and minimum counts are specified. The final variance recurrence, error envelope, exact mean implementation, reuse of the private T4 primitive, and behavior for one unrepresentable metric remain independent review gates. No production code is authorized by this ADR.

## Questions for review

1. Approve two-pass centered scaled variance versus scaled Welford/Chan, including its rounding/error target?
2. Is an extracted T4 accumulator justified and safe, or should T5 use a separately proved method?
3. Are the signed-zero and nonzero-underflow policies acceptable?
