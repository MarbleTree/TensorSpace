# ADR-T4-004: Require a reviewed stable numerical strategy for trailing SMA

- **Status:** Accepted as the T4.2 prototype strategy; correctness and performance validation remain mandatory
- **Date:** 2026-11-24
- **Decision owner:** TensorSpace architecture review

## Context

A naive rolling floating sum is O(N) but can drift, lose low-order terms under cancellation, and overflow in the intermediate sum although the average is finite. Global scaling can underflow small terms that become significant after cancellation of large terms. Direct summation costs O(Nw) and is also vulnerable to intermediate overflow/cancellation. Existing preprocessing uses scaling and compensated accumulation, but that is not an exact rolling-sum guarantee.

## Decision

Prototype a signed fixed-width exact superaccumulator representing finite binary64 values in units of `2^-1074`. Initialize one window exactly; slide by exact subtraction of the outgoing value and addition of the incoming value. Derive and prove limb capacity for the maximum supported input count. Convert exact sum divided by w to binary64 with explicitly implemented round-to-nearest, ties-to-even, including normal/subnormal/underflow cases. Use deterministic sequential updates, fixed scratch, and O(N) sample traversal. Check endpoint residual subtraction for finiteness and fail atomically on overflow.

This is the accepted prototype direction, not a claim of implemented correctness or measured performance. T4.2 targets 2,130 signed bits under the int-sized input invariant; 34 64-bit limbs provide 2,176 bits. T4.2 must independently verify the capacity proof and intermediate update invariants, validate against a separate exact reference, benchmark representative sizes, and report evidence before any accuracy statement. BigInteger may be evaluated as a prototype or oracle. If the design changes to compensated or periodically recomputed floating sums, revise this ADR/spec first and establish an explicit quantitative error bound across mixed-scale cancellation and long records.

## Consequences

- Avoids rolling accumulation drift and intermediate floating summation overflow, in exchange for fixed multi-limb work and careful rational rounding implementation.
- Working state is bounded and small relative to output arrays; operation is O(N) with a fixed limb-width factor.
- Residuals can still be mathematically unrepresentable as binary64 and must return `smoothing.numerical_failure`.
- Correctly rounded means remain an unverified target until implementation, independent oracle tests, and review succeed.

## Alternatives

- Naive rolling sum: rejected as inadequate for stated extreme/cancellation requirements.
- Compensated rolling sum alone: not exact and not a proof against drift, overflow, or scale loss.
- Global scale only: rejected due to possible underflow of small terms before later cancellation.
- Direct-window summation as production: rejected for O(Nw) cost and the same finite-range issues; retained as one independent reference for ordinary cases.
- Periodic recomputation: may bound drift but does not by itself address extreme-range addition and cancellation; acceptable only with a separately justified robust accumulator and measured error contract.
