# ADR-T3-002: Use centered training-relative sample-index coordinates

- **Status:** Accepted for T3.1/T3.2
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

T2 fits harmonic coefficients using cycles/sample and centered coordinate `u = i - (N-1)/2`. Uniform `TimeAxis` records an interval and unit but no absolute time origin. A T3 evaluator needs explicit coordinates and must not imply forecasting.

## Options considered

1. Accept physical time/timestamps and infer the training origin from fit artifacts.
2. Accept sample-index coordinates relative to the first training sample; center internally from stored `N`.
3. Accept only centered `u` coordinates and require every consumer to compute the offset.

## Decision

Select option 2. Public evaluation coordinates are finite `double` sample indices from the first training observation, in units of samples. Fractional coordinates are valid for evaluating the continuous harmonic function. For each coordinate `x`, the evaluator computes `u = x - (N-1)/2` and uses the exact T2 equation. Store both training sample count and explicit center index in portable parameters; validate that center is exactly `(N-1)/2`.

This avoids caller-side phase-origin duplication while preserving the original center convention. Physical-time mapping remains caller-owned because the axis has no absolute origin and units are opaque strings.

Training range is `[0,N-1]`. Outside that range, reject by default; an explicit option may permit mathematical extrapolation. Opt-in is not a forecast and makes no predictive-accuracy claim. TensorSpace does not generate future coordinates.

## Consequences

- Fractional sample evaluation is mathematically defined but not interpolation of observed data.
- Extrapolation may yield finite values that are scientifically invalid; diagnostics and documentation must label it explicitly.
- Large coordinates can lose fractional-cycle precision under IEEE-754 double arithmetic; T3.2 documents and tests conservative rejection at `abs(cycles) >= 2^52` without guaranteeing accuracy immediately below the threshold.
- Timestamped-axis models and absolute-time coordinate systems are not covered by this model type.

## Implementation boundary

The coordinate model, fractional-coordinate semantics, explicit extrapolation opt-in, and stored `N`/center consistency rule are accepted. T3.1 stores the training-relative coordinate metadata. T3.2 implements the evaluator bounds, explicit extrapolation policy, phase rejection limit, and documented numerical behavior; it is stopped for independent review.
