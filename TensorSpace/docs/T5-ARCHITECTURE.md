# T5 Descriptive Numerical Analysis — Architecture

**Status:** T5.0 design refinement incorporating independent review decisions. The architecture and capability boundaries are approved in principle; final T5.0 approval is requested. T0–T4 remain accepted. No T5 production API or algorithm is implemented or authorized.

## Review basis and baseline

This design records repository baseline `2eef2cf3e4fc28171915c58e4dd97f1a4fb03cdb` (clean worktree at review start). Reviewed the TensorSpace and Aetherion READMEs/architecture/roadmaps and migration histories; Core, numerical, T2/T3/T4 design documents and ADRs; all production project READMEs; relevant Core, preprocessing, spectral, harmonic, smoothing and JSON contracts; tests; the scientific smoothing consumer; benchmark documentation; external NuGet consumer script; and the Windows/Linux CI workflow. Aetherion's `VISION-AND-REQUIREMENTS.md` and `RESEARCH-PROTOCOL.md` are available. They establish a separate, domain-specific research consumer; they do not authorize finance semantics in TensorSpace.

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

There is no general statistics API in Core. T1 preprocessing has specialized mean/detrending results; it is not a reusable all-statistics contract. T4's exact accumulator is implementation-specific to smoothing today. The reviewed T5.1 design selects extraction of the exact accumulator and correctly-rounded mean converter into an internal `TensorSpace.SignalProcessing.Numerics` namespace. The types remain non-public; extraction is gated on preserving T4 arithmetic, signed zero, cancellation checkpoints, exact-bit regression coverage, and version-1 resource formulas. T5.0 performs no extraction.

## Boundary and namespace proposal

Keep all proposed production contracts in `TensorSpace.SignalProcessing`:

- `TensorSpace.SignalProcessing.Analysis.Statistics`
- `TensorSpace.SignalProcessing.Analysis.Differential`
- `TensorSpace.SignalProcessing.Analysis.Trends`
- `TensorSpace.SignalProcessing.Analysis.TurningPoints`
- `TensorSpace.SignalProcessing.Analysis.Spectral`

These Analysis subnamespaces are accepted in principle; they are not implemented namespaces. `TensorSpace.Core` stays focused on data, axes, context, results, and metadata. Although some statistics do not depend on sampling, placing them in SignalProcessing avoids expanding Core with its first numerical-analysis algorithms and a new cross-domain sequence abstraction. The observed reuse surface is sampled signals, residual series, and spectra; no independent non-SignalProcessing consumer demonstrates a shared API need. Reconsider Core placement only with concrete additional consumers and a stable common input contract.

The Analysis parent namespace may hold only cross-cutting result/error metadata if needed; avoid a public umbrella API or generic algorithm/pipeline framework. No new package, dependency, finance type, registry, plugin contract, or public Core type is proposed.

## Proposed operation families

1. **Statistics:** exact binary64 accumulation and correctly rounded mean; exact rational central moments `C=NQ-S^2`, and exact-mean MAD; scaled norm/square-root conversion for RMS and standard deviations. Metric selection and explicit Available/MathematicallyUndefined/NotRequested states prevent unrequested overflow. Extract T4's accumulator/converter internally only after preserving T4 arithmetic and budgets. Finite observations on uniform or timestamped axes are eligible because these metrics do not require spacing; net change follows observation order.
2. **Differential:** four separate causal backward operations (raw/divided first and raw/divided second). Exact dyadic short combinations preserve small terms through cancellation; divided results convert the exact quotient without requiring a representable raw numerator. Emit complete outputs only, with endpoint availability, midpoint evaluation for first order and center evaluation for second order. Require uniform sampling; no forward/central methods initially.
3. **Trends:** reuse `HarmonicRegressor.Fit` with an empty frequency list and trend enabled for global and trailing complete-window centered OLS; T2 source confirms `p=2`, `N>=2`, and constant records are accepted. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check, not a second solver. Keep slope values and units only; direction classification is deferred. Define R-squared from scaled residual/source norms, with constant-series unavailability and no silent clamp. Rolling reuse is initially O(Nw), accounts for temporary windows and all nested T2/T5 work, and shares one cancellation/time budget.
4. **Turning points:** deterministic, exact-comparison strict extrema and flat plateaus. Distinguish representative location from confirmation/availability; use lower-middle representative and preserve the original representative sample's binary64 value bits, including signed zero. No thresholds, prominence, minimum separation, future extrema, or retrospective re-ranking.
5. **Spectral/harmonic/residual descriptions:** consume existing `SpectrumResult` and T2/T3 result contracts. Integrate the existing one-sided PSD under its window-energy-normalized mean-square convention; use explicit value units, theoretical Nyquist distinct from odd-length final bin center, selected metrics and scaled sums/ratios. Describe harmonics without assuming component energies add; use existing residuals/statistics. Do not expose fit R-squared without source identity. No new FFT, fit, or model selection.

Detailed selection and equations are in `T5-NUMERICAL-SPEC.md`; signatures, invariants, units and failures are in `T5-ANALYSIS-CONTRACTS.md`.

## Coordinates, composition, and causality

Keep each input's local index distinct from its original observation index. Every derived-result contract reports its local-output-to-input offset, mathematical evaluation offset, and availability/confirmation offset. An inherited input-to-original offset remains consumer-owned and is composed explicitly by integer addition; no generic mapping object or implicit mapping parameter is proposed. For the supported unit-stride operations, evaluation locations may be half-sample coordinates. Do not silently attach an origin to `SampledSeries` or infer it from axis length. Consumers compose the existing T4 offset with the T5 local offset; this small arithmetic rule is sufficient, so a generic coordinate-mapping framework is not justified.

Every algorithm declares temporal scope: pointwise, trailing, whole-record, or delayed-confirmation. Prefix consistency applies to already-available causal outputs only. Global statistics/trends and retrospective whole-record spectral summaries may legitimately change when the record grows. Strict extrema at index `i` and plateaus ending at `b` are unavailable until a lower/higher right neighbor has been observed; only confirmed results are compared across prefixes.

## Thread safety, immutability, determinism

Use concrete immutable options, result fields, and `ImmutableArray<T>` collections in the established style. Operations are stateless and safe for concurrent calls, subject to caller-owned inputs being immutable. Do not retain input arrays, mutable workspaces, model-fit artifacts, or partial results. Algorithm identity/options/output versions are fixed and reported. Promise deterministic ordering and deterministic failure classification for a fixed runtime/provider/input/options, not cross-platform bitwise equality where floating-point libraries participate.

## Accepted existing contracts vs proposed decisions

**Accepted existing contracts:** .NET 10; three packages and current dependency graph; finite-input conventions per algorithm; Core result/context/metadata; T1 spectral normalization; T2 centered regression and residual convention; T4 trailing-SMA mapping and budgets. These are not reopened by this proposal.

**Independent review decisions incorporated:** SignalProcessing placement and existing three packages; finite-only input; explicit selected metrics/availability; exact mean and rational central moments; correctly rounded underflow; exact backward stencils; T2 OLS reuse without direction classification; signed-zero plateau-value preservation; PSD-bin-center bands with explicit theoretical Nyquist; all-or-nothing failures for requested overflowing metrics.

**Alternatives considered:** adding statistics to Core; a new Analysis package; generic result/pipeline/coordinate frameworks; independent regression; normal-equation variance; central/forward derivative APIs; future-dependent prominence detection; new FFT/harmonic implementations. Rejected or deferred for scope, dependency, numerical, causality, or evidence reasons; see ADRs.

**Remaining gates:** final T5.0 approval; independent arithmetic/capacity proof and exact-bit regression check for the shared accumulator extraction; T5.2 quotient-conversion proof; T5.3 aggregate resource and shared-time validation; T5.5 scaled spectral reductions, odd/even band bounds and DTO sizes. No T5.1 numeric rule or API metric-availability policy is left to implementation discretion. No fit R-squared is proposed without source identity. Direction classification remains deferred.

## Deferred capabilities

Median, quantiles, median absolute deviation and other robust estimators; irregular-time derivative/trend/spectral analysis; forward/central/higher-order schemes; adaptive/thresholded/prominence peaks and minimum-separation policies; spectrum interpolation/frequency refinement; autocorrelation, spectral entropy and advanced residual diagnostics; generic temporal coordinate provenance; optimization based on unbenchmarked assumptions; forecasting and domain interpretation.

See `T5-ANALYSIS-CONTRACTS.md`, `T5-NUMERICAL-SPEC.md`, `T5-IMPLEMENTATION-PLAN.md`, `T5-TEST-PLAN.md`, and ADR-T5-001 through ADR-T5-006. T5.1 remains blocked pending final T5.0 approval.
