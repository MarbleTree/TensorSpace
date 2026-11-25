# T4 Smoothing — Test Plan

**Status:** T4.0 approved; T4.1 implementation/validation independently approved. T4.2 focused smoothing tests passed 67/67 and the complete Release suite passed 340/340 locally and on Windows/Linux CI run 29, including independent bitwise oracle checks and 100,000-sample rolling tests. Independent T4.2 numerical/implementation review remains.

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

- FFT/spectral and harmonic fitting on smoothed series use the local output index and changed count; check documented frequency-resolution/window/sample-count consequences. Mapping original indices is applied only explicitly by consumer/test code.
- Clean external NuGet consumer: pack required packages in Release, restore a temporary consumer using package sources/artifacts rather than project references, compile and run identity/SMA calls through public APIs. Ensure dependency graph remains SignalProcessing -> Core and no new assembly or financial dependency appears.
- Full solution Release build/tests with warnings as errors on Windows and Linux. Record exact commit/run, test totals, package checks, and any hosted-runner warnings. Existing regression suite must remain unchanged/passing.

## Stage gates

T4.0 architecture review and T4.1 independent implementation review are complete. T4.2 implementation commit `6f816be0af597a5791940944530fed6dc37590dd` passed full Windows/Linux Release CI run 29. Independent numerical/implementation review is required before stopping. No T4.3 FFT/harmonic integration, further algorithm, or T4.4 release work is authorized in this milestone.
