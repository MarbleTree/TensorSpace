# ADR-T4-003: Reject missing and nonfinite observations for T4 smoothing

- **Status:** Accepted for T4.1 through T4.4; no nonfinite-input policy change
- **Date:** 2026-11-24
- **Decision owner:** TensorSpace architecture review

## Context

`SampledSeries` can be constructed with explicit policies that permit NaN or infinity, and `NumericContext` carries corresponding policies. Existing signal-processing algorithms validate finite values and return subsystem-specific errors. T4 has no approved missing-data interpolation, mask propagation, or partial-window behavior.

## Decision

Identity and SMA reject every NaN and either infinity with stable `smoothing.non_finite_input`, regardless of construction/context policy. Do not omit, impute, interpolate, or treat a missing value as zero. Require a uniform axis; timestamped input fails `smoothing.invalid_axis_kind`. Option validation is separate: nonpositive window size is rejected by immutable option construction; a positive window exceeding N is an execution failure.

## Consequences

- Input policy is predictable, independent of caller's permissive storage choice.
- `NumericContext` is reused for cancellation/budget/tolerance conventions but its missing/infinity policy does not weaken the smoothing finite-input rule.
- Missing-data/mask semantics require a future explicit design, separate from T4; no data are silently discarded.

## Alternatives

- Defer to `NumericContext` policy: rejected for T4; current policies do not define output alignment, residual, or finite-window semantics for missing values.
- Skip missing values within each window: rejected; creates variable denominators and a different operator.
- Propagate NaN: rejected; conflicts with finite output/result guarantees and downstream FFT/harmonic contracts.
