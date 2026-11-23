# Aetherion — Architecture

## Dependency boundaries
`Aetherion.Domain` (Instrument, MarketBar, Forecast, Experiment) has no UI/DB/provider dependency. `Aetherion.Analysis` defines financial model interfaces and adapters to TensorSpace. `Aetherion.Research` owns walk-forward orchestration, evaluation and experiment metadata. `Aetherion.Application` coordinates use cases and repositories. Infrastructure adapters implement provider/persistence contracts. Hosts: CLI first, WPF desktop later, ASP.NET Core API/web eventually.

## Target project map
```text
Aetherion/
  src/Aetherion.Domain
  src/Aetherion.Analysis
  src/Aetherion.Research
  src/Aetherion.Application
  src/Aetherion.MarketData
  src/Aetherion.Persistence.Sqlite   (later)
  src/Aetherion.Cli
  src/Aetherion.Desktop             (later)
  src/Aetherion.Api                 (later)
  src/Aetherion.Web                 (later)
  tests/Aetherion.UnitTests
  tests/Aetherion.ResearchTests
  tests/Aetherion.IntegrationTests
  docs/
```

## Dependency rule
Aetherion may reference TensorSpace; TensorSpace must never reference Aetherion. Domain and Research do not depend on desktop/web hosts. Market data providers and storage are replaceable adapters. API and desktop invoke the same application use cases, not each other.

## Execution flow
Market data adapter -> validated, point-in-time snapshot -> research experiment -> training-window transform -> TensorSpace fit -> financial forecast adapter -> score after actuals -> immutable experiment record. Persist raw and adjusted data separately where possible.

## Model registry
Stable model ID/version and typed configuration; baseline random walk and drift, fixed-harmonic, later adaptive-wave, cross-asset and custom user equation. A model's fit artifact cannot see future actuals.

## Security and scalability
Local desktop uses trusted built-in model assemblies and SQLite; remote API later uses auth, quotas, tenant isolation, asynchronous jobs and request validation. Never execute user-supplied arbitrary C# or Python from an API request.
