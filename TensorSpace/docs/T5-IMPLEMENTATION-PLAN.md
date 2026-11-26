# T5 Descriptive Analysis — Implementation Plan

**Status:** T5.0–T5.3 are accepted and closed. T5.4 implementation is authorized from accepted baseline `933b5d7a3624b0792a2ccf4585161f5c725c2e74`; implementation and local validation are in progress. Independent approval of the memory estimate/source inventory, exact-SHA hosted validation and external independent implementation review remain pending. T5.5–T5.6 remain gated.

## Decision status

- **Accepted existing contracts:** all T0–T4 APIs, numerical behavior, versions and resource formulas remain unchanged; .NET 10 and the existing three-package graph are retained.
- **Review decisions incorporated:** metric availability/selections, exact statistics and difference arithmetic, slope-only trend results, turning-point value-bit preservation, and spectrum band bounds are fixed as described in the T5.0 numerical/contract documents.
- **Accepted sequence:** T5.1 through T5.6 remain serial. T5.0 authorized T5.1; separate instructions authorized T5.2, T5.3, and now T5.4. T5.4 acceptance does not authorize T5.5.
- **Alternatives considered:** replacing existing regression, making new assemblies/dependencies, starting all analyses in parallel, and optimizing rolling computations before evidence; prefer existing SignalProcessing APIs and a reviewable gated sequence.
- **Remaining gates:** No T5.0–T5.3 acceptance gates remain. F3 was resolved before extending the shared fixed-width converter; the helper contracts and eight focused tests are recorded in the numerical specification. F16–F20 are resolved and T5.3 is accepted following external independent review and exact-SHA hosted validation. T5.4 is authorized from `933b5d7a3624b0792a2ccf4585161f5c725c2e74`; final v1 memory-estimate approval, exact-SHA hosted validation and external independent review remain open. F4's additional independently derived literal-bit fixtures are due in T5.6; F11 remains mandatory for T5.5; F21–F22 are nonblocking T5.6 work. Do not begin T5.5.
- **Deferred:** package publication, release tags, robust statistics, additional derivative/turning algorithms, forecasting and all explicitly excluded scope remain deferred.

## Global boundaries

- Preserve all accepted T0–T4 public contracts, outputs, package references and resource formulas. Target .NET 10 and extend only `TensorSpace.SignalProcessing`; no new production dependency/project/package.
- Implement only approved contracts in `T5-ANALYSIS-CONTRACTS.md`; do not resolve open numerical/API choices by coding assumptions.
- Each milestone begins with an approved scoped API and numerical specification, then tests derived from independent expectations, implementation, targeted/full validation, independent review, and explicit gate acceptance before the next dependent milestone.
- All algorithms are descriptive. No forecasts, inferred future turning points, finance semantics, smoothing selection, frequency refinement or model selection.
- Every milestone retains stable `analysis.*` errors, immutable results, descriptors/versioning, explicit units and alignment, deterministic failure, context cancellation/time/budget handling, and all-or-nothing publication.

## Proposed order and gates

### T5.1 — Descriptive statistics
**Depends on:** accepted T5.0 design. T5.1 formulas, API selection shape, units, signed zero, underflow, numerical failure, work estimate and approved version-1 memory estimate are fixed.

**Boundary:** count, min, max, range, arithmetic mean, population/sample variance and standard deviation, RMS, mean absolute deviation about the arithmetic mean, net change. Finite input; spacing-independent metrics accept uniform/timestamp axes. No quantiles or robust/shape statistics.

**Implementation constraints:** extract the private T4 exact accumulator/mean converter to internal SignalProcessing.Numerics only after proving unchanged arithmetic, signed zero, cancellation order, exact-bit tests and T4 resource v1. Compute mean from exact integer units with correctly rounded ties-to-even conversion. Compute variance using exact `C=N*sum(u^2)-sum(u)^2` in fixed-width integer units; use exact-rational/scaled converters for variance, standard deviation, RMS and exact-mean MAD. Never center on the rounded mean or use raw-moment floating subtraction. Correctly rounded nonzero underflow is allowed; requested final overflow fails. Apply immutable metric selection and explicit Available/MathematicallyUndefined/NotRequested states; do not evaluate unrequested metrics.

**Implementation status:** added `AnalysisMetric`, selection/options/result contracts, stable error/warning codes, exact statistics, approved resource estimates, deterministic checkpoints, independent BigInteger rational references, F9/F10 fixtures, signed-zero/underflow cases, extreme and mixed-scale cases, exact rational/square-root midpoint tests, and exact estimator/public budget-boundary tests. The T4 accumulator extraction is isolated in commit `e8a27b5`; the post-extraction T4 regressions pass. Local Release validation passes: build 0 warnings/errors and 442 tests (Core 34, SignalProcessing 384, Serialization.Json 24), 0 failed/skipped. All three packages and the isolated consumer using T5.1 mean/RMS pass locally. Exact implementation commit `722603ec1e3bc02292d2186f0315fe8a255eb3ee` passed hosted Windows/Linux run [#45](https://github.com/MarbleTree/TensorSpace/actions/runs/45704930114), including 442 tests per platform, package builds, and both consumers. Independent review accepted T5.1 with no blocking findings; F9 and F10 are resolved. The approved v1 memory estimate is `1368+8*L(mask)`; benchmark/accounting limitations are in `T5-NUMERICAL-SPEC.md`. T5.2 was separately authorized; see its implementation record below. No T4 arithmetic or resource contract changed.

### T5.2 — Differences and derivative estimates
**Authorization/baseline:** authorized by the T5.2 implementation instructions against `391441ca92a83e8cd069ddfd3d76c2fcc4b75c18`. F3 prerequisite commit: `3ef00e54762189adaadf6c2599c430eb4a35d7d0`.

**Boundary:** causal backward raw first/second differences and separately named divided-difference estimates. No padding, future reads, forward/central/higher-order schemes.

**Acceptance:** ramp and quadratic analytical cases; exact finite-difference sinusoid gain/phase; mandatory `[2^1023, 2^-1074, -2^1023] -> -2^-1073` bit fixture; exact raw stencils and direct quotient conversion without raw-numerator representability; signed correctly-rounded underflow; units/locations/counts; mapping composition after SMA; causal prefix invariance; T4 unchanged; resource/cancellation and regression gates.

**Implementation and validation record:** four public operations return separate immutable results with distinct descriptors. Raw stencil terms are accumulated exactly; divided methods use normalized exact binary64 interval significands and direct correctly rounded rational conversion. F3's helper contracts and targeted tests preceded the shared converter extension. Development-stage numerical review found a zero-spill `TryShiftLeft` boundary issue; the fix and regression fixture were rechecked. The focused differential test class passed 22/22. A Release benchmark covered both deterministic signal classes, all four operations, N=1,000/10,000/100,000/1,000,000 and power/non-power-of-two intervals; environment, medians, throughput, cumulative allocation, estimated memory and limitations are in `T5-NUMERICAL-SPEC.md`. The approved memory estimates are `4,096+16*K` bytes for raw results and `4,096+16*K+24+2*L` for divided results; they are source-inventoried engineering estimates, not peak-live guarantees. Full local Release regression/package/consumer validation and exact-SHA hosted Windows/Linux validation passed. Independent acceptance found no blocking numerical or architectural findings. See the acceptance and finding record in `T5-NUMERICAL-SPEC.md` and `migration-log.md`.

### T5.3 — Trend analysis
**Depends on:** T5.1 summary metrics and the existing T2 centered regression contract; independent acceptance of rolling reuse and R-squared behavior.

**Boundary:** endpoint change/slope, global centered OLS with fit intercept/slope/residual RMS/R-squared, and trailing complete-window OLS. No direction classification. Reuse T2 `HarmonicRegressor.Fit` with empty frequencies and trend enabled. Repository source confirms p=2, minimum N=2, centered coordinates and no constant-input rejection in this fit path. T1 `SignalPreprocessor.DetrendLinear` is an independent test reference, not a second solver.

**Acceptance:** independently derived line/ramp/quadratic/constant fixtures; compare T2-backed global trend to T1 detrending output; centered versus endpoint slopes; physical/sample units; exact centered SST and scaled residual SSE; constant R-squared unavailable; negative R-squared retained with explicit warning, never silently clamped; rolling alignment/prefix stability; rank/minimum samples. Global work v1 is `T2WorkV2(N,2)+3N+4=29N+36`, including analyzer validation, T2 fit and separate exact source/residual passes. Trailing work remains `N+O*(T2WorkV2(w,2)+4w+2)=N+O*(30w+34)`. Preserve the approved memory formulas and test the public minimum nested whole-MiB reservation before validation/allocation, including a T2 workspace boundary crossing. Use one operation stopwatch and cancellation token, passing remaining time to each fit; test later-window time expiry, source/residual checkpoints, concurrent calls, atomicity and final publication after the complete typed `NumericResult` and immutable warnings exist. Integrate identity/SMA-2/3/5 offsets; test odd/even windows, w=2 and w=N against standalone T2. No forecasting claim.

**F16–F20 refinement and acceptance:** corrected the global work inventory and formula; added safe nested and minimum outer MiB calculations with actionable diagnostics and downward rounding; completed a deterministic Release benchmark matrix; added scientific/execution coverage; and constructed complete successful results including immutable warnings before the final checkpoint. The external independent reviewer accepted the implementation after exact-SHA Windows/Ubuntu run #52 passed. The approved aggregate memory estimate and T2 reuse remain unchanged. F16–F20 are resolved.

**Acceptance:** implementation SHA `76646c00fa4ff68ca2d16427d164cea6375b4712` passed external independent review and exact-SHA hosted run #52 on Windows and Ubuntu: 517 tests/platform (Core 34, SignalProcessing 459, Serialization.Json 24), zero failures/skips, zero compiler warnings/errors, all three production packages, and both consumers. F16–F20 are resolved. Approved work estimates are `29*N+36` globally and `N+O*(30*w+34)` trailing. Approved memory estimates remain `T2MemV2(N,2)+4032+4096+unitLabelBytes` globally and `T2MemV2(w,2)+16*w+2*O*sizeof(TrendWindowSummary)+4032+4096+unitLabelBytes` trailing; retain runtime summary-size calculation and conservative whole-MiB nested reservation. They are engineering estimates, not peak-live or cumulative-allocation limits. F21–F22 are nonblocking T5.6 carry-forward findings.

### T5.4 — Observed turning points
**Authorization/baseline:** authorized from accepted SHA `933b5d7a3624b0792a2ccf4585161f5c725c2e74`. The T5.3 accepted 517-test baseline is a required regression gate. No runtime dependency on T5.2/T5.3.

**Boundary:** strict extrema and exact flat plateaus only, with no prominence, thresholds, minimum separation or prediction.

**Acceptance:** monotone/constant/strict/plateau/endpoint/equal-zero and mixed-signed-zero plateau fixtures; reported plateau value bit pattern equals the original value at lower-middle representative; exact location-versus-confirmation-versus-availability assertions; prefix comparisons limited to confirmed points; mapped coordinates after SMA; deterministic chronological ordering; finite-input/count/resource/cancellation behavior. Version-1 work must preflight `4*N-4` and report realized `2*N+2*K`; version-1 memory is submitted as `2*(N-2)*sizeof(TurningPoint)+4,096` with a source inventory and runtime size, pending independent approval. Release benchmark covers five signal patterns at 1k/10k/100k/1m with three warmups/seven repetitions and independent numerical validation outside timing. Full regression, package, scientific and isolated external consumer validation must pass before review/hosted closure.

### T5.5 — Spectral, harmonic and residual descriptions
**Depends on:** T5.1 metrics; verify T1 PSD normalization, caller-supplied value unit, theoretical Nyquist/band-center rules and metric-selection behavior; fit `R²` remains excluded absent source identity.

**Boundary:** describe existing `SpectrumResult`, T2 harmonic components and T2/T4 residuals only. No FFT, frequency refinement, fit, residual-noise classification or additive component-energy assumption.

**Acceptance:** independent Parseval fixtures for rectangular and tapered windows, DC/even-N Nyquist, odd-N theoretical Nyquist versus final returned center and one-sided interior factors; exact supported bands, final-bin inclusion, empty-band zero, overlap and metric-subset tests; scaled PSD integration/centroid/relative ratios; zero-total and DC period undefined states; units, leakage/resolution/window effects; harmonic nonorthogonality; residual selections reuse T5.1 and T2 RMS, optional energy is only evaluated when selected; no fit R²; API/resource/cancellation tests.

### T5.6 — Scientific integration and release
**Depends on:** T5.1–T5.5 independently accepted and implementation gates passed.

**Boundary:** integration examples, resource review, reproducible benchmarks, package dependency check and compatibility/release review. No package publication or new algorithm family.

**Acceptance:** all analytical/stability/causality/coordinate/unit/resource suites; complete Release build and all existing plus new tests on Windows and Linux; all three packages remain .NET 10 and dependency IDs/versions unchanged; scientific examples use only public API; clean isolated external NuGet consumer builds/runs; no new dependencies; independent cross-platform architecture/numerical review; roadmap/log and package READMEs accurately describe shipped capability. Report hardware/runtime and benchmark methodology; make no arbitrary speed guarantee.

## Review gates and stop conditions

1. T5.0 independent architecture and numerical design approval authorizes T5.1 only.
2. T5.1–T5.3 have passed their independent review and hosted validation gates and are accepted and closed. F3 was a T5.2 precondition and is resolved. T5.4 is authorized from `933b5d7a3624b0792a2ccf4585161f5c725c2e74`; T5.5 remains unauthorized.
3. Any changed T0–T4 behavior, T4 work/memory formula, package dependency, API/unit/coordinate convention, or unresolved numeric policy stops implementation for a revised design approval.
4. Release gate requires independently derived numerical oracles; the production implementation cannot serve as its own oracle.
5. F4 requires additional independently derived literal-bit rational and square-root rounding fixtures during T5.6, preserving BigInteger references. F11 remains a mandatory T5.5 acceptance condition: returned binary64 spectrum frequency coordinates may be rounded relative to the exact theoretical Nyquist boundary; consumers must be able to use the returned final-bin frequency as a band boundary without contradictory domain validation.
6. No release tag, package publication, or Aetherion behavior change is included.

## Accepted review findings and T5.6 carry-forward

- **F12:** the second divided-difference squared interval significand is currently computed inside the output loop. The numerical specification describes this source behavior. Hoisting it is deferred to T5.6; do not assume compiler optimization.
- **F13:** the final execution checkpoint currently precedes `ConvertResult` constructing the public typed result from the internal computation. The remaining construction is bounded. Evaluate moving the checkpoint after typed-result construction during T5.6 execution-contract hardening; no T5.2 production change is required.
- **F14:** T5.6 will compare the existing correctly rounded mean converter with divisor one for raw differences, exact power-of-two interval conversion, more efficient general rational conversion, and hoisted interval-square calculation. Use matched reproducible benchmarks and independent expected-bit tests; preserve rounding/failure behavior and do not add approximate modes.
- **F15:** the development-stage numerical/implementation and resource reviews are distinct from the external independent acceptance review. The latter inspected commits `3ef00e54762189adaadf6c2599c430eb4a35d7d0`, `8fe4880544f4173f80341fde1deee432a52a25e5`, and `a360ef7e1dad976308d49bed0d64de0f0fee8019`, including APIs, arithmetic/rounding/failures, immutable results, coordinates/causality, F3 helper contracts, resource estimate v1, and actual run #48 job evidence. It found no blocking numerical or architectural findings. Run #49 has a successful workflow conclusion; its individual job logs were not independently inspected. The resource estimate remains an engineering estimate, not a peak-live bound.
- F4 additional literal-bit rational/square-root fixtures remain due in T5.6. F11 remains a mandatory T5.5 acceptance condition. **F21 — Allocation pressure (T5.6, nonblocking):** profile temporary strings in per-observation execution loops and cumulative allocations from repeated T2 fits with reproducible profiling and matched Release benchmarks; preserve exact arithmetic, T2 semantics, cancellation/time checkpoints and atomic publication, with no alternate rolling solver absent design approval. **F22 — Concurrent numerical-result coverage (T5.6, nonblocking):** compare full outputs, metric states, coordinates and relevant diagnostics with sequential references on the same runtime; do not assert cross-platform T2 bitwise identity. T5.3 is accepted and closed; T5.4 implementation is authorized and its external closure gates are pending.

## Sequence rationale

T5.4 is mathematically independent of T5.2/T5.3, but remains after them in the approved serial plan to minimize unreviewed contract churn and keep acceptance/review gates linear. Its separate authorization does not authorize T5.5.
