# ADR-T5-005: Describe existing spectra and residuals under explicit normalization

- **Status:** T5.0 accepted; T5.5 authorized from `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`; independent review approved F11, exact arithmetic/capacity strategy, and v1 work formulas. Refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99` passed exact-SHA hosted Windows/Ubuntu run #59 (574/574 tests per platform; zero failures/skips and zero build warnings/errors). Final memory approval and external refinement acceptance remain pending.
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

T1 has a specific unnormalized forward DFT, one-sided amplitude and PSD contract with window-energy normalization. A squared FFT magnitude alone is not physical energy. T2 harmonic components may be non-orthogonal over finite records; T2 already exposes reconstruction, residual and RMS.

## Decision

T5 only consumes existing `SpectrumResult`, T2 harmonic results and residual series. Integrated one-sided PSD uses current T1 bin factors and Parseval relation: `sum(P[k]*df)=sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square. Call it that, not total physical energy. Caller-supplied nonblank value units are required because `SpectrumResult` has no value-unit field. The independent reviewer approved the narrow F11 rule: accept `2*h*upper<=1` under exact dyadic comparison, or exact equality to the validated final returned center; no epsilon/ULP widening is allowed. This is a single-coordinate representation-compatibility exception. T1's rounded `df` uses exponent normalization, then each coordinate is formed by `k*df`; the mathematical `df=1/(Nh)` does not describe the exact sequence of rounded operations. Bin centers are lower-inclusive/upper-exclusive except that an upper edge equal to the last returned center includes that final bin. For even N the last center is mathematically Nyquist; for odd N it is mathematically below theoretical Nyquist. A band with no centers has available `+0` power, and relative power is `+0` only when the exact supplied-bin total is positive. Zero-total relative power/centroid/dominant metrics are undefined. No interpolation or partial bins; overlapping bands are allowed. Lower-bin tie-breaking applies to dominant frequency. Total, band, relative, dominant, period and centroid metrics have immutable selection options, and unrequested metrics are not evaluated. The implementation reuses exact fixed-width integer-unit sums and the existing rational converter; independent review approved the capacity bounds and conversion strategy. Final memory approval remains pending.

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

T5 preserves T1 normalization/window semantics and makes band limits auditable. No FFT, fitting algorithm, T1 metadata change, or fit R-squared is authorized. F11 is approved; the public T1 fixtures cover exact representable Nyquist, rounded final centers on both sides of Nyquist, predecessor/successor boundaries, odd-length final-center inclusion and empty odd bands, and supported extreme intervals. Exact-zero centroid sign, common nested deadline origin, generated-label preflight and warning-retention inventory are refined under F26–F28. F29 coverage and exact-SHA hosted validation are complete; final memory review and formal acceptance remain open.

F11 approved policy: a finite upper bound is accepted if it is at/below exact theoretical Nyquist, or exactly equals the validated final T1 returned coordinate. Public evidence includes an even-N returned coordinate above exact Nyquist and its successor rejection, a final coordinate below Nyquist, exactly representable Nyquist and adjacent boundaries, odd-length final-center-only inclusion, an empty valid odd-length band, and an extreme interval. No T1 change or tolerance around the exception is made.

## Refinement findings and validation status

- **F26:** pass sign zero to the existing rational converter for an exactly zero centroid numerator when total PSD is positive. Return available canonical `+0`, with no underflow warning; zero total remains undefined. A positive nonzero numerator that rounds to zero remains available `+0` with `analysis.nonzero_underflow`.
- **F27:** nested T5.1 receives its remaining wall-clock budget and elapsed-time provider from the same captured reservation timestamp, preventing reservation-to-start time from extending its deadline. Outer cancellation, memory reservation, failure/warning propagation and final publication checkpoint remain intact; Core is unchanged.
- **F28:** generated unit-label lengths are preflighted before allocation, with safe arithmetic and existing trim semantics. The residual estimate includes retained/copied fit-warning references, bounded by the T2 warning contract; exact-capacity band storage is transferred once through `MoveToImmutable`.
- **F29:** scientific/execution requirement-to-test mapping and preliminary benchmarks are recorded in `T5-TEST-PLAN.md`, `T5-NUMERICAL-SPEC.md`, and the benchmark README. These records are implementation evidence, not formal T5.5 acceptance.

## Remaining review gates

1. Approve the final source-inventoried spectrum and residual memory formulas and runtime/measurement evidence.
2. Verify exact-SHA hosted Windows/Ubuntu validation for the refinement and formally accept implementation only after independent review.
3. Keep fit R-squared excluded until source identity/alignment is approved.
