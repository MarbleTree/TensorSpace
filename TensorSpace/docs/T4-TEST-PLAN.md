# T4 Smoothing — Test Plan

**Status:** T4.0–T4.2 passed independent review. T4.3 implementation and closure passed independent scientific/documentation review; its original hosted run remains unknown and is deferred to T4.4 without a retroactive success claim. T4.4 is authorized. New hardening coverage includes 22 exact-bit/accumulator/rolling fixtures and 18 coherent FFT/harmonic/residual integration cases. Local Release build, full test suite, sample, package packing, external package consumer, and benchmark have passed; exact-commit Windows/Linux hosted evidence remains a release gate. The hosted CI job also runs the scientific sample and package-only external consumer.

## Contract and identity

- Identity preserves every finite input value bit-for-bit, count, value unit, interval/unit, local coordinate order, and input mapping (offset 0); input remains unchanged. Verify zero residual, immutable ownership, deterministic descriptor/diagnostics, and immutable result behavior.
- Option validation: window zero/negative rejected; valid options immutable; SMA-2/3/5 are configurations with one algorithm ID.
- Axis: uniform axis accepted; timestamped axis fails stable code. Non-unit interval/unit preserved. Values with NaN, +Infinity, and -Infinity fail even if source/context policy permits them.
- `NumericResult` success/failure access semantics and exact stable errors; invalid API nulls/options follow documented argument exceptions.

## Analytical sequences and boundaries

For multiple lengths/window sizes, test constant, ramp, impulse at first/interior/last positions, positive/negative step, alternating `(+1,-1)` and scaled alternating signals, and piecewise known values against exact hand-calculated outputs. Include `w=1`, `w=N`, `N=1`, `w>N`, and output count `N-w+1`; confirm no padding, no partial windows, first valid endpoint `w-1`, final endpoint `N-1`, unchanged sample interval/value units, and one output for `w=N`.

Test endpoint mapping for each output (`inputIndex=outputIndex+w-1`) and last/first valid coordinates. Confirm residual is endpoint observation minus output at the same local index, its series count/axis/units match smoothed output, and identity residual is zero. Check both residual and smooth result fail all-or-nothing when a residual subtraction overflows.

## Frequency response and causality

- Generate sinusoidal inputs with known amplitude/phase and frequencies away from DC, Nyquist, and SMA nulls. Compare observed interior amplitude and phase to the full complex SMA response, including positive and negative response lobes.
- Verify exact/near nulls for `ω=2πm/w`, DC gain 1, `w=1`, and even-window Nyquist cancellation; do not assert phase at a null.
- Verify output `TimeAxis` only reports local uniform interval and that mapping is separately available. Run FFT on output: output sample count drives frequency resolution. Run harmonic regression on output: local indices/center are used; original-coordinate mapping is explicit and no existing FFT/harmonic API changes.
- Prefix invariance/future-data independence: for any shared prefix containing complete windows, smoothing values and residuals match when later observations are appended; changing only future samples cannot change earlier outputs. Confirm no look-ahead beyond the trailing window and document unavoidable initial warm-up omission.

## Numerical validation

Use an independent test-only exact reference: decode each binary64 input into integer multiples of `2^-1074`, sum each reference window independently, divide by `w`, and round rationally to nearest-even. Keep oracle implementation separate from production accumulator/conversion code. If production promises correct rounding, require bitwise match for every finite result; otherwise establish and review an alternate measured error bound before shipping.

Cover ±maximum finite, adjacent extreme values, `Math.BitIncrement`/decrement around exponent boundaries, minimum normal, subnormals, mixed magnitudes, exact cancellation with a retained small term, alternating signs, signed zero, all-zero, and representable means whose naive unscaled sum overflows. Check residual overflow. Deterministic seeded fuzz tests compare all windows on manageable sizes. Include analytical expected-value threshold `|error| <= 1e-12*signalScale + 8 ULP(reference)` only for ordinary-scale analytic fixtures; use exact/ULP-oracle assertions for subnormal and near-zero cases.

Long-series drift test uses several long deterministic signals and windows, compares start/middle/end and distributed windows with independent references, records max ULP error, and enforces the chosen numerical contract. Do not claim or infer numerical accuracy before actual results.

For signed zero, require identity and SMA window 1 to preserve exact input bits; require identity residuals to be positive zero. For SMA windows >1, exact-zero sums produce positive zero and negative nonzero means rounded to zero produce negative zero. The independent oracle tests these cases separately.

The 2,130-bit signed bound and 34-limb (2,176-bit) capacity are derived in the numerical specification and tested, including long carry/borrow propagation and remove-before-add active counts. BigInteger is test-only. Correct rounding was compared against an independent rational oracle on 3,000 deterministic mean cases plus randomized full SMA outputs and boundary fixtures. The 15 requested N/window combinations were benchmarked on the recorded Windows hardware with 3 warm-ups and 7 measured repetitions; performance overhead and allocation results are documented. Independent numerical review remains required.

## Execution limits and atomicity

- Already-cancelled and cancellation-during-validation/update/output/residual cases return `smoothing.cancellation_requested`, no result.
- Work budget immediately below estimate fails; exact equality succeeds. Memory estimate boundary behaves likewise. Include estimate arithmetic overflow, max-int-safe counts where representable without allocation via isolated estimator tests, and verify rejection precedes output allocation.
- Wall-clock budget checks at phase/sample boundaries; deterministic testing uses an injectable/internal clock only if existing test conventions support it. Do not depend on flaky sleeps for exact boundaries.
- Input validation failure, numerical failure, cancellation, budget/time limit, and result-finalization failure never expose partial series. Input arrays/series remain unchanged.
- Verify output arrays are immutable/owned, identity sharing is safe, and no mutable temporary escapes.

## Integration, packaging, and release gates

- FFT/spectral and harmonic fitting on smoothed series use the local output index and changed count; verify output frequency resolution from `N-w+1`, unchanged sample interval/units, and unchanged original input. Isolate filter attenuation by comparing a coherent fixture against the endpoint-aligned original segment of identical length, sample interval, FFT binning, and window; separately identify finite-record leakage and window effects.
- Compare sinusoidal amplitude and phase against the full complex response, including the negative-real-lobe pi shift; never assert phase at a null. Use fixed frequencies/amplitudes/phases, document analytical expected values and actual errors, and justify tolerances from binary64 generation/FFT/fitting behavior.
- T4.4 adds direct same-length endpoint-aligned public FFT comparisons for SMA-2/SMA-3/SMA-5, a coherent spectral null, and negative lobes. Compare original and smoothed harmonic fits only after converting fitted phases to the common original coordinate reference. Fit endpoint residuals against complex `1-H(f)`; skip phase and relative-error assertions at zero/null amplitude. Exact binary64 fixtures use hard-coded independently derived bit patterns; preserve the BigInteger oracle as separate randomized regression coverage.
- Harmonic fit checks use transformed sample count and local centered coordinates. Convert coefficients/phases into a common local reference where needed; never compare models with different centers without transforming. Verify reconstruction against the transformed series, then validate snapshot -> JSON -> restore -> evaluation and consumer-owned configuration/offset. Include fractional evaluation, explicit extrapolation opt-in/warning, endpoint residual alignment, and original/local coordinate mappings.
- Compare successful output/residual bit patterns for a prefix, a longer record, and the same prefix with changed future values across identity, SMA-1/2/3/5 and a larger window, ordinary/mixed-scale/subnormal/signed-zero fixtures. Do not promise prefix publication when existing all-or-nothing validation, numerical failure, cancellation, or budget limits fail.
- Reproducible scientific sample: deterministic baseline/trend/multitone input; report algorithm/version, shape, warm-up, offset/delay, analytical response, spectral and harmonic diagnostics, residual characteristics, mapped evaluations, and one model JSON roundtrip. No external data or forecasting/investment claim.
- Clean external NuGet consumer: `scripts/validate-external-consumer.ps1` packs all libraries to a local feed, creates an external .NET 10 project in a unique temp directory, restores through an isolated package cache without project/source references, and exercises smoothing, FFT, harmonic fitting, snapshot/JSON/evaluation, coordinate mapping, package metadata/dependencies, and stable failure behavior. CI runs it on Windows and Linux.
- The standalone `samples/TensorSpace.Smoothing.Benchmarks` harness runs the full count/window matrix with at least 3 warm-ups and 7 measured iterations, deterministic ordinary/mixed-scale inputs, median timing/throughput/allocation, explicit budgets, and independent exact checks on bounded integer windows. Its rolling-sum comparison is explicitly approximate, never an accuracy baseline.
- Full solution Release build/tests with warnings as errors on Windows and Linux. Record exact commit/run, test totals, package checks, external consumer results, scientific example, benchmark environment/results, and any hosted-runner warnings. Existing regression suite must remain unchanged/passing.

## Stage gates

T4.0–T4.3 reviews are complete; the original T4.3 CI status is unknown and explicitly deferred. T4.4 local validation passed: Release build 0 warnings/errors; Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405; 0 failed/0 skipped); scientific sample, all package packs, external package consumer, and benchmark completed. Exact implementation/validation commits, hosted Windows/Linux URLs/results, and remaining limitations are to be recorded in the migration log. Final hosted CI and independent final T4 review are mandatory. If historical T4.3 run details remain unavailable, final T4.4 CI supersedes that gate without retroactive attribution. Do not start T5, additional smoothing algorithms, or Aetherion work before independent final T4 review.
