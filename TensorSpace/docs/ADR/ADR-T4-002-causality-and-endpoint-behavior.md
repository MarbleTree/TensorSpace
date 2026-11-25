# ADR-T4-002: Define trailing smoothing causality and endpoint behavior

- **Status:** Accepted for T4.1 through T4.4; no causality or endpoint contract change
- **Date:** 2026-11-24
- **Decision owner:** TensorSpace architecture review

## Context

Smoothing algorithms differ in look-ahead, edge padding, and sample labeling. T4 is limited to identity and a general configurable trailing SMA; downstream SMA-2/3/5 are configurations, not separate algorithms. FFT and harmonic analysis consume a concrete finite output series and cannot infer filter edge conventions.

## Decision

Define `y[j]=(1/w) sum(r=0..w-1,x[j+r])`, `j=0..N-w`; output `j` is available/labeled at endpoint `j+w-1`. Use complete windows only, no padding, no partial averages, and no implicit coordinate shift. Require `w>0`; `w=1` is identity-equivalent; `w=N` returns one value; `w>N` fails. Define residual as `x[j+w-1]-y[j]` and align it to the same output endpoint/index. Identity returns same values and a zero residual.

## Consequences

- The transform is causal when output is timestamped at the right endpoint; it does not read future samples relative to that endpoint.
- It omits the first w-1 endpoints as warm-up, shortening FFT/harmonic input and affecting frequency resolution and fitted sample-index center.
- The boxcar response has theoretical group delay `(w-1)/2` samples between response zeros; endpoint labeling does not cancel the phase delay.
- Prefix invariance is testable: appending future samples cannot change earlier valid outputs.
- Successful prefix outputs and residuals are required to be bitwise invariant under append/change of future values. Existing all-or-nothing validation, numerical-failure, cancellation, and estimated resource-budget semantics still apply and may prevent publication; no partial-result behavior is added.

## Alternatives

- Centered moving average: rejected for T4 because it requires future observations at a center timestamp and has different edge semantics.
- Left endpoint labeling: rejected; it would suggest output is available before its full trailing window has been observed.
- Padding/partial windows: rejected; changes the operator and transient response.
