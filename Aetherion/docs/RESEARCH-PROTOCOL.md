# Aetherion — Research & Validation Protocol (mandatory)

## Scientific question
Does a pre-specified local harmonic model improve 1/2/3/5-trading-day out-of-sample forecasts over naive benchmarks, after controlling for data leakage, repeated tuning and realistic market effects?

## Experiment design
1. Fix instruments, data coverage, data availability assumptions, horizons and primary metrics before evaluation.
2. Split chronologically into development/tuning and untouched final holdout. Do not use random shuffled train/test splitting for forecasts.
3. For each forecast origin in a walk-forward schedule, construct training data only through that origin; tune parameters using prior data only (nested/rolling validation).
4. Fit preprocessing, spectrum and model only on that training slice; save fit metadata and prediction before revealing target actuals.
5. Advance to the next origin; preserve all forecasts including failures and no-signal cases.
6. Evaluate on untouched holdout once; if models change afterward, create a new evaluation version and fresh holdout.

## Metrics
Primary: MAE/RMSE on log returns or price changes and relative improvement versus random-walk/drift baselines. Secondary: directional accuracy vs majority-class baseline, calibration and empirical interval coverage, performance by instrument/horizon/regime. Report uncertainty with block/bootstrap or dependence-aware inference; do not treat overlapping horizon forecasts as independent.

## Benchmark and null tests
Random walk, drift, simple momentum; phase-randomized or otherwise suitable surrogate series as exploratory nulls. Use matched train/test windows and identical data. Investigate sensitivity to window length, frequency count and data transformations.

## Leakage checklist
No future-adjusted normalization, global frequency selection, bidirectional smoothing, EMD fitted to full series, revised corporate-action hindsight, future universe membership, overlapping target contamination, or post-hoc cherry-picking of favorable stocks/windows.

## Statistical discipline
Track all model and hyperparameter trials. Correct interpretation for multiple comparisons and selection bias; report negative results. If studying a trading strategy, include slippage, fees, turnover and realistic execution constraints separately from pure forecast error.

## Go/no-go
Proceed to product UI only after reproducible baseline results and an honest limitations report; commercial performance claims require further independent validation. No guaranteed return or fixed directional-accuracy target.
