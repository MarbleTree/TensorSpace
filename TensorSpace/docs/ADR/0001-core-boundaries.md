# ADR-0001 — Domain-independent numerical engine
**Status:** Accepted as initial design baseline.

**Context:** TensorSpace will be used by finance and potentially other scientific domains.

**Decision:** .NET 10 class libraries; no finance, I/O, persistence, UI, HTTP or LLM dependencies in Core/algorithm modules; immutable fit snapshots and explicit units.

**Consequences:** More adapters in consumers, but better reuse, testing, packaging and scientific auditability.
