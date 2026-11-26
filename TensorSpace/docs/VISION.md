# TensorSpace — Vision & Scope

## Mission
Build an independent, testable, extensible .NET numerical computing toolkit for time series, signal processing, optimization and dynamical-system research. It must remain useful outside finance (physics, engineering, other observed signals).

## Scope for v0.1
Immutable numeric series and time axes; missing-data policies; transforms; deterministic Fourier/spectral analysis; harmonic regression; bounded parameter estimation; diagnostics; cancellation and resource budgets; reproducible numeric tests.

## Explicit non-goals
No market symbols, calendars, data provider, finance concepts, web endpoints, persistence, LLMs, desktop UI, homegrown replacement of every numerical library, or arbitrary user-provided plugin loading in v0.1.

## Design principles
Correctness before performance; explicit units and time conventions; no hidden data cleaning; algorithms should be side-effect-free; use existing vetted numerical dependencies behind narrow interfaces; version all algorithm configurations; no dependency on Aetherion.

TensorSpace provides independent mathematical capabilities, not a prescribed analysis methodology. Capabilities remain independently usable, optionally composable, application-neutral, and explicitly configurable where applicable. No mandatory smoothing, FFT, harmonic fitting, trend, turning-point, or forecasting pipeline is part of the library. Scientific examples demonstrate possible compositions only; they preserve observations, input immutability, explicit coordinate mappings, and declared units.
