# T5 Descriptive Analysis — Proposed Contracts

**Status:** Design only; no public type below exists. Subject to independent T5.0 approval.

## Decision status

- **Accepted existing contracts:** the shared conventions below (net10.0, three-package dependency graph, Core result/context/descriptor, immutable `SampledSeries`, finite-only T4 behavior, T1 PSD, T2 fit/residual, and explicit local coordinates) remain unchanged.
- **Proposed T5 contracts:** every signature, metric, output mapping, failure code and default-free option in this document is a proposal, not an API promise.
- **Alternatives considered:** `T5-ARCHITECTURE.md` and ADR-T5-001–006 record package/namespace, API, numerical, causality and availability alternatives; no new assembly or generic analysis framework is selected.
- **Unresolved:** the specific API choices are listed at the end of this document and in each ADR; independent review must resolve them before implementation.
- **Deferred:** robust quantiles/MAD, irregular-time calculus, forward/central/higher-order differences, adaptive/prominence extrema, entropy/autocorrelation, and residual R-squared without source identity are not in the initial contracts.

## Shared conventions

- Target remains `net10.0`; implementations extend `TensorSpace.SignalProcessing` and depend only on current Core contracts and current package graph.
- Public input is immutable `SampledSeries`, `SpectrumResult`, or existing harmonic result types. Options are immutable and validated at construction. Results and collections are immutable and internally constructed after complete success.
- Runtime outcomes use `NumericResult<T>`, `NumericContext`, `NumericWarning`, and stable `analysis.*` errors. Programmer errors (null references, invalid option enum/value) follow existing argument-exception patterns. No implicit default `NumericContext`.
- Each descriptor uses a stable lowercase ID, `Version(1,0,0)`, capability, sampling assumption and `1.0` options/output schemas. These versions are proposals only; semantic changes require review.
- All derived numeric quantities carry units explicitly. `ValueUnit` and `SampleIntervalUnit` are retained as declared strings; TensorSpace does not convert or infer units.
- Reject NaN and either infinity, irrespective of permissive series/context policies. Do not drop, interpolate, impute, clamp or fabricate observations.
- A small `AnalysisMetric` is proposed for a mathematically undefined metric in an otherwise valid analysis: `IsAvailable`, `Value` (guarded; never NaN as a sentinel), and a stable `UnavailableReason`. Numerical failure is not unavailability: if a required, mathematically defined requested field cannot be represented, the entire operation fails `analysis.numerical_failure` and publishes no result. This avoids silently success-shaped loss of information.

Proposed descriptors use implementation version `1.0.0`, options schema `1.0`, output schema `1.0`; exact IDs/capabilities are design candidates and require review:

| Operation | Proposed ID | Capability |
|---|---|---|
| Statistics | `tensorspace.signal.analysis.statistics.descriptive` | `Utility` |
| Backward first difference | `tensorspace.signal.analysis.differential.backward-first-difference` | `Transform` |
| Backward first divided difference | `tensorspace.signal.analysis.differential.backward-first-divided-difference` | `Transform` |
| Backward second difference | `tensorspace.signal.analysis.differential.backward-second-difference` | `Transform` |
| Backward second divided difference | `tensorspace.signal.analysis.differential.backward-second-divided-difference` | `Transform` |
| Global linear trend | `tensorspace.signal.analysis.trends.global-linear` | `Fit` |
| Trailing linear trend | `tensorspace.signal.analysis.trends.trailing-linear` | `Fit` |
| Local extrema | `tensorspace.signal.analysis.turning-points.local-extrema` | `Decompose` |
| Spectrum description | `tensorspace.signal.analysis.spectral.description` | `Decompose` |
| Residual description | `tensorspace.signal.analysis.residual.description` | `Utility` |

## Statistics

Candidate API in `TensorSpace.SignalProcessing.Analysis.Statistics`:

```csharp
public sealed class DescriptiveStatisticsAnalyzer
{
	public NumericResult<DescriptiveStatisticsResult> Analyze(
		SampledSeries input, NumericContext context);
}
```

`DescriptiveStatisticsResult` contains observation count; minimum, maximum, range, arithmetic mean; population/sample variance and standard deviation; RMS; mean absolute deviation about the arithmetic mean; and net change. The unit is `input.ValueUnit` for extrema, range, mean, standard deviations, MAD and net change; variance uses the corresponding squared value unit; RMS uses value unit; count is dimensionless. Results include `AlgorithmDescriptor` and diagnostics documenting finite input, axis kind, counts and resource-estimate version. Statistics do not depend on spacing, so uniform and timestamped monotonic axes are eligible; net change is last observation minus first in the existing observation order. Core `SampledSeries` requires at least one observation, so `N=0` cannot be constructed through this API and remains an explicit rejection if a future input surface permits it. For `N=1`, population variance and population standard deviation are available as zero; sample variance and sample standard deviation are explicitly unavailable (`InsufficientObservations`). MAD about the mean is zero and net change is zero for one sample.

Median/quantiles/MAD about median, trimmed means, skewness, kurtosis, covariance and coefficient-of-variation are not in the initial API. They require separate interpolation, finite-sample and stability conventions.

## Differential analysis

Candidate API in `TensorSpace.SignalProcessing.Analysis.Differential`:

```csharp
public sealed class BackwardDifferenceAnalyzer
{
	public NumericResult<FirstDifferenceResult> FirstDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<FirstDividedDifferenceResult> FirstDividedDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<SecondDifferenceResult> SecondDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<SecondDividedDifferenceResult> SecondDividedDifference(
		SampledSeries input, NumericContext context);
}
```

Require finite samples, a uniform axis with positive finite interval `h`, `N >= 2` / `N >= 3`, respectively. Each result contains one requested difference series, algorithm identity, input/output counts, `h` and units, warm-up, input/output-local mapping, evaluation-coordinate offset and causal availability offset. Raw first and second differences have value unit. Divided first difference has value-unit/sample-interval-unit; divided second difference has value-unit/(sample-interval-unit)^2. Do not label any finite difference an exact derivative. Separate APIs prevent an unrepresentable raw difference from invalidating a derivative estimate that could be represented after division, or vice versa.

First output local `j` maps to input endpoint `j+1`, is available at that endpoint, and evaluates the secant over `[j,j+1]` at `j+1/2`. Second output `j` maps to input endpoint `j+2`, is available there, and evaluates the centered three-point second-difference estimate at `j+1`. Output counts are `N-1` and `N-2`; no leading padding or unavailable boundary placeholders. Results report only the immediate input-to-output mapping; when the input was previously transformed, consumers add its retained original-coordinate offset. No framework silently carries that prior offset. No forward, centered first-derivative, or higher-order method is proposed initially.

## Trend analysis

Candidate API in `TensorSpace.SignalProcessing.Analysis.Trends`:

```csharp
public sealed class TrendAnalyzer
{
	public NumericResult<LinearTrendResult> AnalyzeGlobal(
		SampledSeries input, NumericContext context,
		TrendDirectionOptions? direction = null);
	public NumericResult<RollingTrendResult> AnalyzeTrailing(
		SampledSeries input, TrailingTrendOptions options,
		NumericContext context);
}
```

The global result describes endpoint net change/slope and the full-record centered OLS intercept, slope per sample, slope per declared time interval (`beta/h`), residual RMS, and coefficient of determination. Reuse `HarmonicRegressor.Fit` with an empty frequency list and `includeLinearTrend: true`; this is the already-supported T2 intercept-plus-trend model and returns the centered intercept, slope, reconstruction and residual. Derive R-squared from the supplied source and returned residual with stable scaled norms. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check; do not create a second regression solver. Center is `(N-1)/2`, intercept is fitted value at that center, and sample-coordinate slope is in value-unit/sample. Physical-coordinate slope is in value-unit per `SampleIntervalUnit`, without unit conversion. Require a finite uniform series and at least two observations.

The rolling result uses immutable window length `w >= 2`, trailing complete windows, output count `N-w+1`, output endpoint mapping `j -> j+w-1`, and a center coordinate `j+(w-1)/2` in input-local coordinates. Each output has intercept at its own centered window, slope/sample, slope/interval, residual RMS and R-squared metric. It is trailing, causal at the right endpoint, and prefix-consistent. The initial numerical implementation reuses `HarmonicRegressor.Fit` per window with no harmonic frequencies and trend enabled (provisional O(Nw) total work); do not introduce a rolling-regression recurrence without separate stability analysis and measured need. Resource preflight must sum the T2 v2 work estimate across all windows, add T5 summary passes, bound the largest per-window T2 workspace plus retained rolling outputs, and pass the shared cancellation token and remaining wall-clock budget to each reused fit.

Direction is a descriptive `Up/Down/Neutral` classification on slope/sample or slope/interval only when the caller provides a finite nonnegative threshold in the same slope units. The initial API may defer classification if this validation/threshold contract is not approved; if present, threshold comparison is inclusive neutral (`abs(slope) <= threshold`). No default threshold, financial language, forecast claim, or `R²` quality guarantee. Constant input has slope zero; `R²` is unavailable when total centered sum of squares is zero (`ConstantObservations`).

Endpoint net change is `x[N-1]-x[0]`; endpoint slope is net change divided by `(N-1)*h` for physical units or `(N-1)` samples for sample units. It is a distinct summary and not the OLS slope.

## Turning points

Candidate API in `TensorSpace.SignalProcessing.Analysis.TurningPoints`:

```csharp
public sealed class LocalExtremaDetector
{
	public NumericResult<TurningPointResult> Detect(
		SampledSeries input, NumericContext context);
}
```

Require uniform finite input and at least three observations. Return chronologically ordered immutable extrema with kind, representative input-local index, value/unit, plateau start/end when applicable, confirmation index and availability index. A strict extremum at `i` uses neighbors `i-1,i,i+1`; location `i`, confirmation/earliest availability `i+1`. An exact-equality plateau `[a,b]` is an extremum only if the two existing outer neighbors make it strictly higher/lower; representative index is lower middle `a + floor((b-a)/2)`, and confirmation/availability is `b+1`. A plateau touching either record endpoint is not reported. Comparisons are exact IEEE numeric comparisons, no tolerance; `-0` and `+0` compare equal. No prediction of a future extremum.

Initial scope has no prominence/magnitude threshold or minimum-separation filter. A future absolute magnitude threshold could be expressed in `ValueUnit` and require both adjacent side excursions (or plateau-to-outer-neighbor drops) to meet it; a relative threshold would need an explicit positive finite value-unit scale supplied by the caller, not an implicit whole-record range. Neither definition is included now. Classic prominence can require searching farther for bases and may be retrospective. A future minimum separation would be integer samples; to preserve causality it could suppress a later candidate against an already confirmed earlier event, never replace/re-rank the earlier event using future observations. All require a separate design. Strict/plateau extrema ordering and prefix consistency apply to the confirmed set only.

## Spectrum and harmonic/residual descriptions

Candidate API in `TensorSpace.SignalProcessing.Analysis.Spectral`:

```csharp
public sealed class SpectrumDescriber
{
	public NumericResult<SpectrumDescription> Describe(
		SpectrumResult spectrum, string valueUnit,
		IReadOnlyList<FrequencyBand> bands,
		NumericContext context);
}

public sealed class ResidualDescriber
{
	public NumericResult<ResidualDescription> Describe(
		SampledSeries residuals, NumericContext context);
	public NumericResult<ResidualDescription> Describe(
		HarmonicFitResult fit, NumericContext context);
}
```

`FrequencyBand` is a proposed immutable pair of finite bounds with strictly smaller lower than upper; band collections are copied and preserve caller order. Spectrum descriptions are computed from existing bins only: normalized total mean-square spectral power, requested band mean-square power and relative share, dominant existing bin (lower-bin tie break), spectral centroid, and optional period when dominant frequency is strictly positive. `SpectrumResult` currently has no input `ValueUnit`; callers therefore supply the nonblank value-unit label explicitly, and the descriptor copies it. Units: total/band power in `ValueUnit^2`, frequency/centroid in the existing `SpectrumResult.FrequencyUnit`, and period in the corresponding interval unit. Caller band edges use that declared frequency unit; lower edge is inclusive, upper edge exclusive except a band ending exactly at the final Nyquist/last bin includes that endpoint. Bin-center inclusion; no interpolation or partial-bin weighting. Overlapping bands are allowed and need not sum to total.

Reuse T1's unnormalized forward DFT and existing one-sided PSD normalization, not raw squared FFT magnitudes. `sum(PSD[k] * df)` over all bins equals `sum((x[n]w[n])^2)/sum(w[n]^2)` under the specified Parseval convention: a window-energy-normalized mean square, not physical energy. For a rectangular window this is the record's mean square. DC and even-N Nyquist are not doubled; all other one-sided bins are. Windowing/leakage and short-record resolution remain limitations. Zero total power makes relative bands and centroid unavailable (`ZeroTotalEnergy`); dominant bin/frequency/period are unavailable when all bins are zero. A DC dominant bin has unavailable period (`ZeroFrequency`).

Harmonic component amplitudes/frequencies/phases and existing diagnostics are already exposed on `HarmonicFitResult`; T5 initially reuses those fields rather than adding a second component-summary API. Component powers/energies are not additive unless orthogonality has been established over that record. `ResidualDescriber` accepts either an immutable residual series or a `HarmonicFitResult`; for the fit overload it reuses the supplied residual and authoritative `ResidualRootMeanSquare`, and calls the T5 statistics definition for residual mean/variance. It does not label residuals random noise. Reconstruction goodness-of-fit `R²` requires aligned original observations and fit reconstruction/residual; reject a separate `R²` overload until coordinate/unit equality and caller input identity limitations are resolved. Do not silently recompute a different RMS convention.

## Failure codes and diagnostics proposal

Stable code families are proposed, subject to a final code table in implementation: `analysis.invalid_axis_kind`, `analysis.non_finite_input`, `analysis.insufficient_samples`, `analysis.invalid_spectrum`, `analysis.invalid_band`, `analysis.numerical_failure`, `analysis.cancellation_requested`, `analysis.resource_budget_exceeded`, and `analysis.time_budget_exceeded`. A family may use a more specific stable suffix where existing code style warrants it; never reuse unrelated `smoothing.*`, `spectral.*`, or `harmonic.*` codes for a T5 operation. Preserve stage errors/warnings if an approved existing API fails during reuse; do not catch broadly or convert an exception into success.

Each result reports algorithm descriptor/version, input/output counts, units, sampling assumptions, causal scope, coordinate alignment/evaluation/availability conventions, options, warnings, and versioned estimated work/additional memory. Statistics record axis kind but need no interval; uniform-only operations record exact interval/unit. Results are published only after complete finite-output validation and final cancellation/time checks.

## Unresolved API choices

1. Whether statistics return all requested fields as `AnalysisMetric` objects or expose named nullable fields plus an immutable availability map.
2. Whether direction classification belongs in T5.3 or is deferred until a default-free threshold option is independently approved.
3. Whether a future residual `R²` operation accepts original series plus fit result, and how it can validate that observations are the same record used by the fit (T2 currently stores no source identity).
4. Exact descriptor IDs, `AlgorithmCapability` values, error-code granularity, result class names and coordinate metadata field names.
5. The accepted band-frequency unit selector and band-edge inclusivity configuration.

These are design-review decisions, not implementation discretion.
