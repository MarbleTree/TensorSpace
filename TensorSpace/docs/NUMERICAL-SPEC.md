# TensorSpace — Numerical Specification v0.1

## Signal representation
A uniformly sampled observation `x[n]`, n=0..N-1, with sample spacing Δt. Frequency is measured in cycles per sample or cycles per specified time unit; conversion must be explicit. For nonuniform observations, resample with a documented policy or use a method designed for irregular sampling.

## Baseline harmonic model
`x[n] = b0 + b1*n + Σ_k (a_k cos(2π f_k n) + b_k sin(2π f_k n)) + e[n]`.
For fixed `f_k`, estimate linear coefficients by least squares with QR/SVD, **not** normal-equation inversion. Amplitude `A_k = sqrt(a_k²+b_k²)`, phase `φ_k = atan2(-b_k, a_k)` for the convention `A cos(ωn+φ)`. Check convention with reference signals.

## Estimation pipeline
1. Validate series length, monotonic time, finite values and sample units.
2. Fit preprocessing parameters on training data only: optional trend removal, normalization and window function.
3. Estimate candidate frequencies from training-only periodogram; exclude zero/Nyquist where appropriate; enforce minimum peak separation and configurable frequency band.
4. Select number of harmonics using predeclared limits, information criteria or nested training-only validation; avoid exhaustive search over arbitrary frequencies.
5. Fit coefficients and optionally refine frequencies with bounded nonlinear least squares. Record convergence and conditioning diagnostics.
6. Reconstruct training signal; report residual RMSE, conditioning, spectral peaks, frequency resolution, fitted coefficients and warnings.
7. Extrapolate only with explicitly defined trend and parameter-persistence assumptions. Never present reconstructed training curves as future forecasts.

## Constraints and numerical pitfalls
- Frequency resolution is limited by window length; close frequencies can be unidentifiable.
- Window leakage, aliasing, detrending and edge effects can manufacture apparent patterns.
- Phase is undefined at near-zero amplitude; represent as unavailable with diagnostic.
- Nonstationarity and abrupt shocks can invalidate fixed-parameter extrapolation.
- EMD/wavelets may be introduced later, but edge behavior and look-ahead leakage require separate tests.
- Time-indexed inputs must never use future timestamps during fitting.

## Reproducibility and numerical policy
- Deterministic algorithms must return identical outputs under identical inputs, algorithm versions and options.
- If stochastic components are introduced, they must be controlled via explicit `NumericContext.Seed`; no hidden global randomness is permitted.
- `NumericContext.RelativeTolerance` and `NumericContext.AbsoluteTolerance` define comparison and convergence tolerances and must be validated as finite values.
- Missing observations (`NaN`) and infinite values are distinct input categories and are governed by separate explicit policies.
- Irregular timestamped axes must not be silently interpreted as uniform sample spacing; consumers must use explicit accessors/policies.

## T1.1 preprocessing numerical contract
- Mean removal scales finite inputs by their maximum absolute value before compensated summation, then rescales the mean. This avoids overflow in the sum when the mathematical mean is representable.
- Linear detrending scales values and uses centered sample coordinates for the least-squares fit. The reported intercept/slope and residuals are checked for finiteness; a non-representable computed result is an explicit `NumericResult<T>` failure (`preprocessing.numerical_failure`).
- Residual RMS uses a scaled sum-of-squares calculation, avoiding direct squaring of large residuals.
- Floating-point precision remains bounded by the information present in the input doubles. Trends smaller than the input values' representable spacing cannot be recovered; cancellation can leave small residuals for mathematically exact lines.
- `NumericBudget.MaxIterations` is an upper bound on sample visits for one operation. Preprocessing preflights a conservative pass count: 5 samples-count passes for mean removal and 6 for linear detrending, including validation and RMS. Exceeding the bound returns `preprocessing.resource_budget_exceeded`.
- `MaxMemoryMegabytes` bounds an estimate of additional output storage (temporary residual array plus immutable result copy and fixed overhead); it does not include the input series, CLR/runtime overhead, or unrelated process allocations. The estimate is conservative for the current result construction, not a process-wide memory limit.
- `MaxWallClockTime` is checked at processing-phase and sample-loop boundaries. It cannot interrupt a single managed allocation, garbage collection, or other runtime operation in progress; exceeded limits return `preprocessing.time_budget_exceeded` when control returns to a check.
- Cancellation is checked during each significant sample-processing pass and before final result publication.

## Synthetic reference suite
Single cosine (known phase/amplitude), multiple separated frequencies, nearby frequencies, linear trend + harmonics, zero signal, pure noise, high noise, irregular/missing samples, short windows, drifted frequency, abrupt regime change. Evaluate reconstruction and parameter error with predeclared tolerances appropriate to signal-to-noise and identifiability; do not set one arbitrary tolerance for all cases.

## Versioned outputs
Algorithm ID/version, parameter schema version, units, training interval, preprocessing settings, fit coefficients, uncertainty/diagnostics, deterministic seed, software version and reproducibility hash.
