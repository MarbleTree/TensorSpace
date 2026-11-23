# Aetherion — Roadmap

## A0 Data + research CLI (2–3 weeks)
Domain contracts, CSV fixture import, market calendar, data validation, CLI run configuration, deterministic experiment storage to local files. **Gate:** same fixture + config yields identical experiment hash and output.

## A1 Forecast research (4–6 weeks)
TensorSpace W1 adapter, random-walk/drift baselines, rolling training windows, 1/2/3/5-day horizons, walk-forward orchestration, error metrics, leakage tests, reproducible report. **Gate:** honest out-of-sample comparison across several instruments and periods; failure cases included.

## A2 Desktop research MVP (4–6 weeks)
WPF/MVVM host, chart and spectrum visualization, model settings, experiment history, SQLite cache, export. **Gate:** end-to-end analysis and repeatable local experiment without CLI.

## A3 Advanced research (4–8 weeks, conditional)
Custom equations, adaptive-wave and optional ML/AI adapters; experiment registry. **Gate:** model improvements measured against fixed benchmarks and untouched evaluation data.

## A4 Commercial API (3–5 weeks, conditional)
ASP.NET Core host, async jobs, auth, metering, PostgreSQL and API documentation. **Gate:** API and desktop return equivalent outputs for identical model/data versions.

## A5 Membership site (4–8 weeks, conditional)
Blazor, account management, subscription and billing integration, dashboard and operational monitoring. **Gate:** legal/data licenses and security reviews completed.

**Scheduling note:** Estimates assume focused development with AI assistance, exclude unpredictable research iterations, and do not imply commercial readiness.
