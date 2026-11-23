# TensorSpace + Aetherion — Architecture & Implementation Package v0.1

**Status:** Proposed baseline for review (2026-11-22). **Technology:** C# / .NET 10. **Delivery:** Two independent Git repositories.

## Vision
- **TensorSpace:** General-purpose numerical/scientific computation engine, free of financial, UI, network and database dependencies.
- **Aetherion:** Investment analysis and short-horizon forecasting application built on TensorSpace; first delivery is a research CLI and later a standalone Windows desktop application.
- Initial hypothesis: local harmonic components estimated from past data may contain predictive information for 1–5 trading days. This is **unproven** and must be falsifiable.
- Later delivery options: desktop licenses, subscription web portal, and commercial API. Commercial scope is deferred.

## Start here
1. Read `Integration/BOUNDARIES-AND-EXECUTION.md` and each project's `docs/ARCHITECTURE.md`.
2. Review `TensorSpace/docs/NUMERICAL-SPEC.md` and `Aetherion/docs/RESEARCH-PROTOCOL.md` before implementing algorithms.
3. Follow `Integration/IMPLEMENTATION-BACKLOG.md` in order. No UI or AI work until the first reproducible walk-forward baseline is available.
4. Log decisions in ADRs; log implementation progress in each project's `migration-log.md`.

## Documentation index
**TensorSpace:** `VISION.md`, `ARCHITECTURE.md`, `NUMERICAL-SPEC.md`, `EXTENSIBILITY-AND-API.md`, `TEST-STRATEGY.md`, `ROADMAP.md`, `ADR/0001-core-boundaries.md`.

**Aetherion:** `VISION-AND-REQUIREMENTS.md`, `ARCHITECTURE.md`, `MARKET-DATA-SPEC.md`, `FORECAST-MODELS.md`, `RESEARCH-PROTOCOL.md`, `DESKTOP-AND-COMMERCIAL.md`, `ROADMAP.md`, `ADR/0001-engine-and-hosts.md`.

**Integration:** `BOUNDARIES-AND-EXECUTION.md`, `IMPLEMENTATION-BACKLOG.md`, `DECISION-REGISTER.md`.

## Working assumptions / decisions to revisit
Windows-first desktop; WPF/MVVM; SQLite locally; PostgreSQL server-side only; initially daily adjusted price bars; initially univariate log-price and log-return experiments; 1/2/3/5 trading-day horizons; public/licensed data provider TBD; no broker integration or automated trading in MVP. Timelines are estimates, not commitments.
