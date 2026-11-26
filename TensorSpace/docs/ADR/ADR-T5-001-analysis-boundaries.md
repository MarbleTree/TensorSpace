# ADR-T5-001: Keep descriptive analysis in SignalProcessing

- **Status:** T5.0–T5.6 independently accepted and closed. The accepted architecture keeps T5 analysis in SignalProcessing without a new assembly, production dependency, or JSON schema change. T0–T5 development is complete; future work requires demonstrated mathematical or application requirements and separate authorization.
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace architecture review

## Context

T5 adds descriptive statistics, finite differences, trends, observed extrema and descriptions over existing spectra/harmonic fits/residuals. Existing architecture has Core primitives and a SignalProcessing assembly that already owns preprocessing, FFT, harmonic regression and smoothing. The production graph is Core <- SignalProcessing <- optional Serialization.Json. No general numerical-analysis API exists in Core and no additional T5 consumer requiring a new shared assembly has been demonstrated.

## Decision proposed

Implement approved T5 contracts only in the existing `TensorSpace.SignalProcessing` assembly. Use `TensorSpace.SignalProcessing.Analysis` subnamespaces (Statistics, Differential, Trends, TurningPoints, Spectral). Keep Core limited to immutable data/axes, result/context/budget, warnings and descriptors. Do not add a package, dependency, generic pipeline/registry/plugin, financial abstraction or new numerical framework. Statistics that do not need spacing still remain in SignalProcessing for this initial scope: they consume the same immutable sampled observations/residuals and no reusable Core sequence abstraction presently exists.

## Alternatives

- **Statistics in Core:** broader potential reuse, but places numerical algorithms in the primitive foundation, expands Core's API, and requires a common non-sampled sequence contract with no demonstrated second consumer. Defer pending concrete reuse evidence.
- **New Analysis package:** creates another production artifact and version boundary without a dependency or ownership need. Reject for T5.
- **One flat namespace:** fewer namespaces but groups unrelated descriptive operations and conflicts with existing subsystem organization. Prefer narrow subnamespaces; exact names remain reviewable.
- **Generic analysis result/pipeline framework:** no concrete requirement beyond existing NumericResult and immutable typed results. Reject.

## Consequences

No package dependency direction or package count changes; T0–T4 public contracts stay intact. Future extraction is possible only through a separately approved compatibility decision based on actual clients. The proposed public namespaces and descriptor IDs are specified in `T5-ANALYSIS-CONTRACTS.md`; only implementation-level type layout remains for its gate review.

## Questions for review

1. Verify the approved namespaces add no dependency or production assembly.
2. Keep any future Core extraction dependent on concrete independent consumers and a stable common input contract.
3. Historical authorization was stage-gated; all T5 stages are now complete and independently accepted. This ADR does not authorize a new milestone.
