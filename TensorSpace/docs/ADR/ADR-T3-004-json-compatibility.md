# ADR-T3-004: Versioned JSON-compatible snapshots with an optional adapter

- **Status:** Accepted; T3.3 adapter implementation complete, awaiting independent review
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

Downstream applications need to retain/restore immutable models without copying mathematical code. TensorSpace must remain independent of databases, networks, and serializer-specific contracts. Model schema and fitting implementation versions are distinct, and unknown or malformed portable data must not silently become executable model state.

## Decision

Define a neutral JSON-compatible envelope with its own format major/minor version, a nested model schema major/minor version, stable model family/type/convention IDs, separate algorithm ID/implementation version provenance, explicit required-feature IDs, parameter units, and finite numeric coefficients. Implement the parser/writer only in the optional `TensorSpace.Serialization.Json` adapter, never by adding JSON attributes/dependencies to Core or SignalProcessing. T3.3 implements it using .NET 10 `System.Text.Json`; the adapter references SignalProcessing and the numerical assemblies do not reference the adapter or JSON serializer.

Compatibility rules:

- Reject unknown format/model types, unsupported major versions, conventions, or required features.
- The T3.1 in-memory model contract accepts exactly the two-part schema version `1.0`, the fixed-frequency type, the supported coordinate/convention IDs, and an empty required-feature set. A future schema minor is not supported merely because it might be additive; support must be explicitly implemented and tested.
- Within a supported major, permit additive optional fields only; ignore unknown optional fields from compatible newer minors, but do not promise lossless forwarding of those fields.
- Read older supported minors only using explicitly documented defaults; missing required values fail.
- Algorithm version is provenance; it does not redefine known model parameter semantics.
- Reject NaN/Infinity and all inconsistent/invalid model metadata before constructing an immutable snapshot.
- Use deterministic UTF-8 output, stable property order, invariant round-trip finite doubles, sorted capability/feature sets, and original component order.

The adapter bounds imported payload size, nesting, and harmonic component count with configurable validated defaults: 16 MiB UTF-8 payload, JSON depth 32, and 1,024 components. These checks occur before snapshot/component construction; the payload cap is checked before JSON parsing. The adapter returns TensorSpace `NumericResult<T>` contracts and stable `model.*` errors, not serializer-specific objects or raw parser exceptions.

## Alternatives

- Add serializer attributes and parser APIs directly to Core/SignalProcessing: rejected because it couples math contracts to one serializer and affects every consumer.
- Leave persistence wholly to arbitrary application code: rejected as the only option because it forces consumers to duplicate schema compatibility/validation behavior.
- Add database or network support: explicitly out of scope.

## Consequences

- In-memory consumers can use snapshots with no serializer package.
- JSON interchange remains optional and may be replaced/extended by adapters without changing numerical contracts.
- A schema major migration requires explicit versioned migration logic; no shape guessing or CLR type activation.
- Deterministic bytes are guaranteed only for a given approved adapter/schema implementation, not across unrelated serializer implementations.

## T3.3 decisions

- The optional JSON adapter assembly is approved and implemented as `TensorSpace.Serialization.Json`; model contracts remain in SignalProcessing, and the domain-neutral console consumer is a sample project.
- Format `1.0` rejects unknown fields. Readers accept unknown optional fields only for a newer minor within major `1`; unknown required features remain failures. Model schema support remains exactly `1.0`.
- The initial configurable import limits are approved as 16 MiB, depth 32, and 1,024 harmonic components.
- Imported fit provenance is validated metadata, not proof that TensorSpace produced the fit.
