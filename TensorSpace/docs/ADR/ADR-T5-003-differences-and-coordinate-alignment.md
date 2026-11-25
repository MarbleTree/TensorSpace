# ADR-T5-003: Use causal backward differences with explicit alignment

- **Status:** Accepted T5.0 design decision; final T5.0 approval remains pending and implementation is not authorized
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

A finite difference is not an exact derivative. Stencils have different sample requirements, edge counts, mathematical locations and future-data requirements. T4 trailing SMA already shortens results and records output-to-input endpoint offset because Core `TimeAxis` has no origin.

## Decision proposed

Start with four separately named backward operations: raw first, first divided, raw second, and second divided. First order requires N>=2 and emits N-1; second requires N>=3 and emits N-2. Emit complete results only, no padding. Label first estimate at interval midpoint `i-1/2` and availability/right endpoint `i`; label second estimate at center `i-1` and availability/right endpoint `i`. Carry raw and derivative units separately. State truncation and high-frequency noise amplification explicitly.

Use the shared internal exact dyadic accumulator for raw short combinations before one final conversion. First difference adds `x[i]` and subtracts `x[i-1]`; second adds `x[i]` and `x[i-2]` then subtracts `x[i-1]` twice. Divided methods convert this exact signed integer-unit numerator directly by the exact binary64 `h^r` with exponent-separated rational conversion; they must not first materialize a raw `double` numerator or `h^r`. Round nearest/ties-to-even, fail on final overflow, and permit correctly rounded nonzero underflow with its sign.

Mandatory second-difference fixture `[2^1023, 2^-1074, -2^1023]` yields exact `-2^-1073`; an exponent-scaling strategy that drops the middle subnormal is incorrect.

Each result reports its local-output-to-input endpoint offset and mathematical/availability coordinate offsets. Consumers compose that offset with T4 `SmoothingDiagnostics.OutputToInputIndexOffset` by integer addition. Do not change Core TimeAxis or T4 result contracts; no generic coordinate framework is proposed. T4's version-1 work/memory estimates and checkpoints are unchanged by any shared-primitive extraction.

## Alternatives

- **Forward difference:** future observation required at the labeled left endpoint; defer.
- **Centered first derivative:** needs future sample relative to center; defer until delayed availability is designed.
- **Higher-order stencils:** more boundary/conditioning/noise behavior than initial requirement; defer.
- **Exponent-scale terms independently and discard small terms:** reject; the mandatory second-difference fixture demonstrates a small term surviving cancellation of large terms.
- **Pad unavailable values or silently shift axis:** reject; fabricates coordinates/observations and hides warm-up.
- **Modify TimeAxis to encode origins:** shared contract change unnecessary; defer to a separate Core ADR if concrete requirements arise.

## Consequences and unresolved questions

All methods are causal only when labeled at their rightmost required input. Stated midpoint/center interpretation remains distinct from availability. T4 behavior and resource formulas remain unchanged. Exact quotient-conversion proof, fixed-limb capacity, and T5.2 version-1 work/memory constants are implementation review gates; the arithmetic behavior is fixed here.

## Questions for review

1. Prove exact short-combination accumulation and direct quotient conversion for all finite positive binary64 intervals.
2. Verify the mandatory cancellation/subnormal expected bits and signed underflow policy independently.
3. Confirm integer offset composition remains sufficient for the currently approved unit-stride operations.
