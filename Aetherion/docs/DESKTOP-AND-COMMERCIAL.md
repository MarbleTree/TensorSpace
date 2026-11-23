# Aetherion — Desktop & Commercial Delivery Architecture

## First delivery: Windows desktop
WPF + MVVM on .NET 10; use application services in-process; SQLite for saved data/experiments; offline experiments on cached data; data updates require network. Screens: instrument explorer, historical chart, spectrum/components, forecast, experiment comparison, configuration and export. Heavy calculations run in cancellable background tasks, not UI thread.

## Future website
Blazor frontend, ASP.NET Core application backend, PostgreSQL, server-side execution workers, identity, quotas, subscriptions, observability and tenant isolation. Do not put numerical algorithms into Blazor components.

## Future commercial API
Versioned REST endpoints for dataset metadata, analysis requests, forecasts and asynchronous job status/results. Auth/API keys, usage metering, rate limits, idempotency, pagination, input limits, request size limits, audit logs. Use the same Aetherion application services and TensorSpace engine.

## Commercialization gates
Confirm market data licenses for each channel; legal review of investment advice/advertising and financial information requirements; privacy/security and payment compliance; transparent scientific limitations; desktop code IP protection is inherently limited because code ships to customers.

## Deferred decisions
Offline licensing mechanism, installer format, pricing tiers, tenant billing and SLA. Do not build these before research evidence and a functional desktop MVP.
