# ADR-T5-005: Describe existing spectra and residuals under explicit normalization

- **Status:** Proposed for independent T5.0 review; not accepted for implementation
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

T1 has a specific unnormalized forward DFT, one-sided amplitude and PSD contract with window-energy normalization. A squared FFT magnitude alone is not physical energy. T2 harmonic components may be non-orthogonal over finite records; T2 already exposes reconstruction, residual and RMS.

## Decision proposed

T5 only consumes existing `SpectrumResult`, T2 harmonic results and residual series. Integrated one-sided PSD uses current T1 bin factors and Parseval relation: `sum(P[k]*df)=sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square. Call it that, not total physical energy. Use bin-center frequency inclusion, lower-inclusive/upper-exclusive bands with a defined final endpoint exception, no interpolation, and lower-bin dominant-frequency tie-break. State zero-energy unavailable metrics and DC period unavailability. Carry explicit frequency/value units; `SpectrumResult` currently lacks an obvious value-unit property, so accept a caller-declared value unit or separately approve a metadata extension; T5.0 prefers no T1 contract change.

Harmonic component amplitude/power summaries do not add to total energy absent demonstrated orthogonality. Reuse T2 residual RMS and residual series; T5 statistics may describe residual mean/variance but never label residuals random noise. Residual energy means `sum(r^2)` in value-unit squared, distinct from RMS, and may be unrepresentable. Do not expose goodness-of-fit R-squared until matching original observations/source identity is resolved; no fit result source hash exists. No metric implies forecast skill.

## Alternatives

- **Raw `|X|^2` as energy:** reject; normalization and units are wrong/unstated.
- **Recompute FFT or estimate frequencies:** reject; existing T1 output is authoritative and candidate bins are not refined tones.
- **Sum harmonic amplitude squares:** reject unless finite-record orthogonality is established.
- **Automatic residual noise/whiteness claim:** reject; residuals may contain structure.
- **Change T1 spectrum schema:** defer; not needed if caller supplies value unit and no new dependency is required.

## Consequences and unresolved questions

T5 preserves T1 normalization/window semantics and makes band limits auditable. Exact public band type and unit selection, whether value-unit argument is sufficient, boundary convention, and residual R-squared source alignment are independent review questions. No FFT, fitting algorithm, or T1 API modification is authorized.

## Questions for review

1. Approve the Parseval-normalized mean-square name and band-edge rule?
2. Should callers supply value unit because `SpectrumResult` omits it?
3. Exclude residual R-squared until source identity can be validated?
