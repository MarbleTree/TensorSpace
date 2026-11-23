# Aetherion — Market Data & Time Conventions

## Initial source
Daily OHLCV bars for a small set of liquid US equities/ETFs/indices, subject to licensed access. Select provider after evaluating terms for personal desktop use, redistribution, hosted display and API delivery. Do not assume a free provider allows resale.

## Data schema
Instrument ID, symbol, exchange, currency, session date, raw OHLC, adjusted close or total-return series where available, volume, corporate-action adjustment metadata, source/provider, retrieval timestamp, revision/version, market calendar. Use decimal for monetary storage and double for numerical analysis with explicit conversion.

## Transform choice
Initial experiments on log-adjusted close and log returns; evaluate both separately. Prices are nonstationary; detrending or differencing may be necessary but must be trained only on past data. Convert model outputs back to price space with clear assumptions.

## Temporal rules
Trading days, not calendar days, define horizons. Respect weekends, holidays, splits, dividends, delistings and point-in-time instrument membership. Record timezone and session close; avoid adjusted-data revisions that introduce hindsight in historical simulations.

## Quality checks
Duplicate dates, nonmonotonic timestamps, missing sessions, negative/zero prices, suspicious jumps, stale data, outliers and inconsistent adjustment factors. Fail or flag; never silently fill gaps. Provider-independent CSV fixture is required for offline development.

## Interfaces
`IMarketDataSource.GetBarsAsync(instrument, from, to, cancellationToken)`; `IMarketCalendar`; `IDataSnapshotStore`. Provider API credentials must never be committed to Git.
