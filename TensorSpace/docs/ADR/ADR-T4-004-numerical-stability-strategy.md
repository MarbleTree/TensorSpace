# ADR-T4-004: Require a reviewed stable numerical strategy for trailing SMA

- **Status:** Implemented for T4.2 and retained through T4.4; independently approved, version-1 resource estimates retained
- **Date:** 2026-11-24
- **Decision owner:** TensorSpace architecture review

## Context

A naive rolling floating sum is O(N) but can drift, lose low-order terms under cancellation, and overflow in the intermediate sum although the average is finite. Global scaling can underflow small terms that become significant after cancellation of large terms. Direct summation costs O(Nw) and is also vulnerable to intermediate overflow/cancellation. Existing preprocessing uses scaling and compensated accumulation, but that is not an exact rolling-sum guarantee.

## Decision

Prototype a signed fixed-width exact superaccumulator representing finite binary64 values in units of `2^-1074`. Initialize one window exactly; slide by exact subtraction of the outgoing value and addition of the incoming value. Derive and prove limb capacity for the maximum supported input count. Convert exact sum divided by w to binary64 with explicitly implemented round-to-nearest, ties-to-even, including normal/subnormal/underflow cases. Use deterministic sequential updates, fixed scratch, and O(N) sample traversal. Check endpoint residual subtraction for finiteness and fail atomically on overflow.

The T4.2 implementation uses 34 64-bit sign/magnitude limbs (2,176 magnitude bits) and a separate test-only BigInteger rational oracle. `double.MaxValue` requires 2,098 magnitude bits in `2^-1074` units. Under `w <= N <= int.MaxValue`, the absolute active-window sum is strictly less than `2^2129`; 2,130 signed-capacity bits suffice, with sign represented separately. Remove-before-add preserves the maximum-`w` active-window invariant. Targeted capacity, carry/borrow, cancellation, and active-count tests pass. Production mean conversion uses fixed-limb division and quotient/remainder guard/sticky information for round-to-nearest, ties-to-even; independent analytical, randomized, boundary, and selected long-window oracle comparisons report bitwise agreement, with 0 observed ULP error. This finite test set is not exhaustive enumeration. Requested Windows Release benchmarks and version-1 budget formulas are recorded in the numerical specification. The T4.2 implementation commit passed independent numerical and implementation review; T4.3 is authorized. Any change to the accumulator or rounding strategy requires revising this ADR/spec and explicit review.

## Consequences

- Avoids rolling accumulation drift and intermediate floating summation overflow, in exchange for fixed multi-limb work and careful rational rounding implementation.
- Working state is bounded and small relative to output arrays; operation is O(N) with a fixed limb-width factor.
- SMA `MaxIterations` work units are versioned logical algorithm-operation units, not equivalent scalar arithmetic operations or an instruction count. One update/conversion visit can require up to four 34-limb passes (136 64-bit limb visits), including carry/borrow propagation and integer division/rounding. Independent T4.4 review verified the current loops and approved retaining work and memory estimate version 1. Additional-memory estimates include temporary buffers and immutable output copies but are not hard process/runtime limits.
- Residuals can still be mathematically unrepresentable as binary64 and must return `smoothing.numerical_failure`.
- Correctly rounded means are implemented and agree with independent reference tests; exhaustive correctness is not claimed. Independent T4.4 numerical, architectural, and release review passed.
- T4.4 added hard-coded binary64 fixtures derived independently of the BigInteger oracle and retained all oracle/randomized checks. No accumulator, converter, public API, or resource-budget formula changed. The benchmark found SMA v1's estimate 696 bytes above cumulative per-call allocation and Identity v1's estimate 656 bytes below cumulative per-call allocation on the recorded host. Cumulative allocation is not peak additional live memory, so this does not establish a peak-live-memory under-estimate. Independent review approves retaining both version-1 estimates; Identity v2 (`16*N+2048`) is deferred, not approved or implemented.

## Alternatives

- Naive rolling sum: rejected as inadequate for stated extreme/cancellation requirements.
- Compensated rolling sum alone: not exact and not a proof against drift, overflow, or scale loss.
- Global scale only: rejected due to possible underflow of small terms before later cancellation.
- Direct-window summation as production: rejected for O(Nw) cost and the same finite-range issues; retained as one independent reference for ordinary cases.
- Periodic recomputation: may bound drift but does not by itself address extreme-range addition and cancellation; acceptable only with a separately justified robust accumulator and measured error contract.
