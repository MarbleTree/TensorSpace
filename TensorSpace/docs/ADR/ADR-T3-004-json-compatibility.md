# ADR-T3-004: Versioned JSON-compatible snapshots with an optional adapter

- **Status:** Accepted design; adapter implementation remains gated on T3.3
- **Date:** 2026-11-23
- **Decision owner:** TensorSpace architecture review

## Context

Downstream applications need to retain/restore immutable models without copying mathematical code. TensorSpace must remain independent of databases, networks, and serializer-specific contracts. Model schema and fitting implementation versions are distinct, and unknown or malformed portable data must not silently become executable model state.

## Decision

Define a neutral JSON-compatible envelope with its own format major/minor version, a nested model schema major/minor version, stable model family/type/convention IDs, separate algorithm ID/implementation version provenance, explicit required-feature IDs, parameter units, and finite numeric coefficients. Implement the parser/writer only in an optional adapter (proposed `TensorSpace.Serialization.Json`), never by adding JSON attributes/dependencies to Core or SignalProcessing.

Compatibility rules:

- Reject unknown format/model types, unsupported major versions, conventions, or required features.
- The T3.1 in-memory model contract accepts exactly the two-part schema version `1.0`, the fixed-frequency type, the supported coordinate/convention IDs, and an empty required-feature set. A future schema minor is not supported merely because it might be additive; support must be explicitly implemented and tested.
- Within a supported major, permit additive optional fields only; ignore unknown optional fields from compatible newer minors, but do not promise lossless forwarding of those fields.
- Read older supported minors only using explicitly documented defaults; missing required values fail.
- Algorithm version is provenance; it does not redefine known model parameter semantics.
- Reject NaN/Infinity and all inconsistent/invalid model metadata before constructing an immutable snapshot.
- Use deterministic UTF-8 output, stable property order, invariant round-trip finite doubles, sorted capability/feature sets, and original component order.

The adapter must bound payload size, nesting, and component count. Proposed defaults (16 MiB payload, JSON depth 32, explicit component cap) require review before implementation.

## Alternatives

- Add serializer attributes and parser APIs directly to Core/SignalProcessing: rejected because it couples math contracts to one serializer and affects every consumer.
- Leave persistence wholly to arbitrary application code: rejected as the only option because it forces consumers to duplicate schema compatibility/validation behavior.
- Add database or network support: explicitly out of scope.

## Consequences

- In-memory consumers can use snapshots with no serializer package.
- JSON interchange remains optional and may be replaced/extended by adapters without changing numerical contracts.
- A schema major migration requires explicit versioned migration logic; no shape guessing or CLR type activation.
- Deterministic bytes are guaranteed only for a given approved adapter/schema implementation, not across unrelated serializer implementations.

## Remaining T3.3 review questions

- Approve the optional JSON adapter assembly or defer it until a concrete second consumer exists?
- Are additive minor fields and ignored unknown optional fields acceptable, or should all unknown fields be rejected for stricter preservation?
- Approve or revise the proposed import size/depth/component limits?