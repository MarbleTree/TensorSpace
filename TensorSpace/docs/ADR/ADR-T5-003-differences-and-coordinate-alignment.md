# ADR-T5-003: Use causal backward differences with explicit alignment

- **Status:** Proposed for independent T5.0 review; not accepted for implementation
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

A finite difference is not an exact derivative. Stencils have different sample requirements, edge counts, mathematical locations and future-data requirements. T4 trailing SMA already shortens results and records output-to-input endpoint offset because Core `TimeAxis` has no origin.

## Decision proposed

Start with backward first/second raw differences and separately named divided-difference estimates on finite, uniformly sampled series. With interval h, use `x[i]-x[i-1]`, `(x[i]-x[i-1])/h`, `x[i]-2*x[i-1]+x[i-2]`, and the latter divided by h^2. First order requires N>=2 and emits N-1; second requires N>=3 and emits N-2. Emit complete results only, no padding. Label first estimate at interval midpoint `i-1/2` and availability/right endpoint `i`; label second estimate at center `i-1` and availability/right endpoint `i`. Carry raw and derivative units separately. Use exponent-scaled linear combinations/division to avoid unnecessary intermediate overflow. State truncation and high-frequency noise amplification explicitly.

Each result reports its local-output-to-input endpoint offset and mathematical/availability coordinate offsets. Consumers compose that offset with T4 `SmoothingDiagnostics.OutputToInputIndexOffset` by integer addition. Do not change Core TimeAxis or T4 result contracts; no generic coordinate framework is proposed.

## Alternatives

- **Forward difference:** future observation required at the labeled left endpoint; defer.
- **Centered first derivative:** needs future sample relative to center; defer until delayed availability is designed.
- **Higher-order stencils:** more boundary/conditioning/noise behavior than initial requirement; defer.
- **Pad unavailable values or silently shift axis:** reject; fabricates coordinates/observations and hides warm-up.
- **Modify TimeAxis to encode origins:** shared contract change unnecessary; defer to a separate Core ADR if concrete requirements arise.

## Consequences and unresolved questions

All methods are causal only when labeled at their rightmost required input. Stated midpoint/center interpretation remains distinct from availability. T4 behavior and resource formulas remain unchanged. Exact result class/API shapes and the final scaled arithmetic/error criteria require review.

## Questions for review

1. Approve backward-only minimal method set and midpoint interpretation?
2. Require raw and divided results as separate APIs?
3. Is integer offset composition sufficient for current unit-stride operations, or is more metadata demonstrably needed?
