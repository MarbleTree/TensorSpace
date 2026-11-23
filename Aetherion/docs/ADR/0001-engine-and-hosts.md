# ADR-0001 — Shared engine with independent hosts
**Status:** Accepted as initial design baseline.

**Context:** Aetherion may be distributed as desktop, subscription website and API.

**Decision:** All analysis executes through Aetherion application services and TensorSpace libraries. WPF desktop runs in-process; future ASP.NET Core hosts run server-side. Shared contracts and model versions; independent persistence adapters.

**Consequences:** Avoids duplicated numerical logic and desktop dependence on hosted infrastructure; requires explicit versioning, deployment and data-licensing boundaries.
