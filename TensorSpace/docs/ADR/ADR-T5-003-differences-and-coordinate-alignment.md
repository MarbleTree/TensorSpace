# ADR-T5-003: Use causal backward differences with explicit alignment

- **Status:** T5.2 accepted and closed after independent review and exact-SHA hosted validation. Implementation `8fe4880544f4173f80341fde1deee432a52a25e5`; F3 arithmetic hardening `3ef00e54762189adaadf6c2599c430eb4a35d7d0`; hosted run [#48](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673) passed on Ubuntu and Windows. No blocking numerical or architectural findings remain.
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

A finite difference is not an exact derivative. Stencils have different sample requirements, edge counts, mathematical locations and future-data requirements. T4 trailing SMA already shortens results and records output-to-input endpoint offset because Core `TimeAxis` has no origin.

## Decision proposed

Start with four separately named backward operations: raw first, first divided, raw second, and second divided. First order requires N>=2 and emits N-1; second requires N>=3 and emits N-2. Emit complete results only, no padding. Label first estimate at interval midpoint `i-1/2` and availability/right endpoint `i`; label second estimate at center `i-1` and availability/right endpoint `i`. Carry raw and derivative units separately. State truncation and high-frequency noise amplification explicitly.

Use the shared internal exact dyadic accumulator for raw short combinations before one final conversion. First difference adds `x[i]` and subtracts `x[i-1]`; second adds `x[i]` and `x[i-2]` then subtracts `x[i-1]` twice. Divided methods convert this exact signed integer-unit numerator directly by the exact binary64 `h^r` with exponent-separated rational conversion; they must not first materialize a raw `double` numerator or `h^r`. Round nearest/ties-to-even, fail on final overflow, and permit correctly rounded nonzero underflow with its sign. The implementation uses normalized interval significands (at most 53 bits) and a bounded `UInt128` squared denominator for second divided differences.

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

All methods are causal only when labeled at their rightmost required input. Stated midpoint/center interpretation remains distinct from availability. T4 behavior and resource formulas remain unchanged. F3 helper contracts/tests were completed before extending shared fixed-width arithmetic. The approved T5.2 work formulas are `N+6*(N-1)` for first order and `N+8*(N-2)` for second order. The approved memory estimates are `4,096+16*K` bytes for raw results and `4,096+16*K+24+2*L` bytes for divided results; K is output count and L is the generated output-unit label length in UTF-16 code units. They are reasonable source-inventoried operation-owned estimates, not peak-live bounds. Hosted run #48 passed for implementation SHA `8fe4880544f4173f80341fde1deee432a52a25e5`: Ubuntu job `139627243991` and Windows job `139627244164` each passed restore, Release build/tests (472 total), all three packages, and both consumers. The independent acceptance review found no blocking numerical or architectural findings. Run #49 for the validation-documentation commit concluded successfully; its individual job logs were not independently inspected. Development-stage numerical and resource reviews are distinct from this acceptance review; F15 attribution and scope are recorded in the migration log and numerical specification. F12 documents that the exact squared interval significand is currently computed inside the output loop; hoisting and other exact-conversion alternatives are deferred to T5.6. F13 records that the final checkpoint precedes public typed-result construction; the bounded construction and possible post-construction checkpoint are deferred to T5.6. F14 requires matched benchmarks and independent expected-bit tests for any exact-conversion optimization. F4 additional literal-bit fixtures remain due during T5.6; F11 remains mandatory for T5.5. No T5.3 implementation is authorized by this ADR.

## Original review questions (resolved by T5.2 acceptance)

1. Prove exact short-combination accumulation and direct quotient conversion for all finite positive binary64 intervals.
2. Verify the mandatory cancellation/subnormal expected bits and signed underflow policy independently.
3. Confirm integer offset composition remains sufficient for the currently approved unit-stride operations.
