# ADR-T5-002: Define descriptive statistics and stability per metric

- **Status:** Accepted T5.0 design decision; final T5.0 approval remains pending and implementation is not authorized
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

Finite binary64 observations can have overflowing raw sums/squares, cancellation, subnormal contributions and a representable final metric. Population/sample conventions and the center for absolute deviation must be unambiguous. Existing T1 preprocessing uses scaling/compensation; T4 SMA uses a private exact fixed-limb accumulator and correctly rounded conversion.

## Decision proposed

For ordered finite `x[0..N-1]`, define mean as `sum(x)/N`, population/sample variance with denominator N/N-1 around the arithmetic mean, standard deviations as square roots, RMS as `sqrt(sum(x^2)/N)`, mean absolute deviation specifically around arithmetic mean, range as max-min, and net change as last-first. For N=1, population fields are defined (zero variance/std), sample variance/std are explicitly unavailable. Median/quantiles/MAD-about-median and higher moments are deferred.

Extract T4's 34-limb exact accumulator and correctly-rounded mean converter into internal `TensorSpace.SignalProcessing.Numerics`; no public accumulator. Preserve T4 arithmetic, zero/sign semantics, cancellation checkpoints, exact-bit regression fixtures, and resource formulas v1. The mean is exact integer-unit accumulation followed by nearest/ties-to-even conversion.

For variance, represent each finite `x[i]` as exact integer units `u[i]=x[i]*2^1074`; form `S=sum(u)`, `Q=sum(u^2)`, `C=NQ-S^2`. Population/sample variance are `C/N^2*2^-2148` and `C/[N(N-1)]*2^-2148`. This is exact centering about the mathematical mean, not the rounded binary64 mean, and does not subtract rounded raw moments. Mean absolute deviation uses exact `A=sum(abs(N*u[i]-S))` and `A/N^2*2^-1074`. Standard deviation and RMS use exponent-scaled rational square-root conversion directly from exact nonnegative sums; never round variance first. Range/net change use exact dyadic subtraction.

For N up to `int.MaxValue`, require proved capacities of 34 limbs (2176 bits) for exact sum and 67 limbs (4288 bits) for sum-of-squares/central numerator. Overflow checks fail explicitly; no truncation. Mandatory fixture `[9007199254740992, 9007199254740994]` has exact mean `9007199254740993`, rounded mean `9007199254740992`, population/sample variance `1`/`2`, and population/sample standard deviation `1`/`sqrt(2)`.

Never use raw-moment floating subtraction, naive unscaled sums/squares, arbitrary clamping, or accuracy claims based only on finiteness. Use the signed-zero and correctly-rounded-underflow rules in `T5-NUMERICAL-SPEC.md`.

## Alternatives

- **Naive accumulation/raw-moment variance:** reject due to avoidable overflow and catastrophic cancellation.
- **Compensated sum for every metric:** reject as a universal solution; does not by itself prevent scale loss or square overflow.
- **Rounded-mean centered pass:** rejected; it gives an incorrect variance for the mandatory adjacent-large-values fixture.
- **Shifted-coordinate or scaled Welford/Chan variance:** considered but not selected; they require additional error bounds and still need a center representation that preserves the exact rational mean.
- **Exact rational central moments:** selected for deterministic cancellation behavior; fixed-width capacities and conversion code require independent proof and rational tests.
- **Median/robust statistics initially:** defer until quantile interpolation, even-N and robust deviation definitions are reviewed.

## Consequences and unresolved questions

Metric definitions/units, exact method, minimum counts, per-metric selection/availability, underflow, and all-or-nothing overflow behavior are specified. T5.1 implementation remains gated on limb-bound proof, correct rational/square-root rounding, independent rational references, exact-bit T4 regressions, and selection-dependent resource tests. No production code is authorized by this ADR.

## Questions for review

1. Prove 34-/67-limb capacities and rational conversion bounds for every finite `SampledSeries` length.
2. Verify extraction leaves T4 bit patterns, cancellation order, resource v1, and all regression tests unchanged.
3. Validate correctly rounded underflow and signed-zero behavior against independent rational/bit-level oracles.
