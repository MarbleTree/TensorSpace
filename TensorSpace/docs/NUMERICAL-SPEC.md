# TensorSpace — Numerical Specification v0.1

## Signal representation
A uniformly sampled observation `x[n]`, n=0..N-1, with sample spacing Δt. Frequency is measured in cycles per sample or cycles per specified time unit; conversion must be explicit. For nonuniform observations, resample with a documented policy or use a method designed for irregular sampling.

## Baseline harmonic model
For T2, use centered sample coordinate `u_n = n - (N-1)/2` and model `x[n] = c + β*u_n + Σ_k (a_k cos(2π f_k u_n) + b_k sin(2π f_k u_n)) + e[n]`, where the trend term is optional and `f_k` is in cycles/sample. For fixed frequencies, solve the linear least-squares problem with QR; use SVD for rank and condition diagnostics. Do not form normal equations. Component amplitude is `A_k = hypot(a_k,b_k)` and center-referenced phase is `φ_k = atan2(-b_k,a_k)` for `A*cos(ωu+φ)`. See `docs/T2-NUMERICAL-SPEC.md` for the T2.0 proposal, phase origin, rank/conditioning, and failure policy.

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

## T1.2 window coefficient contract
The supported window equations use `n = 0,...,N-1` and are defined as follows:

- Rectangular: `w[n] = 1`.
- Hann: `w[n] = 0.5 * (1 - cos(2*pi*n/D))`.
- Hamming: `w[n] = 0.54 - 0.46*cos(2*pi*n/D)`.
- Blackman: `w[n] = 0.42 - 0.5*cos(2*pi*n/D) + 0.08*cos(4*pi*n/D)`.

The convention is an explicit option and is never inferred. For the **symmetric** convention, `D=N-1`; for the **periodic** convention, `D=N` (the periodic form is the length-N prefix of the corresponding length-(N+1) symmetric periodic extension). For `N=1`, all four windows define the sole coefficient as `1` under either convention to avoid an undefined denominator and preserve a unit DC gain. For `N=2`, the exact coefficients are:

| Window | Symmetric N=2 | Periodic N=2 |
|---|---|---|
| Rectangular | `[1, 1]` | `[1, 1]` |
| Hann | `[0, 0]` | `[0, 1]` |
| Hamming | `[0.08, 0.08]` | `[0.08, 1]` |
| Blackman | `[0, 0]` | `[0, 1]` |

Window metadata is defined as `CoefficientSum = sum(w[n])`, `CoherentGain = CoefficientSum/N`, `Energy = sum(w[n]^2)`, and `MeanSquare = Energy/N`. `Energy` is the unnormalized sum-of-squares needed for later power normalization; it is not coherent gain. Window application multiplies each input sample by its corresponding coefficient and does not mutate the source series. Window coefficients are deterministic `double` values. T1.2 does not perform spectral analysis or normalization beyond these reported metadata. `WindowFunction.Apply` requires finite sample values and returns a failure for NaN/infinity rather than letting zero-valued coefficients mask invalid input; a nonzero sample/coefficient product that underflows to zero is also an explicit numerical failure. It applies the window by sample index and preserves the source axis without interpreting timestamps as a uniform interval. It preflights a `2*N` sample-operation budget and estimates additional output storage as a temporary array plus immutable series copy; wall-clock and cancellation checks occur during application. Coefficient generation (`WindowFunction.Create`) is deterministic and synchronous and does not accept a `NumericContext`.

## T1.3 spectral estimation contract
For `N` finite real samples and an explicitly selected length-`N` window `w[n]`, the estimator computes the forward DFT using
`X[k] = sum(n=0..N-1, x[n] * w[n] * exp(-i*2*pi*k*n/N))`.
The forward transform is **unnormalized** (no division by `N`); the imaginary exponent is negative. The FFT adapter must use a vetted implementation configured for this exact convention.

The returned one-sided bins have `k = 0..floor(N/2)` and `N/2+1` bins. Frequency coordinates are explicit: `FrequencyCyclesPerSample = k/N`; `Frequency = k/(N*DeltaT)` cycles per the `TimeAxis.SampleIntervalUnit`; and `FrequencyResolution = 1/(N*DeltaT)` in the same reciprocal time unit. For a time unit of seconds, frequency is Hz. The estimator never infers a time-unit conversion.

Let `C=sum(w[n])` and `E=sum(w[n]^2)`. The one-sided **amplitude** estimate is `abs(X[k])/C` for DC, `abs(X[k])/C` for the Nyquist bin when `N` is even, and `2*abs(X[k])/C` for all other bins (including the highest bin for odd `N`). This coherent-gain-corrected amplitude recovers the amplitude of an interior-bin-centered cosine when the window and signal assumptions apply; it is not an unbiased amplitude estimate for off-bin frequencies or arbitrary spectra.

The one-sided **power spectral density** is distinct from amplitude: `P[k] = q[k] * DeltaT * abs(X[k])^2 / E`, with `q=1` for DC and even-length Nyquist, and `q=2` for all other one-sided bins. Its units are input-unit-squared per (cycle per declared time unit), equivalently input-unit-squared/Hz when the declared time unit is seconds; summing `P[k] * FrequencyResolution` corresponds to window-energy-normalized mean-square power. No amplitude-squared quantity is labeled PSD.

If `C` is zero, amplitude normalization is undefined; if `E` is zero, PSD normalization is undefined. These cases are explicit failures (`spectral.zero_coherent_gain` and `spectral.zero_window_energy` respectively); if both are zero, the failure identifies zero coherent gain and includes a warning identifying zero energy. The estimator never replaces or modifies the selected window. This specifically makes symmetric Hann and Blackman windows of length two invalid for spectral estimation, while their window definitions remain valid. Timestamped axes, non-finite samples, length mismatch, cancellation, and exceeded budgets fail explicitly. Frequency resolution, leakage, short-window and off-bin limitations must be retained in result/documentation; no frequency peak or oscillator claim is made in T1.3.

The result reports the applied `UnnormalizedForward` DFT scaling convention, window metadata, frequency resolution, and one-sided bins. Amplitude and PSD factor chains are evaluated using binary mantissa/exponent scaling rather than forming `|X|^2`, `|X|/C`, or other potentially overflowing/underflowing intermediates first. A nonzero mathematically required amplitude/PSD that rounds to zero, or any result outside finite `double` range, returns `spectral.numerical_failure`; no clamp or substitute value is used. DFT coefficients and windowed samples are also checked for finiteness. The `MaxIterations` spectral preflight is a coarse `N * (ceil(log2(N)) + 3)` work estimate; it does not instrument the vendor FFT's internal operations. Memory limits estimate the complex transform buffer and immutable bin output. Cancellation and elapsed-time limits are checked before and after the FFT library call, but cannot interrupt a transform already executing inside the library; this is a documented limitation of the synchronous FFT dependency.

## T1.4 spectral peak-selection contract
Peak detection operates only on the bins in an existing `SpectrumResult`; it does not interpolate between bins or refine frequencies. The local neighborhood is the immediately adjacent bin on each available side. A singleton bin at an edge is compared with its single neighbor. Consecutive bins with exactly equal ranking values form one plateau; a plateau is a local maximum only if its value is strictly greater than each existing outside neighbor, and the lowest-index bin represents that plateau. Thus a fully flat spectrum has no unique peak.

Options use inclusive minimum/maximum frequencies measured in the spectrum's physical unit (`cycles per SpectrumResult.SampleIntervalUnit`); an omitted maximum means the last available bin. `MaximumCandidateCount` must be positive. Minimum separation is explicitly either in FFT-bin distances or in the same physical frequency unit as the spectrum. Candidates are considered in descending ranking value and then ascending bin index; greedy separation retains the stronger candidate and rejects later candidates whose distance is strictly less than the configured minimum. Equal-strength peaks therefore deterministically prefer the lower bin. Candidate order is this same ranking order.

The default ranking metric is one-sided amplitude. One-sided power spectral density is an explicit alternate ranking metric; the metric and value are returned with each candidate. DC and, for even sample counts only, the Nyquist endpoint are excluded by default and can each be enabled independently. Endpoint eligibility does not change the local-neighbor comparison: an excluded endpoint can still prevent an adjacent bin from being a local maximum. Frequency-range limits and endpoint flags filter candidates after local maxima are found and apply to the plateau's lowest-index representative only. Thus, if a range excludes that representative while including another bin in the same plateau, the plateau is omitted.

An all-zero ranking spectrum returns a successful empty result with a `peak.zero_spectrum` warning. A nonzero flat ranking spectrum with multiple bins returns a successful empty result with a `peak.flat_spectrum` warning. A one-bin nonzero spectrum is treated as its single DC candidate when DC is enabled; otherwise it returns `peak.no_candidates`. Other spectra with no eligible local maxima also return an empty result with `peak.no_candidates`. The detector also verifies that `FrequencyResolution` is the exponent-scaled reciprocal of `SampleCount * SampleInterval`; inconsistent spectrum metadata fails as `peak.invalid_spectrum`. A candidate is only an FFT-bin location supported by the selected spectrum and resolution; it is not asserted to be the exact underlying oscillator frequency. Peak selection is deterministic and does not modify the source spectrum.

## T1.5 integrated signal-processing contract
`SignalProcessingPipeline.Analyze` composes the existing preprocessing, window application, spectral estimation, and peak detection APIs. `SignalProcessingPipelineOptions` explicitly selects no preprocessing, mean removal, or linear detrending; its defaults are mean removal, a symmetric rectangular window, and the default peak options. Invalid public enum values are rejected by the options constructor. The immutable pipeline result retains each stage result, while its immutable `SignalProcessingDiagnostics` provides a cross-stage summary: input count and sampling units, preprocessing method and fitted values/RMS when applicable, window type/convention/coherent gain/energy, DFT scaling, frequency resolution, selected peaks, ordered warnings, algorithm descriptor/version, and option/output schema versions with the immutable effective options. The enclosing `NumericResult` carries the same aggregated success warnings. Spectral estimation consumes the immutable `WindowApplicationResult` directly so the coefficients are applied exactly once. A stage failure preserves its error code and warnings and prefixes the message with the failing stage; no stage exception is caught and converted into a success-shaped value.

The pipeline uses one cancellation token and applies `MaxWallClockTime` end-to-end by passing each stage its remaining time and checking at stage boundaries. It preflights the sum of stage work estimates against `MaxIterations` and a conservative combined estimate of operation-owned additional memory against `MaxMemoryMegabytes`; these are estimates, not process-wide hard limits. FFT execution, window coefficient construction, sorting, individual allocations, and runtime work cannot be interrupted mid-operation. The underlying stage budget checks remain enabled as an additional guard.

Pipeline outputs remain limited by FFT-bin resolution. Off-bin energy leaks according to the selected window; detected peaks are candidate bins and are not refined oscillator frequencies. Frequencies above Nyquist alias into the sampled band, and the pipeline cannot detect or correct aliasing because it has no analog-filter or source-band metadata. Very short records have few bins and weak frequency discrimination; normalization can be undefined for windows with zero coherent gain or energy. Missing and infinite observations are rejected by processing stages rather than imputed. Timestamped/irregular axes are not resampled and fail spectral estimation explicitly.

## Synthetic reference suite
Single cosine (known phase/amplitude), multiple separated frequencies, nearby frequencies, linear trend + harmonics, zero signal, pure noise, high noise, irregular/missing samples, short windows, drifted frequency, abrupt regime change. Evaluate reconstruction and parameter error with predeclared tolerances appropriate to signal-to-noise and identifiability; do not set one arbitrary tolerance for all cases.

## Versioned outputs
Algorithm ID/version, parameter schema version, units, training interval, preprocessing settings, fit coefficients, uncertainty/diagnostics, deterministic seed, software version and reproducibility hash.
