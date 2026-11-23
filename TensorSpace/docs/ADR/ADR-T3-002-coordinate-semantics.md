# ADR-T3-002: Use centered training-relative sample-index coordinates

- **Status:** Proposed; independent approval required before T3.1/T3.2
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

T2 fits harmonic coefficients using cycles/sample and centered coordinate `u = i - (N-1)/2`. Uniform `TimeAxis` records an interval and unit but no absolute time origin. A T3 evaluator needs explicit coordinates and must not imply forecasting.

## Options considered

1. Accept physical time/timestamps and infer the training origin from fit artifacts.
2. Accept sample-index coordinates relative to the first training sample; center internally from stored `N`.
3. Accept only centered `u` coordinates and require every consumer to compute the offset.

## Proposed decision

Select option 2. Public evaluation coordinates are finite `double` sample indices from the first training observation, in units of samples. Fractional coordinates are valid for evaluating the continuous harmonic function. For each coordinate `x`, the evaluator computes `u = x - (N-1)/2` and uses the exact T2 equation. Store both training sample count and explicit center index in portable parameters; validate that center is exactly `(N-1)/2`.

This avoids caller-side phase-origin duplication while preserving the original center convention. Physical-time mapping remains caller-owned because the axis has no absolute origin and units are opaque strings.

Training range is `[0,N-1]`. Outside that range, reject by default; an explicit option may permit mathematical extrapolation. Opt-in is not a forecast and makes no predictive-accuracy claim. TensorSpace does not generate future coordinates.

## Consequences

- Fractional sample evaluation is mathematically defined but not interpolation of observed data.
- Extrapolation may yield finite values that are scientifically invalid; diagnostics and documentation must label it explicitly.
- Large coordinates can lose fractional-cycle precision under IEEE-754 double arithmetic; T3.2 must define tested rejection/precision limits.
- Timestamped-axis models and absolute-time coordinate systems are not covered by this model type.

## Review questions

- Approve fractional in-range coordinates?
- Is explicit extrapolation opt-in acceptable, or should this initial evaluator reject all out-of-range values permanently?
- Approve storing both `N` and the derived center for interchange consistency checks?