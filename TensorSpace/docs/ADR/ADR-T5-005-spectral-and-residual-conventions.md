# ADR-T5-005: Describe existing spectra and residuals under explicit normalization

- **Status:** T5.0 accepted; T5.5 remains gated pending its milestone review; F11 is a mandatory acceptance condition
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

T1 has a specific unnormalized forward DFT, one-sided amplitude and PSD contract with window-energy normalization. A squared FFT magnitude alone is not physical energy. T2 harmonic components may be non-orthogonal over finite records; T2 already exposes reconstruction, residual and RMS.

## Decision proposed

T5 only consumes existing `SpectrumResult`, T2 harmonic results and residual series. Integrated one-sided PSD uses current T1 bin factors and Parseval relation: `sum(P[k]*df)=sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square. Call it that, not total physical energy. Caller-supplied nonblank value units are required because `SpectrumResult` has no value-unit field. Bands are finite `0<=lower<upper<=theoreticalNyquist`, where theoretical Nyquist is exact `1/(2h)` for the declared binary64 interval `h`; do not treat the product of rounded `N` and `df` as exact. Bin centers are lower-inclusive/upper-exclusive except that an upper edge equal to the last returned center includes that final bin. For even N the last center is Nyquist; for odd N it is strictly below theoretical Nyquist. A band with no centers has available `+0` power, and relative power is `+0` only when the exact supplied-bin total is positive. Zero-total relative power/centroid are undefined. No interpolation or partial bins; overlapping bands are allowed. Lower-bin tie-breaking applies to dominant frequency. Total, band, relative, dominant, period and centroid metrics have immutable selection options, and unrequested metrics are not evaluated. Scaled sums/products/ratios protect representable metrics from intermediate overflow/underflow.

Harmonic component amplitude/power summaries do not add to total energy absent demonstrated orthogonality. Residual options select descriptive statistics and optional squared residual sum independently; the fit overload reuses T2 residual RMS only when requested. An unrequested unrepresentable energy/statistic cannot fail another selected metric. Residual energy means `sum(r^2)` in value-unit squared, distinct from RMS. Do not expose goodness-of-fit R-squared until matching original observations/source identity is resolved; no fit result source hash exists. No metric implies forecast skill.

Correctly rounded nonzero underflow to signed zero is permitted; final overflow of a requested metric fails. `analysis.nonzero_underflow` is emitted only when the exact/scaled calculation can establish nonzero pre-rounding value. T5 cannot recover information already rounded to zero in T1's stored PSD bins.

## Alternatives

- **Raw `|X|^2` as energy:** reject; normalization and units are wrong/unstated.
- **Use the last odd-N bin as theoretical Nyquist:** reject; the final returned center is `floor(N/2)*df`, below `N*df/2` for odd N.
- **Fail unrequested metric overflow:** reject; options permit callers to request only metrics they need.
- **Recompute FFT or estimate frequencies:** reject; existing T1 output is authoritative and candidate bins are not refined tones.
- **Sum harmonic amplitude squares:** reject unless finite-record orthogonality is established.
- **Automatic residual noise/whiteness claim:** reject; residuals may contain structure.
- **Change T1 spectrum schema:** defer; not needed if caller supplies value unit and no new dependency is required.

## Consequences and unresolved questions

T5 preserves T1 normalization/window semantics and makes band limits auditable. No FFT, fitting algorithm, T1 metadata change, or fit R-squared is authorized. Later implementation gates are the scaled reduction/correctly-rounded underflow tests, theoretical-Nyquist validation, and exact DTO/resource constants.

F11 remains a mandatory T5.5 acceptance condition: returned binary64 spectrum frequency coordinates may be rounded relative to the exact theoretical Nyquist boundary. Consumers must be able to use the returned final-bin frequency as a band boundary without contradictory domain validation.

## Questions for review

1. Verify even/odd length theoretical Nyquist, final returned bin center, empty-band and final-bin fixtures.
2. Verify scaled selected-metric computation and no failure from unrequested power/energy.
3. Keep fit R-squared excluded until source identity/alignment is approved.
