# Aetherion — Forecast Model Specification

## Initial model family
Baseline B0: last observed log-price (random walk); B1: simple drift estimated only from training data; W1: fixed-frequency harmonic regression on a rolling window. Compare return/direction and price predictions separately. Later models: adaptive frequencies, wavelet models, coupled assets, user's custom physics formula.

## Forecast contract (illustrative)
```csharp
public interface IFinancialForecastModel
{
    ModelDescriptor Descriptor { get; }
    FittedForecastModel Fit(TrainingSlice slice, ModelConfiguration configuration);
    ForecastSet Predict(FittedForecastModel fit, IReadOnlyList<int> tradingDayHorizons);
}
```
`TrainingSlice` is immutable and ends at forecast origin. `ForecastSet` contains forecast origin, target dates, point estimates, optional intervals, diagnostics, and model/config/data hashes. Prefer cancellation and resource budget in actual signatures.

## W1 details
Train-only preprocessing; candidate frequency discovery; bounded harmonic count; harmonic fit via TensorSpace; extrapolate 1/2/3/5 trading-day steps; reconstruct price with the inverse of train-fitted transforms. Record estimated components and residuals.

## Known risks
Overfit harmonics, unstable phase/frequency, nonstationarity, end-point distortion, multiple testing, data revisions and transaction-cost sensitivity. A good in-sample fit is not a forecasting result.

## Model governance
No automatic promotion based on a single backtest. Register model ID/version; serialize exact options, random seed, dependency versions, source revision and dataset checksum. New user formula is an independent model, never a silent replacement of W1.
