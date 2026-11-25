# ADR-T5-006: Distinguish undefined metrics from numerical failure

- **Status:** Proposed for independent T5.0 review; not accepted for implementation
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

`NumericResult<T>` already makes operation success/failure explicit. Some metrics are legitimately undefined for a valid input (sample variance at N=1, R-squared for a constant record, relative band energy for zero total power, period at zero frequency). Treating all such cases as operation failure loses valid neighboring descriptions; returning NaN/null without a reason is ambiguous. A mathematically defined metric can also exceed finite binary64 range.

## Decision proposed

Keep `NumericResult<T>` for whole-operation validity and execution failures. Represent each mathematically undefined metric explicitly as unavailable with a stable reason and no numeric value; never use NaN/infinity or zero as a sentinel. Initial reasons include insufficient observations, constant observations, zero total energy and zero frequency. If a mathematically defined requested field cannot be represented, or a required nonzero metric rounds to zero contrary to its numeric contract, fail the whole operation with stable `analysis.numerical_failure` and publish no partial result. Reject invalid axes, nonfinite observations, cancellation, time/resource excess, and inconsistent spectrum metadata deterministically. Do not silently clamp or omit metrics.

Use operation-family stable `analysis.*` codes; reuse existing stage failures only when directly calling an existing operation, preserving its code/warnings and adding truthful stage context. Catch only documented numerical-provider exceptions at a narrow adapter boundary; do not broadly catch or convert exceptions into success.

## Alternatives

- **Fail the whole result for every undefined scalar:** reject; N=1 statistics can still validly report min/max/mean/RMS.
- **Nullable fields without reason:** reject; null is ambiguous between undefined, unrequested and lost data.
- **NaN/infinity sentinel or success with overflow:** reject; conflicts with finite-result and explicit-failure conventions.
- **Mark numerical overflow unavailable while retaining success:** defer/reject for initial contract; it can disguise failure of a mathematically defined requested metric. Revisit only with a fully explicit partial-result contract and independent approval.

## Consequences and unresolved questions

A small `AnalysisMetric` value type is proposed to pair availability, value and reason; named nullable fields plus an availability map are an alternative. The exact public shape and underflow distinction need review. Operation-level errors remain all-or-nothing. This ADR preserves `NumericResult` conventions and does not change Core.

## Questions for review

1. Approve per-metric unavailability only for mathematically undefined fields and whole-result failure for nonrepresentable defined fields?
2. Which availability representation is least confusing to package consumers?
3. Should nonzero underflow always fail or be an explicit unavailable numerical status for selected fields?
