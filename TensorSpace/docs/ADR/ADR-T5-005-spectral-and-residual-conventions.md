# ADR-T5-005: Describe existing spectra and residuals under explicit normalization

- **Status:** T5.0 accepted; T5.5 authorized from `fb3c9ca24f638db48e70cf581aeaf6f29b31f245` and in implementation; F11/exact arithmetic/resource decisions remain provisional pending independent approval
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

T1 has a specific unnormalized forward DFT, one-sided amplitude and PSD contract with window-energy normalization. A squared FFT magnitude alone is not physical energy. T2 harmonic components may be non-orthogonal over finite records; T2 already exposes reconstruction, residual and RMS.

## Decision proposed

T5 only consumes existing `SpectrumResult`, T2 harmonic results and residual series. Integrated one-sided PSD uses current T1 bin factors and Parseval relation: `sum(P[k]*df)=sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square. Call it that, not total physical energy. Caller-supplied nonblank value units are required because `SpectrumResult` has no value-unit field. The earlier strict band domain `0<=lower<upper<=theoreticalNyquist` is in conflict with F11 where a returned final T1 center rounds above exact Nyquist. The implementation provisionally accepts `2*h*upper<=1` under exact dyadic comparison, or exact equality to the validated final returned center; no epsilon/ULP widening is allowed. This is a narrow representation-compatibility exception and remains pending independent approval. T1's rounded `df` uses exponent normalization, then each coordinate is formed by `k*df`; the mathematical `df=1/(Nh)` does not describe the exact sequence of rounded operations. Bin centers are lower-inclusive/upper-exclusive except that an upper edge equal to the last returned center includes that final bin. For even N the last center is mathematically Nyquist; for odd N it is mathematically below theoretical Nyquist. A band with no centers has available `+0` power, and relative power is `+0` only when the exact supplied-bin total is positive. Zero-total relative power/centroid/dominant metrics are undefined. No interpolation or partial bins; overlapping bands are allowed. Lower-bin tie-breaking applies to dominant frequency. Total, band, relative, dominant, period and centroid metrics have immutable selection options, and unrequested metrics are not evaluated. The provisional implementation uses fixed-width exact integer-unit sums and rational conversion; its capacity and midpoint-conversion proof remains open for independent review.

Harmonic component amplitude/power summaries do not add to total energy absent demonstrated orthogonality. Residual options select descriptive statistics and optional squared residual sum independently; the fit overload reuses T2 residual RMS only when requested. An unrequested unrepresentable energy/statistic cannot fail another selected metric. Residual energy means `sum(r^2)` in value-unit squared, distinct from RMS. Do not expose goodness-of-fit R-squared until matching original observations/source identity is resolved; no fit result source hash exists. No metric implies forecast skill.

Correctly rounded positive underflow to `+0` is permitted; final overflow of a requested metric fails. `analysis.nonzero_underflow` is emitted only when the exact calculation establishes a nonzero pre-rounding result. T5 cannot recover information already rounded to zero in T1's stored PSD bins.

## Alternatives

- **Raw `|X|^2` as energy:** reject; normalization and units are wrong/unstated.
- **Use the last odd-N bin as theoretical Nyquist:** reject; the final returned center is `floor(N/2)*df`, below `N*df/2` for odd N.
- **Fail unrequested metric overflow:** reject; options permit callers to request only metrics they need.
- **Recompute FFT or estimate frequencies:** reject; existing T1 output is authoritative and candidate bins are not refined tones.
- **Sum harmonic amplitude squares:** reject unless finite-record orthogonality is established.
- **Automatic residual noise/whiteness claim:** reject; residuals may contain structure.
- **Change T1 spectrum schema:** defer; not needed if caller supplies value unit and no new dependency is required.

## Consequences and unresolved questions

T5 preserves T1 normalization/window semantics and makes band limits auditable. No FFT, fitting algorithm, T1 metadata change, or fit R-squared is authorized. T5.5 implementation is underway; exact reduction/correctly-rounded-underflow tests, F11 boundary approval, and v1 DTO/resource/allocation review remain closure gates.

F11 implementation candidate: a finite upper bound is accepted if it is at/below exact theoretical Nyquist, or exactly equals the validated final T1 returned coordinate. Independent approval must verify above/below/equality/one-ULP fixtures, including an even-N returned coordinate above the exact boundary. This candidate does not change T1, relax all nearby bounds, or make the pre-existing strict Nyquist text an accepted amended contract.

## Questions for review

1. Independently verify exact dyadic Nyquist membership, rounded T1 final centers, above/below/equality/one-ULP and empty/final-bin fixtures before accepting F11.
2. Independently verify fixed-width selected-metric reductions, converter capacity/ties/underflow/overflow and no failure from unrequested power/energy.
3. Keep fit R-squared excluded until source identity/alignment is approved.
