# Aetherion — Product Vision & Requirements

## Mission
A transparent, scientifically testable investment research platform. First objective: evaluate whether wave-based models predict short-horizon price/return movements better than naive benchmarks. It is not an automated trading system and does not guarantee returns.

## User journeys (MVP)
Import historical daily data; select instrument and date window; run wave analysis; view detected frequencies and reconstructed signal; generate 1/2/3/5-trading-day forecasts; run walk-forward tests; compare models; export reproducible experiment results.

## Functional requirements
Data provenance and adjustment flags; train-only preprocessing; configurable fit windows; model registry; baseline models; experiment snapshots; benchmark comparison; CLI execution; eventual desktop charts, parameter editing and result history.

## Nonfunctional requirements
Offline analysis on cached data; deterministic experiments where applicable; transparent failure and uncertainty; no silent future-data use; cancellable bounded jobs; portable engine; versioned contracts; audit trail; reasonable local resource consumption.

## Non-goals for initial research release
Broker connection, trade execution, personalized investment advice, payments, licensing, public web portal, production API, LLM-dependent prediction.

## Success criteria
Not a specific accuracy target. Success is a reproducible research process that can falsify the wave hypothesis, report uncertainty and compare forecasts against benchmarks on untouched data.
