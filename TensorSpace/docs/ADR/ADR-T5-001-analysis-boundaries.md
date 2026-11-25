# ADR-T5-001: Keep descriptive analysis in SignalProcessing

- **Status:** Proposed for independent T5.0 review; not accepted for implementation
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture review

## Context

T5 adds descriptive statistics, finite differences, trends, observed extrema and descriptions over existing spectra/harmonic fits/residuals. Existing architecture has Core primitives and a SignalProcessing assembly that already owns preprocessing, FFT, harmonic regression and smoothing. The production graph is Core <- SignalProcessing <- optional Serialization.Json. No general numerical-analysis API exists in Core and no additional T5 consumer requiring a new shared assembly has been demonstrated.

## Decision proposed

Implement approved T5 contracts only in the existing `TensorSpace.SignalProcessing` assembly. Use `TensorSpace.SignalProcessing.Analysis` subnamespaces (Statistics, Differential, Trends, TurningPoints, Spectral) as candidate organization. Keep Core limited to immutable data/axes, result/context/budget, warnings and descriptors. Do not add a package, dependency, generic pipeline/registry/plugin, financial abstraction or new numerical framework. Statistics that do not need spacing still remain in SignalProcessing for this initial scope: they consume the same immutable sampled observations/residuals and no reusable Core sequence abstraction presently exists.

## Alternatives

- **Statistics in Core:** broader potential reuse, but places numerical algorithms in the primitive foundation, expands Core's API, and requires a common non-sampled sequence contract with no demonstrated second consumer. Defer pending concrete reuse evidence.
- **New Analysis package:** creates another production artifact and version boundary without a dependency or ownership need. Reject for T5.
- **One flat namespace:** fewer namespaces but groups unrelated descriptive operations and conflicts with existing subsystem organization. Prefer narrow subnamespaces; exact names remain reviewable.
- **Generic analysis result/pipeline framework:** no concrete requirement beyond existing NumericResult and immutable typed results. Reject.

## Consequences

No package dependency direction or package count changes; T0–T4 public contracts stay intact. Future extraction is possible only through a separately approved compatibility decision based on actual clients. Namespace/type names and descriptor IDs remain unresolved until independent review.

## Questions for review

1. Is SignalProcessing the right initial home for spacing-independent descriptive statistics?
2. Are the proposed subnamespaces cohesive and discoverable without introducing a generic parent API?
3. What evidence would justify a future move/reusable Core API?
