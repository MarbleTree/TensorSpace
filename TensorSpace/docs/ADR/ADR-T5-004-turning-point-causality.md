# ADR-T5-004: Separate turning-point location from confirmation

- **Status:** T5.0 accepted; T5.4 remains gated pending its milestone review; no turning-point implementation is authorized
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture and numerical review

## Context

An observed local extremum can only be confirmed after its right neighbor is observed. Plateaus add a later boundary. Reporting the historical location alone as if it were available there would leak future observations into causal research. T5 explicitly excludes prediction of unobserved turning points.

## Decision proposed

Initial detection uses strict local maxima/minima plus exact-equality flat plateaus only, with finite uniform input and at least three observations. Strict extrema require both neighbors and are reported at i only at confirmation/availability i+1. A maximal plateau [a,b] is a maximum/minimum only when both outside values are strictly lower/higher; use lower-middle representative `a+floor((b-a)/2)` and confirmation/availability `b+1`. Endpoint-touching plateaus are not reported. `-0` and `+0` compare equal for plateau grouping; no tolerance. The reported value is copied from the original sample at the representative index, preserving its exact binary64 bit pattern, including when a mixed-signed-zero plateau's representative is `-0`. Results are immutable, chronological and contain location, full plateau bounds, confirmation and availability independently.

No threshold or minimum separation is in the first version. If a later absolute magnitude threshold is proposed, define it in value units and specify whether both side excursions must exceed it (the candidate rule is both). A relative threshold is dimensionless only after an explicit positive finite reference scale is supplied; a whole-record range is not an implicit scale because it changes with later observations. Classic prominence may need future search to establish surrounding bases and is not assumed causal. A causal separation filter could suppress a later confirmed point relative to an earlier one, but must never retroactively replace the earlier point; each addition requires a separate proposal.

Only confirmed points are prefix-compared. No prominence, magnitude threshold, minimum separation, adaptive baseline, future peak prediction or retrospective re-ranking is included initially.

## Alternatives

- **Strict extrema only:** simpler but excludes flat tops/bottoms, which are a concrete requested case; plateau logic is deterministic and linear.
- **Choose first/last plateau sample:** gives a biased boundary representative; reject in favor of a stated lower-middle convention.
- **Canonicalize a plateau's reported value:** reject; it would discard the original representative observation's signed-zero bit pattern.
- **Floating tolerance for equality:** depends on scale/tolerance and changes plateau membership; defer pending a separately specified comparison policy.
- **Prominence/minimum-separation filters:** can require longer lookahead and can alter earlier choices; defer until causal/stability semantics are specified.
- **Predict next extremum:** explicitly excluded.

## Consequences and unresolved questions

Confirmation delay is measurable; later observation may confirm an earlier location. Exact equality, lower-middle representative, original value bits and full plateau bounds are fixed. Event coordinates remain integer observation indices even when the geometric plateau center lies between samples; the representative is the lower-middle observed index, not an interpolated or predicted peak.

## Questions for review

1. Verify signed-zero plateau fixtures preserve the original representative bits.
2. Verify confirmation/availability mapping and prefix tests for strict points and full plateaus.
3. No thresholds, prominence, minimum separation, retrospective re-ranking or prediction are included.
