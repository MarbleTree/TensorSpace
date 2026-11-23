# ADR-T3-001: Keep T3 harmonic model contracts with SignalProcessing

- **Status:** Proposed; independent approval required before T3.1
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

TensorSpace currently has `TensorSpace.Core` for reusable data/numeric contracts and `TensorSpace.SignalProcessing` for signal algorithms. SignalProcessing references Core and Math.NET; Core has no project/package dependencies. T2 fixed-frequency harmonic fitting, results, components, and diagnostics live in SignalProcessing. T3 needs an immutable harmonic snapshot/evaluator and a portable optional JSON adapter. There is only one implemented model family.

## Options considered

1. Put generic model contracts in Core and harmonic evaluation in SignalProcessing.
2. Create `TensorSpace.Models` now and place shared model types there.
3. Keep harmonic-specific contracts/evaluation in SignalProcessing; put JSON implementation in an optional adapter package.

## Proposed decision

Select option 3 for T3. Keep harmonic model descriptor, parameter snapshot, evaluation, and harmonic-specific errors in `TensorSpace.SignalProcessing.Harmonic`. Reuse Core's `AlgorithmDescriptor`, `NumericResult<T>`, `NumericContext`, `NumericBudget`, and immutable data conventions. Keep serialization DTO/parser/writer out of Core and SignalProcessing; if approved in T3.3, place them in optional `TensorSpace.Serialization.Json` that references SignalProcessing. Do not introduce `TensorSpace.Models`, an abstraction registry, or a plugin system for one model family.

Reconsider a general `TensorSpace.Models` contract only after a second independent model family demonstrates shared semantic requirements and a dependency graph without cycles.

## Consequences

- Preserves the current Core <- SignalProcessing dependency direction and avoids a new production assembly in T3.1/T3.2.
- Keeps serializer choice optional and isolated from numerical APIs.
- A future shared contract extraction may require a package migration; that cost is preferred to premature public abstractions.
- The optional adapter package has an explicit, narrow responsibility and should be created only in T3.3 after format/API review.

## Review questions

- Is a second model family needed before committing to the namespace/package names?
- Should the JSON adapter be a NuGet package or remain a sample/adapter project until a second consumer exists?