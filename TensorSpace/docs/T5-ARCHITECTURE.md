# T5 Descriptive Numerical Analysis — Architecture

**Current authorization/status:** T5.6 is authorized from accepted baseline `6fe61ca5b1129cc3b4242dc061cf1d8dccaac622` and in progress. T5.0–T5.5 remain accepted; T5.6 is not independently accepted or closed. The owner confirms that TensorSpace exposes independent, optionally composable mathematical capabilities rather than a prescribed methodology. No mandatory pipeline, finance-specific assumptions, or application orchestration is introduced. Historical status statements below describe their original review stages.

**Historical status at T5.5 closure:** T5.0–T5.5 are accepted and closed. T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb`, authorized from baseline `933b5d7a3624b0792a2ccf4585161f5c725c2e74`, passed external independent review and exact-SHA hosted run #55 on Windows and Ubuntu (534/534 tests per platform). The reviewer approved work v1 `4*N-4` preflight / `2*N+2*K` realized and memory v1 `4096+2*(N-2)*Unsafe.SizeOf<TurningPoint>()`; the 32-byte runtime layout and source-inventoried fixed allowance are recorded in `T5-NUMERICAL-SPEC.md`. T5.5 refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99`, based on accepted baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`, passed externally reviewed exact-SHA hosted run #59 on Windows and Ubuntu (574/574 tests per platform; zero failures/skips or build warnings/errors). The reviewer accepted F11 and F26–F29, the exact arithmetic/capacity strategy, and v1 work/memory formulas. At that closure, T5.6 was ready for separate authorization; the owner authorization above supersedes that status. Preserve F4, F12–F15, F21–F24, F30 and F31 for T5.6; F25 is resolved. T0–T4 remain accepted.

## Review basis and baseline

Current implementation findings, local evidence, remaining gates, and explicit non-acceptance status are tracked in `T5.6-VALIDATION-AND-HARDENING.md`.

The original T5 design baseline was `2eef2cf3e4fc28171915c58e4dd97f1a4fb03cdb`; the accepted refined design/documentation HEAD was `590a160bce415b2e6381000036ebb36cef37d7c2`. T5.0 acceptance authorizes T5.1 only. Aetherion's `VISION-AND-REQUIREMENTS.md` and `RESEARCH-PROTOCOL.md` were available during design and establish a separate, domain-specific research consumer; they do not authorize finance semantics in TensorSpace.

The accepted baseline is three .NET 10 production packages: Core (no package dependencies), SignalProcessing (Core plus existing MathNet.Numerics 5.0.0), and optional Serialization.Json (SignalProcessing). The accepted regression baseline is 405 tests, with Windows/Linux Release, scientific-consumer, package, and isolated external-consumer evidence recorded in the existing roadmap/log. T5.0 does not claim a new hosted run.

## Existing functionality to reuse

| Need | Existing capability | T5 design consequence |
|---|---|---|
| Immutable input, units, axes | Core `SampledSeries`, `TimeAxis` | Keep input unchanged; do not add origins to Core axes. |
| Result, warnings, errors | Core `NumericResult<T>`, `NumericWarning` | Use explicit result failure and stable `analysis.*` error codes. |
| Execution | `NumericContext`, `NumericBudget`, cancellation | Per-operation preflight and checkpoint conventions; estimates remain estimates. |
| Identity and algorithm metadata | `AlgorithmDescriptor` | Every T5 algorithm gets a stable ID, version, capability and schema versions. |
| Centered OLS, reconstruction, fit residual/RMS | `HarmonicRegressor.Fit` with no frequencies and trend enabled | Reuse for global/trailing linear trends; do not write an independent regression solver. |
| Mean removal and independent detrend check | `SignalPreprocessor` | Retain as T1 numerical precedent and cross-check for the T2-backed trend result. |
| One-sided FFT spectrum and peak selection | `SpectrumResult`, `SpectrumBin`, `SpectralPeakDetector` | Describe existing bins; do not compute another FFT or refine peaks. |
| Harmonic fit, reconstruction, residual, RMS | `HarmonicRegressor`, `HarmonicFitResult` | Build descriptive residual summaries around the existing fit and residual; do not refit or call residuals random noise. |
| Harmonic model evaluation | `HarmonicModelEvaluator` | T5 does not evaluate/fabricate future coordinates. |
| Trailing SMA and alignment | `SmoothingResult.Diagnostics` | Compose offsets explicitly; do not modify T4 outputs or resource formulas. |
| Package boundary | Current three projects | Add T5 namespaces to SignalProcessing; no package/project/dependency. |

There is no general statistics API in Core. T1 preprocessing has specialized mean/detrending results; it is not a reusable all-statistics contract. T4's exact accumulator and correctly-rounded mean converter were extracted as internal types in `TensorSpace.SignalProcessing.Numerics` in reviewable commit `e8a27b5`; no public accumulator was added. The existing 347 SignalProcessing regressions passed after the move. T4's arithmetic, signed-zero behavior, cancellation sequence and version-1 resource formulas remain unchanged.

## Boundary and namespace proposal

Keep all proposed production contracts in `TensorSpace.SignalProcessing`:

- `TensorSpace.SignalProcessing.Analysis.Statistics`
- `TensorSpace.SignalProcessing.Analysis.Differential`
- `TensorSpace.SignalProcessing.Analysis.Trends`
- `TensorSpace.SignalProcessing.Analysis.TurningPoints`
- `TensorSpace.SignalProcessing.Analysis.Spectral`

These Analysis subnamespaces are accepted. T5.1 statistics, T5.2 differences, T5.3 trends, T5.4 observed local extrema, and T5.5 spectral/residual descriptions are accepted and closed within the existing SignalProcessing assembly; no new package or dependency was introduced. Independent review approved F11, F26–F29, exact arithmetic/capacity bounds, and v1 work/memory formulas; exact-SHA hosted run #59 passed on both platforms. T5.6 builds on this existing API surface; its current status and remaining review gate are in `T5.6-VALIDATION-AND-HARDENING.md`.

The Analysis parent namespace may hold only cross-cutting result/error metadata if needed; avoid a public umbrella API or generic algorithm/pipeline framework. No new package, dependency, finance type, registry, plugin contract, or public Core type is proposed.

## Proposed operation families

1. **Statistics:** exact binary64 accumulation and correctly rounded mean; exact rational central moments `C=NQ-S^2`, and exact-mean MAD; scaled norm/square-root conversion for RMS and standard deviations. Metric selection and explicit Available/MathematicallyUndefined/NotRequested states prevent unrequested overflow. Extract T4's accumulator/converter internally only after preserving T4 arithmetic and budgets. Finite observations on uniform or timestamped axes are eligible because these metrics do not require spacing; net change follows observation order.
2. **Differential:** four separate causal backward operations (raw/divided first and raw/divided second). Exact dyadic short combinations preserve small terms through cancellation; divided results convert the exact quotient without requiring a representable raw numerator. Emit complete outputs only, with endpoint availability, midpoint evaluation for first order and center evaluation for second order. Require uniform sampling; no forward/central methods initially.
3. **Trends:** reuse `HarmonicRegressor.Fit` with an empty frequency list and trend enabled for global and trailing complete-window centered OLS; T2 source confirms `p=2`, `N>=2`, and constant records are accepted. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check, not a second solver. Keep slope values and units only; direction classification is deferred. Define R-squared from scaled residual/source norms, with constant-series unavailability and no silent clamp. Rolling reuse is initially O(Nw), accounts for temporary windows and all nested T2/T5 work, and shares one cancellation/time budget.
4. **Turning points:** deterministic, exact-comparison strict extrema and flat plateaus. Distinguish representative location from confirmation/availability; use lower-middle representative and preserve the original representative sample's binary64 value bits, including signed zero. No thresholds, prominence, minimum separation, future extrema, or retrospective re-ranking.
5. **Spectral/harmonic/residual descriptions:** consume existing `SpectrumResult` and T2/T3 result contracts. Integrate the existing one-sided PSD under its window-energy-normalized mean-square convention; use explicit value units, theoretical Nyquist distinct from the returned final-bin coordinate, selected metrics and exact fixed-width rational reductions. Describe harmonics without assuming component energies add; use existing residuals/statistics and authoritative T2 RMS. Do not expose fit R-squared without source identity. No new FFT, fit, or model selection.

Detailed selection and equations are in `T5-NUMERICAL-SPEC.md`; signatures, invariants, units and failures are in `T5-ANALYSIS-CONTRACTS.md`.

## Coordinates, composition, and causality

Keep each input's local index distinct from its original observation index. Every derived-result contract reports its local-output-to-input offset, mathematical evaluation offset, and availability/confirmation offset. An inherited input-to-original offset remains consumer-owned and is composed explicitly by integer addition; no generic mapping object or implicit mapping parameter is proposed. For the supported unit-stride operations, evaluation locations may be half-sample coordinates. Do not silently attach an origin to `SampledSeries` or infer it from axis length. Consumers compose the existing T4 offset with the T5 local offset; this small arithmetic rule is sufficient, so a generic coordinate-mapping framework is not justified.

Every algorithm declares temporal scope: pointwise, trailing, whole-record, or delayed-confirmation. Prefix consistency applies to already-available causal outputs only. Global statistics/trends and retrospective whole-record spectral summaries may legitimately change when the record grows. Strict extrema at index `i` and plateaus ending at `b` are unavailable until a lower/higher right neighbor has been observed; only confirmed results are compared across prefixes.

## Thread safety, immutability, determinism

Use concrete immutable options, result fields, and `ImmutableArray<T>` collections in the established style. Operations are stateless and safe for concurrent calls, subject to caller-owned inputs being immutable. Do not retain input arrays, mutable workspaces, model-fit artifacts, or partial results. Algorithm identity/options/output versions are fixed and reported. Promise deterministic ordering and deterministic failure classification for a fixed runtime/provider/input/options, not cross-platform bitwise equality where floating-point libraries participate.

## Accepted existing contracts vs proposed decisions

**Accepted existing contracts:** .NET 10; three packages and current dependency graph; finite-input conventions per algorithm; Core result/context/metadata; T1 spectral normalization; T2 centered regression and residual convention; T4 trailing-SMA mapping and budgets. These are not reopened by this proposal.

**Independent review decisions incorporated:** SignalProcessing placement and existing three packages; finite-only input; explicit selected metrics/availability; exact mean and rational central moments; correctly rounded underflow; exact backward stencils; T2 OLS reuse without direction classification; signed-zero plateau-value preservation; PSD-bin-center bands with explicit theoretical Nyquist; all-or-nothing failures for requested overflowing metrics. The independent reviewer approved the narrow exact equality exception for the validated final returned center; no epsilon/ULP widening is allowed. F11 and F26–F29 fixture/implementation requirements are accepted; the mapped evidence is in `T5-TEST-PLAN.md`. F30 and F31 remain T5.6 carry-forwards.

**Alternatives considered:** adding statistics to Core; a new Analysis package; generic result/pipeline/coordinate frameworks; independent regression; normal-equation variance; central/forward derivative APIs; future-dependent prominence detection; new FFT/harmonic implementations. Rejected or deferred for scope, dependency, numerical, causality, or evidence reasons; see ADRs.

**T5.1 acceptance:** independently reviewed and accepted with no blocking findings; hosted Windows/Linux run #45 and documentation run #46 succeeded. Memory estimate v1 is `1368+8*L(mask)`; rationale and limitations are in `T5-NUMERICAL-SPEC.md`. **T5.2 acceptance:** implementation SHA `8fe4880544f4173f80341fde1deee432a52a25e5`, authorized from baseline `391441ca92a83e8cd069ddfd3d76c2fcc4b75c18`, was accepted with no blocking numerical or architectural findings. F3 was resolved in commit `3ef00e54762189adaadf6c2599c430eb4a35d7d0` with documented helper contracts and focused tests. The four differential operations use exact fixed-width stencils and direct rational conversion. Hosted run [#48](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673) passed on Ubuntu job [139627243991](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627243991) and Windows job [139627244164](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627244164); each ran 472 tests with zero failures/skips and passed package and consumer checks. The approved v1 memory estimate is `4096+16*K` bytes for raw results and `4096+16*K+24+2*L` for divided results; it is reasonable based on source inventory but not a peak-live bound. F12-F15 dispositions and independent review attribution are recorded in `T5-NUMERICAL-SPEC.md` and `migration-log.md`; run #49's successful workflow conclusion is recorded, but its individual job logs were not independently inspected. T5.3 aggregate resource/shared-time validation is accepted. T5.4 confirmation alignment is accepted. **Historical T5.5 staging note:** at this earlier stage, F11, capacity/conversion, and work decisions had been reviewed while the memory inventory and refinement/hosted validation were still in progress. That status is superseded by the accepted closure stated above and recorded in `migration-log.md`; the approved version-1 formulas are in `T5-NUMERICAL-SPEC.md`. F4 remains due during T5.6. No fit R-squared is proposed without source identity. Direction classification remains deferred; no new production dependency or JSON schema change was added.

## Deferred capabilities

Median, quantiles, median absolute deviation and other robust estimators; irregular-time derivative/trend/spectral analysis; forward/central/higher-order schemes; adaptive/thresholded/prominence peaks and minimum-separation policies; spectrum interpolation/frequency refinement; autocorrelation, spectral entropy and advanced residual diagnostics; generic temporal coordinate provenance; optimization based on unbenchmarked assumptions; forecasting and domain interpretation.

See `T5-ANALYSIS-CONTRACTS.md`, `T5-NUMERICAL-SPEC.md`, `T5-IMPLEMENTATION-PLAN.md`, `T5-TEST-PLAN.md`, and ADR-T5-001 through ADR-T5-006. T5.0–T5.5 are accepted and closed. T5.4's external acceptance and exact-SHA hosted evidence are recorded in `migration-log.md`; F23–F24, F30 and F31 were nonblocking T5.6 carry-forwards and F25 is resolved through documentation. T5.5 refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99` passed externally reviewed exact-SHA hosted run #59. T5.6 is authorized and remains in progress pending the exact-SHA hosted gate and independent review.
