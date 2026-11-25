# T4 Smoothing — Test Plan

**Status:** T4.0 approved. T4.1 identity tests are implemented (17 focused tests pass locally); full Release validation passed on Windows and Linux in GitHub Actions. Independent T4.1 implementation review remains.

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

For signed zero, require identity and future SMA window 1 to preserve exact input bits; require identity residuals to be positive zero. For future SMA windows >1, exact-zero sums produce positive zero and negative nonzero means rounded to zero produce negative zero. The independent oracle must separately test these cases.

T4.2 must independently verify the signed 2,130-bit capacity bound and all intermediate rolling-update invariants for the proposed 34-limb (2,176-bit) accumulator. BigInteger may be used for a prototype or independent oracle. Establish production correct rounding independently and benchmark representative input lengths/window sizes before finalizing SMA estimates.

## Execution limits and atomicity

- Already-cancelled and cancellation-during-validation/update/output/residual cases return `smoothing.cancellation_requested`, no result.
- Work budget immediately below estimate fails; exact equality succeeds. Memory estimate boundary behaves likewise. Include estimate arithmetic overflow, max-int-safe counts where representable without allocation via isolated estimator tests, and verify rejection precedes output allocation.
- Wall-clock budget checks at phase/sample boundaries; deterministic testing uses an injectable/internal clock only if existing test conventions support it. Do not depend on flaky sleeps for exact boundaries.
- Input validation failure, numerical failure, cancellation, budget/time limit, and result-finalization failure never expose partial series. Input arrays/series remain unchanged.
- Verify output arrays are immutable/owned, identity sharing is safe, and no mutable temporary escapes.

## Integration, packaging, and release gates

- FFT/spectral and harmonic fitting on smoothed series use the local output index and changed count; check documented frequency-resolution/window/sample-count consequences. Mapping original indices is applied only explicitly by consumer/test code.
- Clean external NuGet consumer: pack required packages in Release, restore a temporary consumer using package sources/artifacts rather than project references, compile and run identity/SMA calls through public APIs. Ensure dependency graph remains SignalProcessing -> Core and no new assembly or financial dependency appears.
- Full solution Release build/tests with warnings as errors on Windows and Linux. Record exact commit/run, test totals, package checks, and any hosted-runner warnings. Existing regression suite must remain unchanged/passing.

## Stage gates

T4.0 architecture review is complete and T4.1 full Release validation passed locally and in cross-platform CI; exact CI evidence is in the migration log. Independent T4.1 implementation review remains the stop gate. T4.2 numerical oracle and stability criteria are mandatory before SMA release; T4.3 adds scientific integrations; T4.4 adds clean consumer and cross-platform gates. No T4.2 production code is present.
