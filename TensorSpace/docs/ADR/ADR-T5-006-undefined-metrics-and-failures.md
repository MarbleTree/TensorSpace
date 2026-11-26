# ADR-T5-006: Distinguish undefined metrics from numerical failure

- **Status:** T5.0 and T5.1 accepted by independent review; shared AnalysisMetric and statistics availability behavior are implemented with approved memory estimate v1 and hosted Windows/Linux CI passed. T5.2 is also accepted and closed without changing these shared failure conventions. No blocking findings remain; later families remain gated.
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

`NumericResult<T>` already makes operation success/failure explicit. Some metrics are legitimately undefined for a valid input (sample variance at N=1, R-squared for a constant record, relative band energy for zero total power, period at zero frequency). Treating all such cases as operation failure loses valid neighboring descriptions; returning NaN/null without a reason is ambiguous. A mathematically defined metric can also exceed finite binary64 range.

## Decision proposed

Keep `NumericResult<T>` for whole-operation validity and execution failures. Each immutable `AnalysisMetric` has exactly one state: `Available`, `MathematicallyUndefined`, or `NotRequested`. Its value is guarded and exists only for `Available`; non-available states carry a stable reason (`analysis.metric_not_requested` for the selection state). Never use NaN, infinity, or zero as a sentinel. Initial undefined reasons include insufficient observations, constant observations, zero total power and zero frequency. Immutable options select statistics, spectrum and residual metrics; selected outputs carry named metric fields, while unselected fields remain `NotRequested`.

A requested mathematically defined metric that overflows finite binary64 fails the entire operation with `analysis.numerical_failure` and publishes no partial result. Correctly rounded nonzero underflow to signed zero is permitted; it is not failure or unavailability. Emit `analysis.nonzero_underflow` only when exact internal state proves a nonzero result rounded to zero. A metric not requested is not evaluated and cannot fail the call. Reject invalid axes, nonfinite observations, cancellation, time/resource excess, and inconsistent spectrum metadata deterministically. Do not silently clamp or omit requested metrics.

Use operation-family stable `analysis.*` codes; unknown metric bits and malformed value objects are rejected by immutable option/value constructors using existing argument-exception patterns. Reuse existing stage failures only when directly calling an existing operation, preserving its code/warnings and adding truthful stage context. Catch only documented numerical-provider exceptions at a narrow adapter boundary; do not broadly catch or convert exceptions into success.

## Alternatives

- **Fail the whole result for every undefined scalar:** reject; N=1 statistics can still validly report min/max/mean/RMS.
- **Nullable fields without reason:** reject; null is ambiguous between undefined, unrequested and lost data.
- **NaN/infinity/zero sentinel:** reject; availability and reason are explicit.
- **Fail every metric when an unrequested one overflows:** reject; metric selection allows safe subsets without weakening all-or-nothing behavior for requested metrics.
- **Fail correctly rounded underflow to zero:** reject; underflow is a valid binary64 result with specified sign/rounding; warn only when nonzero is provable.
- **Mark requested overflow unavailable while retaining success:** reject; it disguises failure of a mathematically defined requested metric.

## Consequences and unresolved questions

A small immutable `AnalysisMetric` contract and named result fields are selected. Its three-state availability prevents ambiguity between undefined and unrequested metrics. Operation-level failure remains all-or-nothing for requested defined metrics; no partial-result success is introduced. This ADR preserves `NumericResult` conventions and does not change Core.

T5.1 resolves F10: default construction is a valid `NotRequested` value with reason `analysis.metric_not_requested`; only internal factories construct available/undefined values, unavailable `Value` throws, and `TryGetValue` returns false. F9 is covered by independently derived exact subnormal variance/RMS/standard-deviation cases. A requested proven nonzero underflow returns signed zero and emits `analysis.nonzero_underflow`; exact mathematical zero does not warn.

## Questions for review

1. Verify state/reason/value guards, valid metric subsets, and constructor rejection of unknown metric bits.
2. Verify subset requests cannot evaluate or fail unrequested metrics.
3. Verify signed correctly rounded underflow and truthful warning detection against exact oracles.
