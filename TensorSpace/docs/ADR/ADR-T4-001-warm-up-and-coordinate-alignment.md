# ADR-T4-001: Represent smoothing warm-up and coordinate alignment explicitly

- **Status:** Accepted for T4.1 through T4.4; no coordinate contract change
- **Date:** 2026-11-24
- **Decision owner:** TensorSpace architecture review

## Context

`SampledSeries` uses immutable values and a `TimeAxis`. A uniform `TimeAxis` records count, interval, and interval unit but no start coordinate/origin. A trailing SMA of a length-N input with window w has only N-w+1 complete outputs. Relabeling the output as if it began at the original start would lose which input observations the values represent. Changing Core to add origins would alter a shared contract and is not required for T4.

## Decision

For each local output `j`, use `y[j]=mean(x[j..j+w-1])` and label it at its right endpoint `i=j+w-1`. Store output on a uniform axis of count N-w+1 with unchanged interval/unit and preserve value unit. Do not add padding or shift values. Carry `FirstValidInputIndex=w-1`, valid last index N-1, and explicit mapping `inputIndex=outputIndex+(w-1)` in immutable smoothing result/diagnostics. Identity has offset zero. Consumers use local output indices for FFT/harmonic fitting and must explicitly apply this offset to map back to original input samples.

## Consequences

- Existing Core contracts remain unchanged; the `TimeAxis` itself does not encode the original start coordinate.
- Consumers must retain result mapping alongside transformed series; a bare `SampledSeries` cannot recover it.
- A harmonic model fitted after smoothing retains coordinates local to the transformed series. A downstream consumer that persists the model and needs original-input coordinates must separately retain the smoothing algorithm/options and `OutputToInputIndexOffset`; T3 model schema is not extended for this metadata.
- Timestamped axes are not handled in T4; no timestamp origin or interval is guessed.
- Any future desire for time-coordinate-bearing uniform axes requires a separate Core compatibility proposal.

## Alternatives

- Keep full input length with leading invalid/padded values: rejected; conflicts with no-padding/finite-series contracts and introduces missing-value semantics.
- Label at the window start or center: rejected for this proposal; endpoint labeling makes causal availability explicit and matches trailing-filter use.
- Extend `TimeAxis` with a start coordinate: defer; breaking/shared contract change is unnecessary for T4.
