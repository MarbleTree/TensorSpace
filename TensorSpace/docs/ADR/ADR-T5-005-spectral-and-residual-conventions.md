# ADR-T5-005: Describe existing spectra and residuals under explicit normalization

- **Status:** T5.0 and T5.5 accepted and closed. T5.5 refinement `79473d3b328c59ef9294208c73ae2dfc918a5b99`, based on accepted baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`, was independently accepted after inspection of exact-SHA Windows/Ubuntu run #59. The reviewer approved F11/F26–F29, exact arithmetic/capacity bounds, and v1 work/memory formulas. Run #59 passed 574/574 tests per platform with zero failures/skips/build warnings/errors, all three production packages and both consumers. T5.6 is ready for separate authorization, not authorized.
- **Date:** 2026-11-25
- **Decision owner:** TensorSpace numerical review

## Context

T1 has a specific unnormalized forward DFT, one-sided amplitude and PSD contract with window-energy normalization. A squared FFT magnitude alone is not physical energy. T2 harmonic components may be non-orthogonal over finite records; T2 already exposes reconstruction, residual and RMS.

## Decision

T5 only consumes existing `SpectrumResult`, T2 harmonic results and residual series. Integrated one-sided PSD uses current T1 bin factors and Parseval relation: `sum(P[k]*df)=sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square. Call it that, not total physical energy. Caller-supplied nonblank value units are required because `SpectrumResult` has no value-unit field. The independent reviewer approved the narrow F11 rule: accept `2*h*upper<=1` under exact dyadic comparison, or exact equality to the validated final returned center; no epsilon/ULP widening is allowed. This is a single-coordinate representation-compatibility exception. T1's rounded `df` uses exponent normalization, then each coordinate is formed by `k*df`; the mathematical `df=1/(Nh)` does not describe the exact sequence of rounded operations. Bin centers are lower-inclusive/upper-exclusive except that an upper edge equal to the last returned center includes that final bin. For even N the last center is mathematically Nyquist; for odd N it is mathematically below theoretical Nyquist. A band with no centers has available `+0` power, and relative power is `+0` only when the exact supplied-bin total is positive. Zero-total relative power/centroid/dominant metrics are undefined. No interpolation or partial bins; overlapping bands are allowed. Lower-bin tie-breaking applies to dominant frequency. Total, band, relative, dominant, period and centroid metrics have immutable selection options, and unrequested metrics are not evaluated. The implementation reuses exact fixed-width integer-unit sums and the existing rational converter; independent review approved the capacity bounds and conversion strategy. The version-1 work and source-inventoried memory formulas are approved and recorded in `T5-NUMERICAL-SPEC.md`; these are operation-owned engineering estimates, not measured peak-live limits, cumulative-allocation ceilings or process caps.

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

T5 preserves T1 normalization/window semantics and makes band limits auditable. No FFT, fitting algorithm, T1 metadata change, or fit R-squared is authorized. F11 is accepted; the public T1 fixtures cover exact representable Nyquist, rounded final centers on both sides of Nyquist, predecessor/successor boundaries, odd-length final-center inclusion and empty odd bands, and supported extreme intervals. Exact-zero centroid sign, common nested deadline origin, generated-label preflight and warning-retention inventory are resolved under F26–F28; F29 coverage and exact-SHA hosted validation are accepted. T5.5 is independently accepted and closed. F30 timing variability and F31 documentation/validation traceability remain nonblocking T5.6 carry-forwards.

F11 approved policy: a finite upper bound is accepted if it is at/below exact theoretical Nyquist, or exactly equals the validated final T1 returned coordinate. Public evidence includes an even-N returned coordinate above exact Nyquist and its successor rejection, a final coordinate below Nyquist, exactly representable Nyquist and adjacent boundaries, odd-length final-center-only inclusion, an empty valid odd-length band, and an extreme interval. No T1 change or tolerance around the exception is made.

## Refinement findings and validation status

- **F26:** pass sign zero to the existing rational converter for an exactly zero centroid numerator when total PSD is positive. Return available canonical `+0`, with no underflow warning; zero total remains undefined. A positive nonzero numerator that rounds to zero remains available `+0` with `analysis.nonzero_underflow`.
- **F27:** nested T5.1 receives its remaining wall-clock budget and elapsed-time provider from the same captured reservation timestamp, preventing reservation-to-start time from extending its deadline. Outer cancellation, memory reservation, failure/warning propagation and final publication checkpoint remain intact; Core is unchanged.
- **F28:** generated unit-label lengths are preflighted before allocation, with safe arithmetic and existing trim semantics. The residual estimate includes retained/copied fit-warning references, bounded by the T2 warning contract; exact-capacity band storage is transferred once through `MoveToImmutable`.
- **F29:** scientific/execution requirement-to-test mapping and preliminary benchmarks are recorded in `T5-TEST-PLAN.md`, `T5-NUMERICAL-SPEC.md`, and the benchmark README. Independent review accepted these refinements for T5.5 closure.

## Accepted closure and T5.6 carry-forwards

The independent reviewer inspected run #59 logs for Windows job [140095036552](https://github.com/MarbleTree/TensorSpace/actions/runs/45873618394/job/140095036552) and Ubuntu job [140095036105](https://github.com/MarbleTree/TensorSpace/actions/runs/45873618394/job/140095036105), accepted exact-SHA refinement `79473d3b328c59ef9294208c73ae2dfc918a5b99`, and approved the v1 resource formulas in `T5-NUMERICAL-SPEC.md`. Documentation SHA `e7ffb67461ea07482c3d435ef07133ed04199856` passed workflow #60; the reviewer verified the workflow conclusion only, not its individual job logs.

F30 (T5.6, nonblocking): investigate the relative-only B8 versus All-metrics B8 ordinary-scale timing difference using matched Release conditions, varied order and adequate warmup; establish no cause without reproducible evidence. F31 (T5.6, nonblocking): retain the supplied-PSD test/fixture reachability explanation, avoid inferring individual-test retention from total counts, and benchmark approximately one million returned bins where practical while distinguishing N observations from K one-sided bins. At the time of this ADR review, T5.6 awaited separate authorization; the owner authorization and current findings are tracked in the validation report and migration log. Keep fit R-squared excluded until source identity/alignment is approved.
